using System.IO;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Infrastructure.Online;

namespace ThreeDHelper.Ui.ViewModels;

public sealed partial class SettingsViewModel(SettingsStore settings, AppPaths paths, ITokenStore tokens, OnlineViewModel online, LibraryViewModel library, StatusViewModel status) : ObservableObject
{
    public LibraryViewModel Library => library;
    public string DataFolder => paths.Root;
    public string Version => Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);
    public string SlicerText => settings.Current.SlicerPath ?? "Programma predefinito di Windows";
    public string TokenText => string.IsNullOrWhiteSpace(tokens.Read()) ? "Nessun token salvato." : "Token salvato in Gestione credenziali di Windows.";

    public bool AutoExtract
    {
        get => settings.Current.AutoExtract;
        set
        {
            settings.Update(s => s with { AutoExtract = value });
            OnPropertyChanged();
            if (value) _ = library.RefreshAsync();
        }
    }

    public bool WatchDownloads
    {
        get => settings.Current.WatchDownloads;
        set
        {
            settings.Update(s => s with { WatchDownloads = value, WatchDownloadsSince = value ? DateTime.UtcNow : null });
            library.UpdateDownloadsWatcher();
            OnPropertyChanged();
        }
    }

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

    public void SaveToken(string token)
    {
        if (token.Trim().Length == 0) return;
        _ = status.RunAsync("", () => { tokens.Save(token.Trim()); status.Message = "Token salvato."; return Task.CompletedTask; });
        RefreshToken();
    }

    [RelayCommand]
    private void DeleteToken()
    {
        _ = status.RunAsync("", () => { tokens.Delete(); status.Message = "Token eliminato."; return Task.CompletedTask; });
        RefreshToken();
    }

    [RelayCommand]
    private void OpenDeveloperPage() => Shell.OpenWeb("https://www.thingiverse.com/developers");

    private void RefreshToken()
    {
        online.UpdateToken();
        OnPropertyChanged(nameof(TokenText));
    }
}
