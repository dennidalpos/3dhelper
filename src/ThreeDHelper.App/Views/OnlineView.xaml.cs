using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Import;
using ThreeDHelper.Infrastructure.Online;
using ThreeDHelper.Ui.Controls;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Ui.Views;

/// <summary>Un vero browser dentro l'app: accesso e verifiche del sito li completa l'utente, l'app raccoglie solo i download.</summary>
public partial class OnlineView : UserControl
{
    private WebView2? _web;
    private bool _isKept;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };

    public OnlineView()
    {
        InitializeComponent();
        _timer.Tick += async (_, _) => await ReadSessionAsync();
        // Il processo del browser deve chiudersi con l'app.
        Dispatcher.ShutdownStarted += (_, _) =>
        {
            _timer.Stop();
            _web?.Dispose();
        };
    }

    private OnlineViewModel? Model => DataContext as OnlineViewModel;
    private CoreWebView2? Core => _web?.CoreWebView2;

    private async void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _timer.IsEnabled = IsVisible && Core is not null;
        // Si avvia solo quando serve: chi non usa la scheda non apre connessioni.
        if (IsVisible && _web is null && Model is { } model) await StartAsync(model);
    }

    private async Task StartAsync(OnlineViewModel model)
    {
        var web = _web = new WebView2();
        Host.Child = web;
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: model.ProfileFolder);
            await web.EnsureCoreWebView2Async(environment);
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Host.Child = null;
            web.Dispose();
            _web = null;
            model.Problem = e is WebView2RuntimeNotFoundException
                ? "Manca Microsoft Edge WebView2 Runtime, che serve per il browser dell'app. Installalo dal sito Microsoft, poi riapri questa scheda."
                : $"Il browser dell'app non si è avviato: {e.Message}";
            return;
        }
        model.Problem = null;
        var core = web.CoreWebView2;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        // Il browser chiede se ricordare la password e la ricompila da solo: l'app non la legge mai.
        core.Settings.IsPasswordAutosaveEnabled = true;
        core.SourceChanged += (_, _) => model.Address = ThingiverseSite.IsSite(core.Source) ? core.Source
            // Nelle pagine di accesso l'indirizzo contiene dati della sessione: basta il sito.
            : Uri.TryCreate(core.Source, UriKind.Absolute, out var page) ? page.GetLeftPart(UriPartial.Authority) : "";
        core.HistoryChanged += (_, _) => (BackButton.IsEnabled, ForwardButton.IsEnabled) = (core.CanGoBack, core.CanGoForward);
        core.NavigationCompleted += async (_, _) => await ReadSessionAsync();
        core.NewWindowRequested += OnNewWindow;
        core.DownloadStarting += OnDownload;
        core.Navigate(model.Query.Length > 0 ? model.SearchUrl : ThingiverseSite.Home);
        _timer.IsEnabled = IsVisible;
    }

    private async Task ReadSessionAsync()
    {
        if (Core is not { } core || Model is not { } model || !ThingiverseSite.IsSite(core.Source)) return;
        try
        {
            var session = ThingiverseSite.ParseSession(await core.ExecuteScriptAsync(ThingiverseSite.SessionScript));
            if (session == SiteSession.Unknown) return;
            var isNew = session == SiteSession.SignedIn && !_isKept;
            model.Read(session);
            _isKept = session == SiteSession.SignedIn;
            if (isNew) await KeepSessionAsync(core);
        }
        catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException or System.Runtime.InteropServices.COMException) { /* pagina in cambiamento o app in chiusura */ }
    }

    /// <summary>I cookie di sessione sparirebbero alla chiusura: con una scadenza l'accesso resta finché l'utente non si disconnette.</summary>
    private static async Task KeepSessionAsync(CoreWebView2 core)
    {
        foreach (var cookie in await core.CookieManager.GetCookiesAsync(ThingiverseSite.Home))
        {
            if (!cookie.IsSession || !ThingiverseSite.IsSessionCookie(cookie.Domain, cookie.Name)) continue;
            cookie.Expires = DateTime.UtcNow.AddYears(1);
            core.CookieManager.AddOrUpdateCookie(cookie);
        }
    }

    private async void OnLogout(object sender, RoutedEventArgs e)
    {
        if (Core is not { } core || Model is not { } model) return;
        var answer = MessageDialog.Ask("Disconnetti da Thingiverse", "Vuoi togliere l'accesso salvato in questa app? Puoi anche far dimenticare al browser dell'app le password memorizzate.", "Disconnetti", "Disconnetti e dimentica password");
        if (answer is null) return;
        try
        {
            var data = CoreWebView2BrowsingDataKinds.Cookies | CoreWebView2BrowsingDataKinds.AllDomStorage;
            if (answer == false) data |= CoreWebView2BrowsingDataKinds.PasswordAutosave;
            await core.Profile.ClearBrowsingDataAsync(data);
            _isKept = false;
            model.Read(SiteSession.SignedOut);
            core.Navigate(ThingiverseSite.Home);
            model.Status.Message = "Disconnesso da Thingiverse.";
        }
        catch (Exception x) when (x is InvalidOperationException or ObjectDisposedException or System.Runtime.InteropServices.COMException)
        {
            model.Status.ShowProblem($"Disconnessione non riuscita: {x.Message}");
        }
    }

    private void OnNewWindow(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        if (ThingiverseSite.IsSite(e.Uri))
        {
            e.Handled = true;
            Core!.Navigate(e.Uri);
            return;
        }
        // Le finestre di accesso con un altro account devono restare collegate alla pagina che le apre.
        if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) && uri.Host is "accounts.google.com" or "www.facebook.com" or "appleid.apple.com") return;
        e.Handled = true;
        if (e.IsUserInitiated) ViewModels.Shell.OpenWeb(e.Uri);
    }

    private void OnDownload(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        var name = Path.GetFileName(e.ResultFilePath);
        // Gli altri file seguono il normale download del browser.
        if (Model is not { } model || !(FileKinds.Of(name) is FileKind.Model or FileKind.Source || name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))) return;
        var page = ThingiverseSite.ReadPage(Core!.Source, Core.DocumentTitle);
        var operation = e.DownloadOperation;
        e.ResultFilePath = ProjectImporter.SafePath(model.Library.NewDownloadFolder(), name);
        e.Handled = true;
        var path = e.ResultFilePath;
        model.Status.Message = $"Download di {name}…";
        operation.BytesReceivedChanged += (_, _) =>
        {
            if (operation.State == CoreWebView2DownloadState.InProgress) model.Status.Message = $"Download di {name}: {operation.BytesReceived / 1048576.0:0.0} MB";
        };
        operation.StateChanged += async (_, _) =>
        {
            if (operation.State == CoreWebView2DownloadState.Interrupted)
            {
                model.Status.Message = $"Download di {name} interrotto: riprova dalla pagina.";
                try { Directory.Delete(Path.GetDirectoryName(path)!, recursive: true); }
                catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            }
            else if (operation.State == CoreWebView2DownloadState.Completed)
            {
                model.Status.Message = $"Download di {name} completato.";
                // Fuori dall'evento del browser: la finestra di conferma blocca fino alla risposta.
                await Dispatcher.InvokeAsync(() => model.Library.AddDownloadAsync(path, page), DispatcherPriority.Background).Task.Unwrap();
            }
        };
    }

    private void OnBack(object sender, RoutedEventArgs e) => Core?.GoBack();
    private void OnForward(object sender, RoutedEventArgs e) => Core?.GoForward();
    private void OnReload(object sender, RoutedEventArgs e) => Core?.Reload();
    private void OnSearch(object sender, RoutedEventArgs e) => Core?.Navigate(Model!.SearchUrl);
    private void OnLogin(object sender, RoutedEventArgs e) => Core?.Navigate(ThingiverseSite.Login);
    private void OnExternal(object sender, RoutedEventArgs e) => ViewModels.Shell.OpenWeb(Core?.Source ?? Model!.SearchUrl);

    private void OnQueryKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Core?.Navigate(Model!.SearchUrl);
    }
}
