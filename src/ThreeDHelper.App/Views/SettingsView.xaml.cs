using System.Windows;
using System.Windows.Controls;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Ui.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    private void OnSaveToken(object sender, RoutedEventArgs e)
    {
        ((SettingsViewModel)DataContext).SaveToken(Token.Password);
        Token.Clear();
    }
}
