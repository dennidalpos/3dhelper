using System.Windows;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Ui.Views;

public partial class SlicerDialog : Window
{
    public SlicerDialog(SlicerViewModel model)
    {
        InitializeComponent();
        DataContext = model;
        Owner = Application.Current.MainWindow;
    }

    private void OnOpen(object sender, RoutedEventArgs e) => DialogResult = true;
}
