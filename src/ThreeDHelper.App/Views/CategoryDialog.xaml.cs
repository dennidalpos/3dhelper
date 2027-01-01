using System.Windows;
using System.Windows.Controls;

namespace ThreeDHelper.Ui.Views;

public partial class CategoryDialog : Window
{
    public CategoryDialog(string title, string hint, string action, string start, IReadOnlyList<string> categories, IReadOnlyList<string>? roots = null)
    {
        InitializeComponent();
        Title = title;
        Hint.Text = hint;
        Confirm.Content = action;
        Input.ItemsSource = categories;
        Input.Text = start;
        if (roots is { Count: > 1 })
        {
            Destination.Visibility = Visibility.Visible;
            Roots.ItemsSource = roots;
            Roots.SelectedIndex = 0;
        }
        UpdateConfirm();
        Loaded += (_, _) => Input.Focus();
    }

    // Nei test sostituisce ShowDialog; nell'app resta null.
    internal static Func<CategoryDialog, bool?>? ShowHook;

    public string Category => Input.Text;
    /// <summary>Cartella della libreria scelta; nulla se non c'era da scegliere.</summary>
    public string? Root => Roots.SelectedItem as string;

    private void OnTextChanged(object sender, TextChangedEventArgs e) => UpdateConfirm();
    private void UpdateConfirm() => Confirm.IsEnabled = Input.Text.Trim(' ', '\\').Length > 0;
    private void OnConfirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
