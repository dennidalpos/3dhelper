using System.Windows;

namespace ThreeDHelper.Ui.Views;

public partial class CategoryDialog : Window
{
    public CategoryDialog(string title, string hint, string start, IReadOnlyList<string> categories)
    {
        InitializeComponent();
        Title = title;
        Hint.Text = hint;
        Input.ItemsSource = categories;
        Input.Text = start;
        Loaded += (_, _) => Input.Focus();
    }

    public string Category => Input.Text;

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        if (Input.Text.Trim(' ', '\\').Length > 0) DialogResult = true;
    }
}
