using System.Windows;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Ui.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _model;

    private readonly SettingsStore _settings;
    private bool _canClose;

    public MainWindow(MainViewModel model, SettingsStore settings)
    {
        InitializeComponent();
        DataContext = _model = model;
        _settings = settings;
        // Una cartella appena aggiunta propone il riordino: si salta alla scheda con le sue proposte.
        _model.Library.ShowReorganize = root =>
        {
            _model.Reorganize.SelectedRoot = root;
            ReorganizeTab.IsSelected = true;
            _ = _model.Reorganize.ComputeCommand.ExecuteAsync(null);
        };
        // Si riapre dov'era, se quello schermo è ancora collegato.
        if (settings.Current.Window is { Width: > 0, Height: > 0 } place
            && new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight)
                .Contains(new Point(place.Left + place.Width / 2, place.Top + 20)))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            (Left, Top, Width, Height) = (place.Left, place.Top, place.Width, place.Height);
            if (place.Maximized) WindowState = WindowState.Maximized;
        }
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _model.Library.StartAsync();
        _model.Reorganize.UpdateUndo();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_canClose && _model.Library.Detail is { IsDirty: true })
        {
            // La domanda attende una risposta e forse un salvataggio: la finestra si chiude dopo.
            e.Cancel = true;
            Dispatcher.BeginInvoke(async () =>
            {
                if (!await _model.Library.ConfirmLeaveAsync()) return;
                _canClose = true;
                Close();
            });
            return;
        }
        var r = RestoreBounds;
        if (r.IsEmpty) return;
        try { _settings.Update(s => s with { Window = new WindowPlace(r.Left, r.Top, r.Width, r.Height, WindowState == WindowState.Maximized) }); }
        catch (Exception x) when (x is System.IO.IOException or UnauthorizedAccessException) { /* la posizione della finestra non è essenziale */ }
    }

    private void OnBadge(object sender, RoutedEventArgs e) => SiteTab.IsSelected = true;

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        // Esplora file resta bloccato finché questo gestore non termina: il dialogo si apre subito dopo.
        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) Dispatcher.BeginInvoke(async () => await _model.Library.ImportAsync(paths));
    }
}
