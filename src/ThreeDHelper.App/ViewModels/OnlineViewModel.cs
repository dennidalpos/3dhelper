using CommunityToolkit.Mvvm.ComponentModel;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Online;

namespace ThreeDHelper.Ui.ViewModels;

/// <summary>Stato del browser di Thingiverse. La navigazione vera sta nella vista, che possiede il controllo WebView2.</summary>
public sealed partial class OnlineViewModel(LibraryViewModel library, StatusViewModel status, ThreeDHelper.Infrastructure.SettingsStore settings, ThreeDHelper.Infrastructure.AppPaths paths) : ObservableObject
{
    public static readonly CatalogCategory AnyCategory = new("All", "Tutte le categorie");

    public LibraryViewModel Library => library;
    public StatusViewModel Status => status;
    public string ProfileFolder { get; } = System.IO.Path.Combine(paths.Root, "browser");
    public IReadOnlyList<CatalogCategory> Categories { get; } = [AnyCategory, .. CategoryCatalog.Top];

    [ObservableProperty] public partial string Query { get; set; } = "";
    [ObservableProperty] public partial CatalogCategory Category { get; set; } = AnyCategory;
    [ObservableProperty] public partial string Address { get; set; } = "";
    /// <summary>Perché il browser non si può usare, per esempio se manca WebView2.</summary>
    [ObservableProperty] public partial string? Problem { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SessionName), nameof(IsSignedIn), nameof(IsSignedOut), nameof(SessionHint))] public partial SiteSession Session { get; set; } = settings.Current.SiteSignedIn ? SiteSession.SignedIn : SiteSession.Unknown;

    /// <summary>Lo stato mostrato viene dal sito e non solo dall'ultima volta.</summary>
    private bool _isRead;

    /// <summary>Registra lo stato letto dalla pagina, così il badge è giusto anche al prossimo avvio.</summary>
    public void Read(SiteSession session)
    {
        if (!_isRead)
        {
            _isRead = true;
            OnPropertyChanged(nameof(SessionHint));
        }
        Session = session;
        // La verifica anti-bot non dice se l'accesso è ancora valido.
        if (session is SiteSession.SignedIn or SiteSession.SignedOut && settings.Current.SiteSignedIn != (session == SiteSession.SignedIn))
            _ = status.RunAsync(null, () => { settings.Update(s => s with { SiteSignedIn = session == SiteSession.SignedIn }); return Task.CompletedTask; });
    }

    public bool IsSignedIn => Session == SiteSession.SignedIn;
    public bool IsSignedOut => Session == SiteSession.SignedOut;

    /// <summary>Lo stato a parole accanto al puntino: il colore da solo non basta a distinguerlo.</summary>
    public string SessionName => Session switch
    {
        SiteSession.SignedIn => "Thingiverse: connesso",
        SiteSession.SignedOut => "Thingiverse: non connesso",
        SiteSession.Check => "Thingiverse: verifica richiesta",
        _ => "Thingiverse: da verificare",
    };

    public string SessionHint => Session switch
    {
        SiteSession.SignedIn => _isRead ? "Connesso. L'accesso resta salvato finché non ti disconnetti." : "Accesso salvato. Si verifica quando apri la scheda Thingiverse.",
        SiteSession.SignedOut => "Non connesso. Puoi cercare anche senza accesso. Apri la scheda Thingiverse per accedere.",
        SiteSession.Check => "Il sito chiede di confermare che sei una persona: completa la verifica nella scheda Thingiverse.",
        _ => "Lo stato si legge quando apri la scheda Thingiverse.",
    };

    public string SearchUrl => ThingiverseSite.SearchUrl(Query, Category.SiteId);
}
