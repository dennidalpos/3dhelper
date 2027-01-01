using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Infrastructure.Slicers;

namespace ThreeDHelper.Ui.ViewModels;

/// <summary>Scelta dello slicer con cui aprire i modelli.</summary>
public sealed partial class SlicerViewModel(SettingsStore settings, StatusViewModel status) : ObservableObject
{
    public IReadOnlyList<KnownSlicer> Downloads { get; } = [.. SlicerFinder.Known.Where(s => s.Download is not null)];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasFound), nameof(IsMissing))] public partial IReadOnlyList<InstalledSlicer> Found { get; set; } = [];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsMissing))] public partial bool IsSearched { get; set; }

    public bool HasFound => Found.Count > 0;
    public bool IsMissing => IsSearched && !HasFound;

    /// <summary>Programma scelto; null se manca o non esiste più.</summary>
    public string? Program => settings.Current.SlicerPath is { } path && File.Exists(path) ? path : null;

    public bool HasProgram => Program is not null;

    public InstalledSlicer? Selected
    {
        get => Found.FirstOrDefault(s => s.Path.Equals(Program, StringComparison.OrdinalIgnoreCase));
        set
        {
            // Aggiornando l'elenco la lista si svuota per un attimo: non è una scelta.
            if (value is not null && !value.Path.Equals(Program, StringComparison.OrdinalIgnoreCase)) Use(value.Path);
        }
    }

    [RelayCommand]
    public Task SearchAsync() => status.RunAsync(null, async () =>
    {
        var found = (await Task.Run(SlicerFinder.Find)).ToList();
        // Un programma scelto a mano resta nell'elenco accanto a quelli riconosciuti.
        if (Program is { } own && !found.Any(s => s.Path.Equals(own, StringComparison.OrdinalIgnoreCase))) found.Add(new InstalledSlicer(Path.GetFileNameWithoutExtension(own), null, own));
        Found = found;
        IsSearched = true;
        Changed();
    });

    [RelayCommand]
    private async Task ChooseAsync()
    {
        var dialog = new OpenFileDialog { Title = "Scegli lo slicer", Filter = "Programmi|*.exe" };
        if (dialog.ShowDialog() != true || !File.Exists(dialog.FileName)) return;
        Use(dialog.FileName);
        await SearchAsync();
    }

    [RelayCommand]
    private void Download(KnownSlicer slicer) => Shell.OpenWeb(slicer.Download);

    private void Use(string path)
    {
        settings.Update(s => s with { SlicerPath = path });
        Changed();
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(HasProgram));
    }
}
