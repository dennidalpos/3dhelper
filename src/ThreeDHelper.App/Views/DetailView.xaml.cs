using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Ui.Views;

public partial class DetailView : UserControl
{
    private const double CompactHeight = 620;
    /// <summary>Sotto questa altezza visore e modulo non starebbero insieme: il pannello scorre.</summary>
    private const double MinLayoutHeight = 600;

    public static readonly DependencyProperty IsCompactProperty = DependencyProperty.Register(nameof(IsCompact), typeof(bool), typeof(DetailView));

    public DetailView() => InitializeComponent();

    /// <summary>Nelle finestre basse le miniature si riducono, così restano visibili il visore e il modulo.</summary>
    public bool IsCompact
    {
        get => (bool)GetValue(IsCompactProperty);
        private set => SetValue(IsCompactProperty, value);
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        IsCompact = e.NewSize.Height < CompactHeight;
        Layout.Height = Math.Max(MinLayoutHeight, e.NewSize.Height);
        Layout.Margin = new Thickness(0, 0, Layout.Height > e.NewSize.Height ? 14 : 0, 0); // posto per la barra di scorrimento
    }

    private void OnVariantSelected(object sender, SelectionChangedEventArgs e)
    {
        if (Variants.SelectedItem is { } item) Variants.ScrollIntoView(item);
    }

    /// <summary>La rotella scorre le miniature in orizzontale.</summary>
    private void OnVariantsWheel(object sender, MouseWheelEventArgs e)
    {
        if (FindScroller(Variants) is not { ScrollableWidth: > 0 } scroller) return;
        scroller.ScrollToHorizontalOffset(scroller.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private void OnFileOpen(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is ProjectFile file) (DataContext as DetailViewModel)?.OpenFileCommand.Execute(file);
    }

    private void OnFileKey(object sender, KeyEventArgs e)
    {
        var file = (sender as ListBox)?.SelectedItem switch { ProjectFile f => f, VariantTile tile => tile.File, _ => null };
        if (file is null || DataContext is not DetailViewModel detail) return;
        // Nella striscia Invio non serve: il file scelto è già nel visore.
        var command = e.Key switch { Key.Delete => detail.DeleteFileCommand, Key.Enter when sender == Files => detail.OpenFileCommand, _ => (ICommand?)null };
        if (command?.CanExecute(file) != true) return;
        e.Handled = true;
        command.Execute(file);
    }

    private static ScrollViewer? FindScroller(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as ScrollViewer ?? FindScroller(child)) is { } found) return found;
        }
        return null;
    }
}
