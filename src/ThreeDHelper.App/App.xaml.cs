using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Infrastructure.Import;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Previews;
using ThreeDHelper.Infrastructure.Reorganize;
using ThreeDHelper.Ui.ViewModels;
using ThreeDHelper.Ui.Views;

namespace ThreeDHelper.Ui;

public partial class App : Application
{
    private ServiceProvider? _services;
    private string? _log;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
        var paths = new AppPaths();
        _log = paths.Log;

        _services = new ServiceCollection()
            .AddSingleton(paths)
            .AddSingleton<SettingsStore>()
            .AddSingleton<LibraryIndex>()
            .AddSingleton<PreviewService>()
            .AddSingleton(new ProjectImporter())
            .AddSingleton<Reorganizer>()
            .AddSingleton<Inbox>()
            .AddSingleton<StatusViewModel>()
            .AddSingleton<SlicerViewModel>()
            .AddSingleton<LibraryViewModel>()
            .AddSingleton<ReorganizeViewModel>()
            .AddSingleton<OnlineViewModel>()
            .AddSingleton<SettingsViewModel>()
            .AddSingleton<MainViewModel>()
            .AddSingleton<MainWindow>()
            .BuildServiceProvider();
        _services.GetRequiredService<PreviewService>().CleanupTempFiles();
        MainWindow = _services.GetRequiredService<MainWindow>();
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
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
