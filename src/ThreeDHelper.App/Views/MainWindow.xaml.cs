using System.Windows;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Ui.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _model;

    public MainWindow(MainViewModel model)
    {
        InitializeComponent();
        DataContext = _model = model;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _model.Online.UpdateToken();
        await _model.Library.StartAsync();
        _model.Reorganize.UpdateUndo();
    }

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
