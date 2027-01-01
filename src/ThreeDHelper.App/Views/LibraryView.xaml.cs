using System.Windows;
using System.Windows.Controls;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Ui.Views;

public partial class LibraryView : UserControl
{
    public LibraryView() => InitializeComponent();

    /// <summary>Sotto questa larghezza ricerca e pulsanti non stanno sulla stessa riga.</summary>
    private const double NarrowList = 560;

    public void FocusSearch() => Search.FocusText();

    private void OnListSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var narrow = e.NewSize.Width < NarrowList;
        DockPanel.SetDock(Actions, narrow ? Dock.Bottom : Dock.Right);
        Actions.Margin = narrow ? new Thickness(-8, 6, 0, 0) : default;
        RootBox.Width = narrow ? double.NaN : 150;
        SizeArea.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible; // resta nelle Impostazioni
    }

    private void OnProjectSelected(object sender, SelectionChangedEventArgs e)
    {
        if (Projects.SelectedItem is { } item) Projects.ScrollIntoView(item);
    }

    private void OnNodeSelected(object sender, RoutedPropertyChangedEventArgs<object> e) => (DataContext as LibraryViewModel)?.SelectNode(e.NewValue as TreeNode);
}
