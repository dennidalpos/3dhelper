using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using ThreeDHelper.Core.Geometry;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Infrastructure.Import;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Previews;

namespace ThreeDHelper.Ui.ViewModels;

public sealed partial class ProjectCard(Project project, string signature) : ObservableObject
{
    public Project Project { get; } = project;
    public string Signature { get; } = signature;
    public int ModelCount { get; } = project.Models.Count();
    public string Subtitle => $"{(Project.Category.Length > 0 ? Project.Category : "Senza categoria")} · {(ModelCount == 1 ? "1 modello" : $"{ModelCount} modelli")}";
    [ObservableProperty] public partial ImageSource? Thumbnail { get; set; }
    [ObservableProperty] public partial string? Problem { get; set; }
}

public enum NodeKind { All, Favorites, Category, Project }

public sealed partial class TreeNode(NodeKind kind, string label, string path) : ObservableObject
{
    public NodeKind Kind { get; } = kind;
    public string Label { get; } = label;
    public string Path { get; } = path;
    public int Count { get; set; }
    public string Text => Kind == NodeKind.Project ? Label : $"{Label} ({Count})";
    public FontWeight Weight => Kind == NodeKind.Project ? FontWeights.Normal : FontWeights.SemiBold;
    public ObservableCollection<TreeNode> Children { get; } = [];
    [ObservableProperty] public partial bool IsExpanded { get; set; }
}

public sealed partial class LibraryViewModel : ObservableObject, IDisposable
{
    public const string AllTags = "Tutti i tag";

    private readonly SettingsStore _settings;
    private readonly LibraryIndex _index;
    private readonly PreviewService _previews;
    private readonly ProjectImporter _importer;
    private readonly StatusViewModel _status;
    private readonly SynchronizationContext _ui = SynchronizationContext.Current!;
    private readonly SemaphoreSlim _scanGate = new(1);
    private CancellationTokenSource _rootLifetime = new();
    private CancellationTokenSource? _previewRun;
    private LibraryWatcher? _watcher;
    private DownloadsWatcher? _downloads;
    private TreeNode? _node;
    // Importazioni e riordini cambiano gli stessi file: uno alla volta.
    private readonly SemaphoreSlim _fileGate = new(1);
    // ZIP che non si è riusciti a estrarre o senza modelli: si riprova solo se cambiano.
    private readonly HashSet<(string Path, long Size, DateTime Modified)> _leftAlone = [];

    public LibraryViewModel(SettingsStore settings, LibraryIndex index, PreviewService previews, ProjectImporter importer, StatusViewModel status)
    {
        (_settings, _index, _previews, _importer, _status) = (settings, index, previews, importer, status);
        View = CollectionViewSource.GetDefaultView(Cards);
        View.Filter = o => Matches((ProjectCard)o);
    }

    public ObservableCollection<ProjectCard> Cards { get; } = [];
    public ICollectionView View { get; }
    public ObservableCollection<TreeNode> Tree { get; } = [];
    public ObservableCollection<string> TagList { get; } = [AllTags];
    public IReadOnlyList<string> Archives { get; private set; } = [];
    public string? Root => _settings.Current.LibraryRoot;
    public bool HasRoot => Root is not null;
    public string ArchivesLabel => $"ZIP da importare ({Archives.Count})";
    public bool HasArchives => Archives.Count > 0;

    [ObservableProperty] public partial string SearchText { get; set; } = "";
    [ObservableProperty] public partial string SelectedTag { get; set; } = AllTags;
    [ObservableProperty] public partial bool ShowAsList { get; set; }
    [ObservableProperty] public partial ProjectCard? SelectedCard { get; set; }
    [ObservableProperty] public partial DetailViewModel? Detail { get; set; }
    [ObservableProperty] public partial string Summary { get; set; } = "";

    /// <summary>Categorie in uso seguite da quelle di base non ancora presenti.</summary>
    public IReadOnlyList<string> Categories =>
        [.. UsedCategories.Concat(CategorySuggester.Defaults).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)];

    public IReadOnlyList<string> UsedCategories =>
        [.. Cards.Select(c => c.Project.Category).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    public IReadOnlyList<Project> Projects => [.. Cards.Select(c => c.Project)];

    public async Task StartAsync()
    {
        UpdateDownloadsWatcher();
        if (Root is { } root)
        {
            if (Directory.Exists(root)) await OpenRootAsync(root);
            else _status.Message = $"La cartella di lavoro non è disponibile: {root}";
        }
    }

    [RelayCommand]
    private async Task ChooseRootAsync()
    {
        var dialog = new OpenFolderDialog { Title = "Scegli la cartella di lavoro dei progetti", InitialDirectory = Root ?? "" };
        if (dialog.ShowDialog() != true) return;
        var root = dialog.FolderName;
        // Una cartella che contiene solo un'altra cartella ne farebbe una categoria inutile.
        if (Directory.GetFiles(root).Length == 0 && Directory.GetDirectories(root) is [var only]
            && MessageBox.Show($"La cartella contiene solo «{Path.GetFileName(only)}».\nUsare direttamente quella come cartella di lavoro?", "3dhelper", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            root = only;
        _settings.Update(s => s with { LibraryRoot = root });
        OnPropertyChanged(nameof(Root));
        OnPropertyChanged(nameof(HasRoot));
        await OpenRootAsync(root);
    }

    private async Task OpenRootAsync(string root)
    {
        _rootLifetime.Cancel();
        _rootLifetime = new CancellationTokenSource();
        SelectedCard = null;
        CloseDetail();
        Cards.Clear();
        _node = null;
        Show(await Task.Run(() => _index.LoadProjects(root).Select(ToCard).ToList()));
        ResumeWatching();
        await RefreshAsync();
    }

    /// <summary>Sospende la sorveglianza durante le operazioni dell'app sui file.</summary>
    private void PauseWatching()
    {
        _watcher?.Dispose();
        _watcher = null;
    }

    private void ResumeWatching()
    {
        PauseWatching();
        if (Root is { } root && Directory.Exists(root)) _watcher = new LibraryWatcher(root, () => _ui.Post(_ => _ = ScanAsync(announce: false), null));
    }

    [RelayCommand]
    public Task RefreshAsync() => ScanAsync(announce: true);

    /// <summary>La riscansione avviata dalla sorveglianza non annuncia nulla, così non copre l'esito di altre operazioni.</summary>
    private async Task ScanAsync(bool announce)
    {
        if (Root is not { } root) return;
        var ct = _rootLifetime.Token;
        IReadOnlyList<string> found = [];
        await _status.RunAsync(announce ? "Lettura della cartella di lavoro…" : null, async () =>
        {
            await _scanGate.WaitAsync(ct);
            try
            {
                var progress = new Progress<int>(n => { if (announce && _status.IsBusy) _status.Message = $"Lettura della cartella di lavoro: {n} progetti…"; });
                var (scan, cards) = await Task.Run(() =>
                {
                    var result = LibraryScanner.Scan(root, progress, ct);
                    _index.ReplaceProjects(root, result.Projects);
                    return (result, result.Projects.Select(ToCard).ToList());
                }, ct);
                // Gli ZIP di progetti già presenti, riconosciuti dall'ID, non sono più da importare.
                var known = scan.Projects.Select(p => p.Metadata.SourceUrl).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
                Archives = [.. scan.Archives.Where(a => NameNormalizer.ParseFolder(Path.GetFileNameWithoutExtension(a)).ThingId is not { } id || !known.Contains($"https://www.thingiverse.com/thing:{id}"))];
                OnPropertyChanged(nameof(HasArchives));
                OnPropertyChanged(nameof(ArchivesLabel));
                found = scan.Archives;
                Show(cards);
                if (announce) _status.Message = scan.Unreadable.Count == 0 ? $"{scan.Projects.Count} progetti." : $"{scan.Projects.Count} progetti. {scan.Unreadable.Count} cartelle non leggibili.";
            }
            finally
            {
                _scanGate.Release();
            }
        });
        if (_settings.Current.AutoExtract && !ct.IsCancellationRequested && await ExtractAsync(found)) return;
        StartPreviews(root, ct);
    }

    /// <summary>Estrae gli ZIP di modelli senza chiedere nulla e li sposta nel Cestino. Restituisce vero se la libreria è cambiata ed è stata riletta.</summary>
    private async Task<bool> ExtractAsync(IReadOnlyList<string> archives)
    {
        if (Root is not { } root) return false;
        var pending = archives.Where(a => !_leftAlone.Contains(Identity(a))).ToLookup(IsReady);
        if (pending[false].Any()) _ = RescanLaterAsync(_rootLifetime.Token);
        if (!pending[true].Any()) return false;
        var before = _status.Message;
        var done = new List<string>();
        var failures = new List<string>();
        await RunExclusiveAsync(async () =>
        {
            await _status.RunAsync("Estrazione degli ZIP…", async () =>
            {
                foreach (var archive in pending[true])
                {
                    // Un'altra estrazione può averlo già elaborato durante l'attesa.
                    if (!File.Exists(archive) || _leftAlone.Contains(Identity(archive))) continue;
                    var identity = Identity(archive);
                    var file = Path.GetFileName(archive);
                    _status.Message = $"Estrazione di {file}…";
                    try
                    {
                        var result = await Task.Run(() => ProjectImporter.HasModels(archive)
                            ? _importer.ImportAutomatically(root, archive, LibraryScanner.Scan(root).Projects) : null);
                        if (result is null)
                        {
                            _leftAlone.Add(identity);
                            continue;
                        }
                        done.Add(!result.Merged ? $"{result.Name} in {result.Category}" : result.Added == 0 ? $"{result.Name} era già presente" : $"{result.Name}: {result.Added} file aggiunti");
                        // L'importazione è completa: se il Cestino non risponde non va ripetuta.
                        _leftAlone.Add(identity);
                        RecycleBin.Send(archive);
                        RemoveIfEmpty(root, Path.GetDirectoryName(archive)!);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
                    {
                        _leftAlone.Add(identity);
                        failures.Add($"{file}: {e.Message}");
                    }
                }
            });
        });
        if (done.Count == 0 && failures.Count == 0)
        {
            _status.Message = before;
            return false;
        }
        await RefreshAsync();
        var summary = done.Count switch { 0 => "", 1 => $"ZIP estratto: {done[0]}. ", _ => $"ZIP estratti: {done.Count}. " };
        _status.Message = failures.Count == 0 ? summary.Trim() : $"{summary}Non riusciti: {failures.Count}. {failures[0]}";
        return true;

        static (string, long, DateTime) Identity(string path)
        {
            var info = new FileInfo(path);
            return info.Exists ? (info.FullName.ToUpperInvariant(), info.Length, info.LastWriteTimeUtc) : (path.ToUpperInvariant(), 0, default);
        }
    }

    /// <summary>Toglie la cartella della libreria che conteneva solo ZIP ormai estratti.</summary>
    private static void RemoveIfEmpty(string root, string folder)
    {
        try
        {
            if (folder.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* cartella aperta altrove: resta vuota, non è un errore */ }
    }

    /// <summary>Falso se un altro programma sta ancora scrivendo il file.</summary>
    private static bool IsReady(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return stream.Length > 0;
        }
        catch (FileNotFoundException) { return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private async Task RescanLaterAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(5), ct); }
        catch (OperationCanceledException) { return; }
        await ScanAsync(announce: false);
    }

    /// <summary>Esegue una modifica ai file della libreria da sola e con la sorveglianza sospesa.</summary>
    public async Task RunExclusiveAsync(Func<Task> action)
    {
        await _fileGate.WaitAsync();
        PauseWatching();
        try
        {
            await action();
        }
        finally
        {
            ResumeWatching();
            _fileGate.Release();
        }
    }

    private static ProjectCard ToCard(Project project) => new(project, JsonSerializer.Serialize(project));

    private void Show(List<ProjectCard> fresh)
    {
        // Le schede invariate restano, così selezione, immagini e scorrimento non cambiano.
        var old = Cards.ToDictionary(c => c.Project.RelativePath, StringComparer.OrdinalIgnoreCase);
        var selected = SelectedCard?.Project.RelativePath;
        var next = fresh.Select(c => old.TryGetValue(c.Project.RelativePath, out var o) && o.Signature == c.Signature ? o : c).ToList();
        if (!next.SequenceEqual(Cards))
        {
            // Svuotare la lista azzera la selezione: il dettaglio si aggiorna solo alla fine, se serve.
            var previous = SelectedCard;
            _updating = true;
            Cards.Clear();
            foreach (var card in next) Cards.Add(card);
            var target = selected is null ? null : Cards.FirstOrDefault(c => c.Project.RelativePath.Equals(selected, StringComparison.OrdinalIgnoreCase));
            _updating = target is not null && (ReferenceEquals(target, previous) || Detail is { IsDirty: true });
            SelectedCard = target;
            _updating = false;
            if (target is null && selected is not null) CloseDetail();
        }        BuildTree();
        var tag = SelectedTag;
        TagList.Clear();
        TagList.Add(AllTags);
        foreach (var t in Cards.SelectMany(c => c.Project.Metadata.Tags).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase)) TagList.Add(t);
        SelectedTag = TagList.Contains(tag) ? tag : AllTags;
        OnPropertyChanged(nameof(Categories));
        ApplyFilter();
    }

    private void BuildTree()
    {
        var expanded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Walk(Tree);
        Tree.Clear();
        Tree.Add(new TreeNode(NodeKind.All, "Tutti i progetti", "") { Count = Cards.Count });
        Tree.Add(new TreeNode(NodeKind.Favorites, "Preferiti", "") { Count = Cards.Count(c => c.Project.Metadata.Favorite) });
        var categories = new Dictionary<string, TreeNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in Cards.OrderBy(c => c.Project.Category, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Project.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var siblings = Tree;
            var path = "";
            var category = card.Project.Category.Length > 0 ? card.Project.Category : "";
            foreach (var part in category.Length > 0 ? category.Split('\\') : ["Senza categoria"])
            {
                path = path.Length == 0 ? part : $"{path}\\{part}";
                if (!categories.TryGetValue(path, out var node))
                {
                    node = new TreeNode(NodeKind.Category, part, category.Length == 0 ? "" : path) { IsExpanded = expanded.Contains(path) };
                    categories.Add(path, node);
                    siblings.Insert(siblings.TakeWhile(n => n.Kind != NodeKind.Project).Count(), node);
                }
                node.Count++;
                siblings = node.Children;
            }
            siblings.Add(new TreeNode(NodeKind.Project, card.Project.Name, card.Project.RelativePath));
        }

        void Walk(IEnumerable<TreeNode> nodes)
        {
            foreach (var n in nodes)
            {
                if (n.IsExpanded) expanded.Add(n.Path.Length == 0 ? n.Label : n.Path);
                Walk(n.Children);
            }
        }
    }

    public void SelectNode(TreeNode? node)
    {
        if (node is null) return;
        _node = node;
        ApplyFilter();
        if (node.Kind == NodeKind.Project) SelectedCard = Cards.FirstOrDefault(c => c.Project.RelativePath.Equals(node.Path, StringComparison.OrdinalIgnoreCase));
    }

    private bool Matches(ProjectCard card)
    {
        var p = card.Project;
        var inNode = _node?.Kind switch
        {
            NodeKind.Favorites => p.Metadata.Favorite,
            NodeKind.Category => _node.Path.Length == 0 ? p.Category.Length == 0
                : p.Category.Equals(_node.Path, StringComparison.OrdinalIgnoreCase) || p.Category.StartsWith(_node.Path + "\\", StringComparison.OrdinalIgnoreCase),
            NodeKind.Project => p.RelativePath.Equals(_node.Path, StringComparison.OrdinalIgnoreCase),
            _ => true,
        };
        if (!inNode || (SelectedTag != AllTags && !p.Metadata.Tags.Contains(SelectedTag, StringComparer.OrdinalIgnoreCase))) return false;
        foreach (var word in SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            bool Has(string? text) => text?.Contains(word, StringComparison.CurrentCultureIgnoreCase) == true;
            if (!(Has(p.Name) || Has(p.RelativePath) || Has(p.Category) || Has(p.Metadata.Author) || Has(p.Metadata.Notes)
                || p.Metadata.Tags.Any(Has) || p.Files.Any(f => Has(f.RelativePath)))) return false;
        }
        return true;
    }

    private void ApplyFilter()
    {
        View.Refresh();
        Summary = $"{View.Cast<object>().Count()} di {Cards.Count} progetti";
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnSelectedTagChanged(string value)
    {
        if (value is not null) ApplyFilter();
    }

    private bool _updating;

    partial void OnSelectedCardChanged(ProjectCard? value)
    {
        if (_updating) return;
        // Il filtro può togliere la scheda dalla vista: il dettaglio aperto resta visibile.
        if (value is null && Detail is not null && Cards.Any(c => c.Project.RelativePath == Detail.Project.RelativePath)) return;
        var file = Detail is { } d && d.Project.RelativePath == value?.Project.RelativePath ? d.SelectedFile?.RelativePath : null;
        Detail?.Dispose();
        Detail = value is null || Root is null ? null : new DetailViewModel(Root, value.Project, file, this, _previews, _settings, _status);
    }

    private void CloseDetail()
    {
        Detail?.Dispose();
        Detail = null;
    }

    private void StartPreviews(string root, CancellationToken lifetime)
    {
        StopPreviews();
        var run = _previewRun = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        _ = CreatePreviewsAsync(root, [.. Cards], run.Token);
    }

    private async Task CreatePreviewsAsync(string root, List<ProjectCard> cards, CancellationToken ct)
    {
        // Prima una miniatura per scheda, poi tutti gli altri modelli.
        var first = cards.Where(c => c.ModelCount > 0 && c.Thumbnail is null).Select(c => (Card: (ProjectCard?)c, File: FullPath(c, c.Project.Models.First())));
        var rest = cards.SelectMany(c => c.Project.Models.Skip(1).Select(m => (Card: (ProjectCard?)null, File: FullPath(c, m))));
        var work = first.Concat(rest).ToList();
        var done = 0;
        try
        {
            await Parallel.ForEachAsync(work, new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = ct }, async (item, token) =>
            {
                var info = await _previews.GetAsync(item.File, token);
                var image = item.Card is not null && info.Hash is not null ? Shell.LoadImage(_previews.PathFor(info.Hash, PreviewView.Isometric), 176) : null;
                var n = Interlocked.Increment(ref done);
                _ui.Post(_ =>
                {
                    if (item.Card is { } card) (card.Thumbnail, card.Problem) = (image, info.Error);
                    if (!ct.IsCancellationRequested && (n % 10 == 0 || n == work.Count))
                        _status.PreviewProgress = n == work.Count ? "" : $"Anteprime: {n} di {work.Count}";
                }, null);
            });
        }
        catch (OperationCanceledException) { }

        string FullPath(ProjectCard c, ProjectFile f) => Path.Combine(root, c.Project.RelativePath, f.RelativePath);
    }

    /// <summary>Interrompe le anteprime, che altrimenti leggerebbero file in movimento.</summary>
    public void StopPreviews()
    {
        _previewRun?.Cancel();
        _status.PreviewProgress = "";
    }

    [RelayCommand]
    private async Task ImportFilesAsync()
    {
        var dialog = new OpenFileDialog { Title = "Importa progetti", Multiselect = true, Filter = "Archivi e modelli|*.zip;*.stl;*.3mf;*.obj;*.step;*.stp;*.scad|Tutti i file|*.*" };
        if (dialog.ShowDialog() == true) await ImportAsync(dialog.FileNames);
    }

    [RelayCommand]
    private Task ImportArchivesAsync() => ImportAsync(Archives);

    public async Task ImportAsync(IReadOnlyList<string> sources)
    {
        if (Root is not { } root)
        {
            _status.Message = "Scegli prima la cartella di lavoro.";
            return;
        }
        var dialog = new Views.ImportDialog(root, sources, Projects, Categories) { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() != true) return;
        var failures = new List<string>();
        var imported = 0;
        await RunExclusiveAsync(() => _status.RunAsync("Importazione…", async () =>
        {
            var used = UsedCategories;
            foreach (var item in dialog.Selected)
            {
                _status.Message = $"Importazione di {Path.GetFileName(item.Source)}…";
                try
                {
                    await Task.Run(() => _importer.Import(root, item.Source, item.Category, used));
                    imported++;
                    if (dialog.MoveToRecycleBin && File.Exists(item.Source)) RecycleBin.Send(item.Source);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    failures.Add($"{Path.GetFileName(item.Source)}: {e.Message}");
                }
            }
        }));
        await RefreshAsync();
        _status.Message = $"Importati: {imported}. Non riusciti: {failures.Count}.";
        if (failures.Count > 0) MessageBox.Show(string.Join("\n", failures.Take(15)), "Importazione", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    public void UpdateDownloadsWatcher()
    {
        _downloads?.Dispose();
        _downloads = null;
        if (_settings.Current.WatchDownloads && Directory.Exists(DownloadsWatcher.DefaultFolder))
            _downloads = new DownloadsWatcher(DownloadsWatcher.DefaultFolder, _settings.Current.WatchDownloadsSince ?? DateTime.UtcNow, path => _ui.Post(_ =>
            {
                _ = ExtractAsync([path]);
            }, null));
    }

    public void Dispose()
    {
        _rootLifetime.Cancel();
        _watcher?.Dispose();
        _downloads?.Dispose();
        Detail?.Dispose();
    }
}
