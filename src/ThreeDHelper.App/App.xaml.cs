using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ThreeDHelper.Core.Sources;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Infrastructure.Import;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Online;
using ThreeDHelper.Infrastructure.Previews;
using ThreeDHelper.Infrastructure.Reorganize;
using ThreeDHelper.Ui.ViewModels;
using ThreeDHelper.Ui.Views;

namespace ThreeDHelper.Ui;

public partial class App : Application
{
    private IHost? _host;
    private string? _log;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
        var paths = new AppPaths();
        _log = paths.Log;

        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Services
            .AddSingleton(paths)
            .AddSingleton<SettingsStore>()
            .AddSingleton<LibraryIndex>()
            .AddSingleton<PreviewService>()
            .AddSingleton(new ProjectImporter())
            .AddSingleton<Reorganizer>()
            .AddSingleton<ITokenStore>(new CredentialStore())
            .AddSingleton(new HttpClient { Timeout = TimeSpan.FromSeconds(60) })
            .AddSingleton<IModelSource, ThingiverseSource>()
            .AddSingleton<OnlineImporter>()
            .AddSingleton<StatusViewModel>()
            .AddSingleton<LibraryViewModel>()
            .AddSingleton<ReorganizeViewModel>()
            .AddSingleton<OnlineViewModel>()
            .AddSingleton<SettingsViewModel>()
            .AddSingleton<MainViewModel>()
            .AddSingleton<MainWindow>();
        _host = builder.Build();
        MainWindow = _host.Services.GetRequiredService<MainWindow>();
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        base.OnExit(e);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try { File.AppendAllText(_log!, $"{DateTime.Now:s} {e.Exception}\n\n"); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or ArgumentNullException) { }
        MessageBox.Show($"Si è verificato un errore imprevisto:\n{e.Exception.Message}", "3dhelper", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
        if (MainWindow is not { IsVisible: true }) Shutdown(1);
    }
}
