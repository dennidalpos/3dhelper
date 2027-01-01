using System.Windows;
using System.Windows.Controls;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Ui.Views;

public partial class LibraryView : UserControl
{
    public LibraryView() => InitializeComponent();

    private void OnNodeSelected(object sender, RoutedPropertyChangedEventArgs<object> e) => (DataContext as LibraryViewModel)?.SelectNode(e.NewValue as TreeNode);
}
