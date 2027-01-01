using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Core.Sources;
using ThreeDHelper.Infrastructure.Online;

namespace ThreeDHelper.Ui.ViewModels;

public sealed partial class SourceFileRow(SourceFile file) : ObservableObject
{
    public SourceFile File { get; } = file;
    public string Label => File.Size > 0 ? $"{File.Name}  ({File.Size / 1048576.0:0.0} MB)" : File.Name;
    [ObservableProperty] public partial bool IsSelected { get; set; } = true;
}

public sealed partial class OnlineViewModel(IModelSource source, OnlineImporter importer, ITokenStore tokens, LibraryViewModel library, StatusViewModel status) : ObservableObject
{
    private CancellationTokenSource _work = new();
    private int _page;

    public ObservableCollection<SourceModel> Results { get; } = [];
    public ObservableCollection<SourceFileRow> Files { get; } = [];
    public LibraryViewModel Library => library;

    [ObservableProperty] public partial string Query { get; set; } = "";
    [ObservableProperty] public partial SourceModel? Selected { get; set; }
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(DownloadCommand))] public partial SourceDetails? Details { get; set; }
    [ObservableProperty] public partial bool HasMore { get; set; }
    [ObservableProperty] public partial string Category { get; set; } = "";
    [ObservableProperty] public partial double Progress { get; set; }
    [ObservableProperty] public partial bool IsTokenMissing { get; set; }

    public void UpdateToken() => IsTokenMissing = string.IsNullOrWhiteSpace(tokens.Read());

    [RelayCommand]
    private Task SearchAsync()
    {
        Results.Clear();
        Selected = null;
        HasMore = false;
        return LoadPageAsync(1);
    }

    [RelayCommand]
    private Task MoreAsync() => LoadPageAsync(_page + 1);

    private Task LoadPageAsync(int page) => Query.Trim().Length == 0 ? Task.CompletedTask : status.RunAsync($"Ricerca su {source.Name}…", async () =>
    {
        var ct = Restart();
        var result = await source.SearchAsync(Query, page, ct);
        ct.ThrowIfCancellationRequested();
        foreach (var item in result.Items) Results.Add(item);
        _page = page;
        HasMore = result.HasMore;
        status.Message = Results.Count == 0 ? "Nessun risultato." : $"{Results.Count} risultati.";
    });

    partial void OnSelectedChanged(SourceModel? value)
    {
        Details = null;
        Files.Clear();
        if (value is not null) _ = LoadDetailsAsync(value);
    }

    private Task LoadDetailsAsync(SourceModel model) => status.RunAsync("Lettura dei dettagli…", async () =>
    {
        var ct = Restart();
        var details = await source.GetDetailsAsync(model.Id, ct);
        var files = await source.GetFilesAsync(model.Id, ct);
        if (Selected != model) return;
        foreach (var file in files) Files.Add(new SourceFileRow(file) { IsSelected = FileKinds.Of(file.Name) is not FileKind.Other });
        Category = CategorySuggester.Suggest(details.Model.Title, details.Tags, library.UsedCategories);
        Details = details;
        status.Message = "";
    });

    private bool CanDownload => Details is not null;

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task DownloadAsync()
    {
        var files = Files.Where(f => f.IsSelected).Select(f => f.File).ToList();
        if (library.Root is not { } root || files.Count == 0)
        {
            status.Message = library.Root is null ? "Scegli prima la cartella di lavoro." : "Seleziona almeno un file.";
            return;
        }
        string? done = null;
        await status.RunAsync("Download…", async () =>
        {
            var ct = Restart();
            var progress = new Progress<double>(p => Progress = p);
            var result = await importer.DownloadAsync(source, Details!, files, root, Category, library.UsedCategories, progress, ct);
            done = $"Salvato in {result.RelativePath}.";
        });
        Progress = 0;
        if (done is null) return;
        await library.RefreshAsync();
        status.Message = done;
    }

    [RelayCommand]
    private void Cancel() => _work.Cancel();

    [RelayCommand]
    private void OpenBrowser() => Shell.OpenWeb(ThingiverseSource.SearchUrl(Query));

    [RelayCommand]
    private void OpenPage() => Shell.OpenWeb(Selected?.PageUrl);

    private CancellationToken Restart()
    {
        _work.Cancel();
        _work = new CancellationTokenSource();
        return _work.Token;
    }
}
