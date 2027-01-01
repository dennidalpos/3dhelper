using System.Windows;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Ui.Views;

public partial class FoldersDialog : Window
{
    public FoldersDialog(LibraryViewModel library)
    {
        InitializeComponent();
        DataContext = library;
    }

    // Nei test sostituisce ShowDialog; nell'app resta null.
    internal static Func<FoldersDialog, bool?>? ShowHook;

    public bool AddRequested { get; private set; }
    public string? RootToRemove { get; private set; }

    // Una sola azione per apertura: il dialogo si chiude e l'operazione gira nella finestra principale.
    private void OnAdd(object sender, RoutedEventArgs e)
    {
        AddRequested = true;
        DialogResult = true;
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        RootToRemove = (string)((FrameworkElement)sender).Tag;
        DialogResult = true;
    }
}
