using System.Windows;
using System.Windows.Controls;

namespace ThreeDHelper.Ui.Views;

public partial class CategoryDialog : Window
{
    public CategoryDialog(string title, string hint, string action, string start, IReadOnlyList<string> categories)
    {
        InitializeComponent();
        Title = title;
        Hint.Text = hint;
        Confirm.Content = action;
        Input.ItemsSource = categories;
        Input.Text = start;
        UpdateConfirm();
        Loaded += (_, _) => Input.Focus();
    }

    public string Category => Input.Text;

    private void OnTextChanged(object sender, TextChangedEventArgs e) => UpdateConfirm();
    private void UpdateConfirm() => Confirm.IsEnabled = Input.Text.Trim(' ', '\\').Length > 0;
    private void OnConfirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
