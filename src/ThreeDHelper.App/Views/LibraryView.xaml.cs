using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Ui.Views;

public partial class LibraryView : UserControl
{
    public LibraryView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is LibraryViewModel old) old.RevealPosition = null;
            if (e.NewValue is LibraryViewModel library) library.RevealPosition = path => _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Reveal(path));
        };
    }

    /// <summary>Porta in vista il progetto aperto. Le righe fuori vista non esistono ancora: si creano scendendo un livello alla volta.</summary>
    private void Reveal(IReadOnlyList<TreeNode> path)
    {
        ItemsControl parent = Folders;
        foreach (var node in path)
        {
            parent.ApplyTemplate();
            parent.UpdateLayout();
            if (parent.ItemContainerGenerator.ContainerFromItem(node) is not TreeViewItem item)
            {
                var index = parent.Items.IndexOf(node);
                // L'albero è stato ricostruito nel frattempo: arriva un'altra richiesta.
                if (index < 0 || PanelOf(parent) is not { } panel) return;
                panel.BringIndexIntoViewPublic(index);
                parent.UpdateLayout();
                if (parent.ItemContainerGenerator.ContainerFromItem(node) is not TreeViewItem created) return;
                item = created;
            }
            parent = item;
        }
        parent.UpdateLayout(); // una riga appena creata non ha ancora altezza
        parent.BringIntoView(new Rect(0, 0, 1, parent.ActualHeight));
    }

    private static VirtualizingPanel? PanelOf(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is VirtualizingPanel panel) return panel;
            if (PanelOf(child) is { } inner) return inner;
        }
        return null;
    }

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
