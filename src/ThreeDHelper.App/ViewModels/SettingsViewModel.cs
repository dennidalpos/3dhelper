using System.IO;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using ThreeDHelper.Infrastructure;

namespace ThreeDHelper.Ui.ViewModels;

public sealed partial class SettingsViewModel(SettingsStore settings, AppPaths paths, LibraryViewModel library) : ObservableObject
{
    public LibraryViewModel Library => library;
    public string DataFolder => paths.Root;
    public string Version => Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);
    public string SlicerText => settings.Current.SlicerPath ?? "Programma predefinito di Windows";

    [RelayCommand]
    private void ResetSizes() => (library.CardSize, library.ModelSize) = (AppSettings.DefaultCardSize, AppSettings.DefaultModelSize);

    [RelayCommand]
    private void ChooseSlicer()
    {
        var dialog = new OpenFileDialog { Title = "Scegli lo slicer", Filter = "Programmi|*.exe" };
        if (dialog.ShowDialog() != true || !File.Exists(dialog.FileName)) return;
        settings.Update(s => s with { SlicerPath = dialog.FileName });
        OnPropertyChanged(nameof(SlicerText));
    }

    [RelayCommand]
    private void ClearSlicer()
    {
        settings.Update(s => s with { SlicerPath = null });
        OnPropertyChanged(nameof(SlicerText));
    }
}
