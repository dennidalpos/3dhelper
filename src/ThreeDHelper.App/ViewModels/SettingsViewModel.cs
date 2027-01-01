using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ThreeDHelper.Infrastructure;

namespace ThreeDHelper.Ui.ViewModels;

public sealed partial class SettingsViewModel(AppPaths paths, LibraryViewModel library, SlicerViewModel slicer) : ObservableObject
{
    public LibraryViewModel Library => library;
    public string DataFolder => paths.Root;
    public string Version => Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);
    public SlicerViewModel Slicer => slicer;

    [RelayCommand]
    private void ResetSizes() => (library.CardSize, library.ModelSize) = (AppSettings.DefaultCardSize, AppSettings.DefaultModelSize);
}
