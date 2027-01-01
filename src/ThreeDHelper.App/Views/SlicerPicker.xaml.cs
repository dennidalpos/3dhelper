using System.Windows.Controls;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Ui.Views;

/// <summary>Elenco degli slicer trovati, usato nelle impostazioni e quando si apre un modello senza averne scelto uno.</summary>
public partial class SlicerPicker : UserControl
{
    public SlicerPicker()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => { if (IsVisible && DataContext is SlicerViewModel { IsSearched: false } model) model.SearchCommand.Execute(null); };
    }
}
