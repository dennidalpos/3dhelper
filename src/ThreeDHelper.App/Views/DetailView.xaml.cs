using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Ui.Views;

public partial class DetailView : UserControl
{
    public DetailView() => InitializeComponent();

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
        if (e.Key == Key.Enter && (sender as ListBox)?.SelectedItem is ProjectFile file) (DataContext as DetailViewModel)?.OpenFileCommand.Execute(file);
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
