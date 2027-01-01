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
using ThreeDHelper.Infrastructure.Reorganize;
using ThreeDHelper.Ui.Controls;

namespace ThreeDHelper.Ui.ViewModels;

public sealed partial class ProjectCard(Project project, string signature) : ObservableObject
{
    public Project Project { get; } = project;
    public string Signature { get; } = signature;
    public int ModelCount { get; } = project.Models.Count();
    public string Author => Labels.Author(Project.Metadata.Author);
    /// <summary>Nome sul disco; i file sciolti nella radice non hanno una cartella propria.</summary>
    public string FileName { get; } = Path.GetFileName(project.RelativePath) is { Length: > 0 } name ? name : project.Name;
    public string Models => Labels.Models(ModelCount);
    public string Code => Labels.Code(Project.Metadata.ThingCode);
    public string FullName => $"{Project.Name}, {Author}, {Models}, {Code}";
    /// <summary>Categoria in snake_case, uguale anche per le cartelle non ancora riordinate.</summary>
    public string Category { get; } = NameNormalizer.SnakePath(project.Category);
    /// <summary>Larghezza in pixel con cui è stata letta l'anteprima.</summary>
    public int ThumbnailWidth { get; set; }
    [ObservableProperty] public partial ImageSource? Thumbnail { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PreviewMessage))] public partial string? Problem { get; set; }
    public string? PreviewMessage => Problem is not null ? "Anteprima non disponibile" : ModelCount == 0 ? "Nessun modello" : null;

    public static string Sign(Project project) => JsonSerializer.Serialize(project);
}

public enum NodeKind { All, Favorites, Section, Category, Project }

public sealed partial class TreeNode(NodeKind kind, string label, string path) : ObservableObject
{
    public NodeKind Kind { get; } = kind;
    public string Label { get; } = label;
    public string Path { get; } = path;
    public int Count { get; set; }
    public string Text => Kind == NodeKind.Project ? Label : $"{Label} ({Count})";
    public FontWeight Weight => Kind is NodeKind.Project or NodeKind.Category ? FontWeights.Normal : FontWeights.SemiBold;
    /// <summary>Le categorie vuote restano visibili ma in secondo piano.</summary>
    public double Opacity => Kind == NodeKind.Category && Count == 0 ? 0.6 : 1;
    public ObservableCollection<TreeNode> Children { get; } = [];
    [ObservableProperty] public partial bool IsExpanded { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }

    public bool IsSame(TreeNode? other) => other is not null && Kind == other.Kind && Label == other.Label && Path.Equals(other.Path, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Un elemento trovato o scelto dall'utente, con la categoria proposta. Niente si muove finché non viene confermato.</summary>
public sealed partial class ImportProposal : ObservableObject
{
    public required string Source { get; init; }
    public required string Name { get; init; }
    public required string Note { get; init; }
    public string Author { get; init; } = "";
    /// <summary>Dati letti dalla pagina del sito.</summary>
    public ProjectMetadata? Extra { get; init; }
    /// <summary>Cartella di progetto già nella libreria: si sposta, non si copia.</summary>
    public Project? InLibrary { get; init; }
    /// <summary>Scaricato dal browser dell'app in un'area temporanea.</summary>
    public bool IsTemporary { get; init; }
    public IReadOnlyList<string> Categories { get; set; } = [];
    public string Origin => IsTemporary ? "Browser dell'app" : System.IO.Path.GetDirectoryName(Source) ?? "";
    [ObservableProperty] public partial string Category { get; set; } = "";
    [ObservableProperty] public partial bool IsSelected { get; set; } = true;
}

public sealed partial class LibraryViewModel : ObservableObject, IDisposable
{
    private readonly SettingsStore _settings;
    private readonly SlicerViewModel _slicer;
    private readonly LibraryIndex _index;
    private readonly PreviewService _previews;
    private readonly ProjectImporter _importer;
    private readonly StatusViewModel _status;
    private readonly SynchronizationContext _ui = SynchronizationContext.Current!;
    private readonly SemaphoreSlim _scanGate = new(1);
    private CancellationTokenSource _rootLifetime = new();
    private CancellationTokenSource? _previewRun;
    private readonly Inbox _inbox;
    private readonly Reorganizer _reorganizer;
    private readonly string _browserDownloads;
    private LibraryWatcher? _watcher;
    private List<LibraryWatcher> _folderWatchers = [];
    private IReadOnlyList<string> _archives = [];
    private IReadOnlyList<string> _folders = [];
    private readonly Dictionary<string, ProjectMetadata> _pages = new(StringComparer.OrdinalIgnoreCase);
    private bool _finding, _findAgain;
    private TreeNode? _node;
    // Importazioni e riordini cambiano gli stessi file: uno alla volta.
    private readonly SemaphoreSlim _fileGate = new(1);

    public LibraryViewModel(SettingsStore settings, LibraryIndex index, PreviewService previews, ProjectImporter importer, Inbox inbox, Reorganizer reorganizer, AppPaths paths, SlicerViewModel slicer, StatusViewModel status)
    {
        (_settings, _index, _previews, _importer, _inbox, _reorganizer, _slicer, _status) = (settings, index, previews, importer, inbox, reorganizer, slicer, status);
        _browserDownloads = Path.Combine(paths.Root, "downloads");
        View = CollectionViewSource.GetDefaultView(Cards);
        View.Filter = o => Matches((ProjectCard)o);
    }

    public ObservableCollection<ProjectCard> Cards { get; } = [];
    public ICollectionView View { get; }
    public ObservableCollection<TreeNode> Tree { get; } = [];
    public ObservableCollection<ImportProposal> Pending { get; } = [];
    public ObservableCollection<string> WatchedFolders { get; } = [];
    public string? Root => _settings.Current.LibraryRoot;
    public bool HasRoot => Root is not null;
    public bool HasPending => Pending.Count > 0;
    public bool HasOnePending => Pending.Count == 1;
    public string PendingLabel => Pending.Count == 1
        ? $"Nuovo progetto: «{Pending[0].Name}»{(Pending[0].Author.Length > 0 ? $" di {Pending[0].Author}" : "")}. Categoria proposta: {Labels.Category(Pending[0].Category)}"
        : $"{Pending.Count} nuovi progetti trovati, ognuno con la sua categoria proposta.";

    public double CardSize
    {
        get => _settings.Current.CardSize;
        set
        {
            if (value == CardSize) return;
            _settings.Update(s => s with { CardSize = value });
            OnPropertyChanged();
            OnPropertyChanged(nameof(CardImageHeight));
            if (Root is { } root && Cards.Any(c => c.Thumbnail is not null && c.ThumbnailWidth < ThumbnailPixels)) StartPreviews(root, _rootLifetime.Token);
        }
    }

    public double CardImageHeight => Math.Round(CardSize * 0.85);

    public double ModelSize
    {
        get => _settings.Current.ModelSize;
        set
        {
            if (value == ModelSize) return;
            _settings.Update(s => s with { ModelSize = value });
            OnPropertyChanged();
            OnPropertyChanged(nameof(ModelImageHeight));
        }
    }

    public double ModelImageHeight => Math.Round(ModelSize * 0.82);

    private int ThumbnailPixels
    {
        get
        {
            var scale = Application.Current?.MainWindow is { } window ? VisualTreeHelper.GetDpi(window).DpiScaleX : 1;
            return (int)Math.Min(PreviewService.Size, Math.Ceiling(CardSize * scale / 64) * 64);
        }
    }

    public bool RecycleOriginals
    {
        get => _settings.Current.RecycleOriginals;
        set
        {
            _settings.Update(s => s with { RecycleOriginals = value });
            OnPropertyChanged();
        }
    }

    [ObservableProperty] public partial string SearchText { get; set; } = "";
    [ObservableProperty] public partial bool ShowAsList { get; set; }
    [ObservableProperty] public partial ProjectCard? SelectedCard { get; set; }
    [ObservableProperty] public partial DetailViewModel? Detail { get; set; }
    [ObservableProperty] public partial bool IsFilteredEmpty { get; set; }
    [ObservableProperty] public partial bool IsLibraryEmpty { get; set; }
    [ObservableProperty] public partial string Summary { get; set; } = "";

    /// <summary>Nomi leggibili di categorie in uso, cartelle create dall'utente e struttura di Thingiverse.</summary>
    public IReadOnlyList<string> Categories => [.. CategoryPaths.Select(CategoryCatalog.TitleOf)];

    private IEnumerable<string> CategoryPaths =>
        UsedCategories.Concat(CategoryCatalog.All.Select(c => c.Path)).DistinctBy(NameNormalizer.SnakePath).OrderBy(CategoryCatalog.TitleOf, StringComparer.CurrentCultureIgnoreCase);

    public IReadOnlyList<string> UsedCategories =>
        [.. Cards.Select(c => c.Project.Category).Concat(_folders).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    public IReadOnlyList<Project> Projects => [.. Cards.Select(c => c.Project)];

    public async Task StartAsync()
    {
        StartWatchedFolders();
        if (Root is { } root)
        {
            if (Directory.Exists(root)) await OpenRootAsync(root);
            else _status.ShowProblem($"La cartella di lavoro non è disponibile: {root}");
        }
    }

    [RelayCommand]
    private async Task ChooseRootAsync()
    {
        if (!await ConfirmLeaveAsync()) return;
        var dialog = new OpenFolderDialog { Title = "Scegli la cartella di lavoro dei progetti", InitialDirectory = Root ?? "" };
        if (dialog.ShowDialog() != true) return;
        var root = dialog.FolderName;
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
        _isScanned = false;
        (_archives, _folders) = ([], []);
        Pending.Clear();
        PendingChanged();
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

    /// <summary>Rilegge la libreria senza messaggi.</summary>
    public Task RescanAsync() => ScanAsync(announce: false);

    /// <summary>La riscansione avviata dalla sorveglianza non annuncia nulla, così non copre l'esito di altre operazioni.</summary>
    private async Task ScanAsync(bool announce)
    {
        if (Root is not { } root) return;
        var ct = _rootLifetime.Token;
        await _status.RunAsync(announce ? "Lettura della cartella di lavoro…" : null, async () =>
        {
            await _scanGate.WaitAsync(ct);
            try
            {
                var progress = new Progress<int>(n => { if (announce && _status.IsBusy) _status.Message = $"Lettura della cartella di lavoro: {Labels.Projects(n)}…"; });
                var (scan, cards) = await Task.Run(() =>
                {
                    var result = LibraryScanner.Scan(root, progress, ct);
                    _index.ReplaceProjects(root, result.Projects);
                    return (result, result.Projects.Select(ToCard).ToList());
                }, ct);
                (_archives, _folders) = (scan.Archives, scan.Folders);
                _isScanned = true;
                Show(cards);
                if (announce) _status.Message = scan.Unreadable.Count == 0 ? "Libreria aggiornata." : $"Libreria aggiornata. {Labels.Count(scan.Unreadable.Count, "cartella non leggibile", "cartelle non leggibili")}.";
            }
            finally
            {
                _scanGate.Release();
            }
        });
        if (ct.IsCancellationRequested) return;
        await FindNewAsync();
        StartPreviews(root, ct);
    }

    private sealed record Found(string Source, SourceInfo Info, ProjectMetadata? Extra = null, Project? InLibrary = null, bool IsTemporary = false);

    /// <summary>Cerca novità nella libreria, nelle cartelle analizzate e tra i download del browser. Propone soltanto.</summary>
    public async Task FindNewAsync()
    {
        if (_finding)
        {
            _findAgain = true;
            return;
        }
        _finding = true;
        try
        {
            do
            {
                _findAgain = false;
                if (Root is not { } root) return;
                var (projects, used, archives, folders, pages) = (Projects, UsedCategories, _archives, WatchedFolders.ToList(), new Dictionary<string, ProjectMetadata>(_pages, StringComparer.OrdinalIgnoreCase));
                var (found, waiting) = await Task.Run(() => Collect(root, projects, used, archives, folders, pages));
                if (!root.Equals(Root, StringComparison.OrdinalIgnoreCase)) return;
                // Una proposta già mostrata resta com'è: l'utente può averne cambiato la categoria.
                var old = Pending.ToDictionary(p => p.Source, StringComparer.OrdinalIgnoreCase);
                var next = found.Select(f => old.TryGetValue(f.Source, out var p) && p.Note == NoteFor(f.Info) ? p : ToProposal(f)).ToList();
                if (!next.SequenceEqual(Pending))
                {
                    Pending.Clear();
                    foreach (var item in next) Pending.Add(item);
                    PendingChanged();
                }
                if (waiting) _ = FindLaterAsync(_rootLifetime.Token);
            }
            while (_findAgain);
        }
        finally
        {
            _finding = false;
        }
    }

    private (List<Found> Items, bool Waiting) Collect(string root, IReadOnlyList<Project> projects, IReadOnlyList<string> used, IReadOnlyList<string> archives, List<string> folders,
        Dictionary<string, ProjectMetadata> pages)
    {
        var items = new List<Found>();
        var waiting = false;
        foreach (var archive in archives.Where(File.Exists))
            Try(archive, () =>
            {
                if (!Inbox.IsReady(archive)) waiting = true;
                else if (ProjectImporter.HasModels(archive)) Add(archive);
            });
        // Cartelle messe direttamente nella libreria e mai salvate: manca solo la categoria.
        foreach (var project in projects.Where(p => p is { IsLoose: false, Category: "", Metadata.Name: null, RelativePath.Length: > 0 }))
            Try(Path.Combine(root, project.RelativePath), () => Add(Path.Combine(root, project.RelativePath), project));
        foreach (var file in projects.Where(p => p.RelativePath.Length == 0).SelectMany(p => p.Models).Select(m => Path.Combine(root, m.RelativePath)).Where(File.Exists))
            Try(file, () => Add(file));
        foreach (var folder in folders)
        {
            Inbox.Result result;
            try { result = _inbox.Find(folder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            waiting |= result.Waiting;
            foreach (var item in result.Items.Where(i => !ProjectImporter.IsInside(root, i) && !ProjectImporter.IsInside(i, root))) Try(item, () => Add(item));
        }
        if (Directory.Exists(_browserDownloads))
            foreach (var file in Directory.EnumerateFiles(_browserDownloads, "*", SearchOption.AllDirectories).Where(f => FileKinds.Of(f) is FileKind.Model or FileKind.Source || (f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && Inbox.IsReady(f))))
                Try(file, () => Add(file, temporary: true));
        return (items, waiting);

        void Add(string source, Project? inLibrary = null, bool temporary = false)
        {
            if (_inbox.IsSeen(source) || items.Any(i => i.Source.Equals(source, StringComparison.OrdinalIgnoreCase))) return;
            var extra = pages.GetValueOrDefault(source);
            items.Add(new Found(source, ProjectImporter.Inspect(root, source, inLibrary is null ? projects : [], used, extra), extra, inLibrary, temporary));
        }

        static void Try(string source, Action action)
        {
            try { action(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException) { /* illeggibile ora: si riprova alla prossima modifica */ }
        }
    }

    private static string NoteFor(SourceInfo info) => info.Existing is { } project ? $"Già presente: aggiunge i file mancanti a «{project.Name}»" : Labels.Models(info.Models);

    private static ImportProposal ToProposal(Found f) => new()
    {
        Source = f.Source, Name = f.Info.Name, Author = f.Info.Author ?? "", Note = NoteFor(f.Info), Category = CategoryCatalog.TitleOf(f.Info.Category), Extra = f.Extra, InLibrary = f.InLibrary, IsTemporary = f.IsTemporary,
    };

    private void PendingChanged()
    {
        OnPropertyChanged(nameof(HasPending));
        OnPropertyChanged(nameof(HasOnePending));
        OnPropertyChanged(nameof(PendingLabel));
    }

    private async Task FindLaterAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(3), ct); }
        catch (OperationCanceledException) { return; }
        await FindNewAsync();
    }

    /// <summary>Accetta la proposta mostrata nell'avviso.</summary>
    [RelayCommand]
    private Task ConfirmPendingAsync() => ApplyAsync([.. Pending.Take(1)], RecycleOriginals);

    [RelayCommand]
    private Task ReviewPendingAsync() => ReviewAsync([.. Pending], RecycleOriginals);

    [RelayCommand]
    private Task IgnorePendingAsync() => _status.RunAsync(null, async () =>
    {
        var items = Pending.ToList();
        await Task.Run(() =>
        {
            _inbox.MarkSeen(items.Select(i => i.Source));
            foreach (var item in items.Where(i => i.IsTemporary)) RecycleBin.Send(item.Source);
        });
        await FindNewAsync();
    });

    /// <summary>Un file scaricato dal browser dell'app: la conferma si chiede subito.</summary>
    public async Task AddDownloadAsync(string file, ProjectMetadata? page)
    {
        if (page is not null) _pages[file] = page;
        await FindNewAsync();
        while (_finding) await Task.Delay(100);
        var item = Pending.FirstOrDefault(p => p.Source.Equals(file, StringComparison.OrdinalIgnoreCase));
        if (item is null) _status.Message = Root is null ? "Scegli prima la cartella di lavoro: il download resta in attesa." : $"{Path.GetFileName(file)}: nessun modello 3D riconosciuto.";
        else await ReviewAsync([item], recycle: true);
    }

    public string NewDownloadFolder() => Directory.CreateDirectory(Path.Combine(_browserDownloads, Guid.NewGuid().ToString("N"))).FullName;

    private async Task ReviewAsync(IReadOnlyList<ImportProposal> items, bool recycle)
    {
        if (items.Count == 0) return;
        foreach (var item in items) item.Categories = Categories;
        var dialog = new Views.ImportDialog(items, recycle) { Owner = Application.Current.MainWindow };
        if ((Views.ImportDialog.ShowHook is { } hook ? hook(dialog) : dialog.ShowDialog()) == true) await ApplyAsync(dialog.Selected, dialog.MoveToRecycleBin);
        else PendingChanged();
    }

    private async Task ApplyAsync(IReadOnlyList<ImportProposal> items, bool recycle)
    {
        if (Root is not { } root || items.Count == 0) return;
        // Un progetto già nella libreria cambia cartella: il pannello aperto potrebbe essere il suo.
        if (items.Any(i => i.InLibrary is not null) && !await ConfirmLeaveAsync()) return;
        var done = new List<string>();
        var failures = new List<string>();
        StopPreviews();
        await RunExclusiveAsync(() => _status.RunAsync("Importazione…", async () =>
        {
            foreach (var item in items)
            {
                _status.Message = $"Importazione di {item.Name}…";
                try
                {
                    done.Add(await Task.Run(() => ApplyOne(root, item, recycle)));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
                {
                    failures.Add($"{Path.GetFileName(item.Source)}: {e.Message}");
                }
            }
        }));
        await RefreshAsync();
        var summary = done.Count switch { 0 => "", 1 => $"Importato: {done[0]}. ", _ => $"Importati {Labels.Projects(done.Count)}. " };
        _status.Message = failures.Count == 0 ? summary.Trim() : $"{summary}Non riusciti: {failures.Count}.";
        if (failures.Count > 0) MessageDialog.ShowProblems("Elementi non importati", failures);
    }

    private string ApplyOne(string root, ImportProposal item, bool recycle)
    {
        // Si parte sempre da una lettura nuova: tra la proposta e la conferma la libreria può essere cambiata.
        var projects = LibraryScanner.Scan(root).Projects;
        if (item.InLibrary is { } own)
        {
            var category = NameNormalizer.SnakePath(item.Category);
            if (category.Length == 0) category = CategorySuggester.Suggest(own.Name, own.Metadata.Tags, []);
            var plan = ReorganizePlanner.Plan(root, [.. projects.Select(p => p.RelativePath.Equals(own.RelativePath, StringComparison.OrdinalIgnoreCase) ? p with { Category = category } : p)])
                .Where(p => p.Project.RelativePath.Equals(own.RelativePath, StringComparison.OrdinalIgnoreCase)).ToList();
            if (_reorganizer.Apply(root, plan).Failures is [var problem, ..]) throw new IOException(problem);
            return $"{own.Name} in {Labels.Category(category)}";
        }
        var result = _importer.Add(root, item.Source, projects, item.Category, item.Extra);
        // L'importazione è completa: se il Cestino non risponde non va riproposta.
        _inbox.MarkSeen([item.Source]);
        if (item.IsTemporary) Directory.Delete(Path.GetDirectoryName(item.Source)!, recursive: true);
        else if (recycle)
        {
            RecycleBin.Send(item.Source);
            RemoveIfEmpty(root, Path.GetDirectoryName(item.Source)!);
        }
        return !result.Merged ? $"{result.Name} in {Labels.Category(result.Category)}" : result.Added == 0 ? $"{result.Name} era già completo" : $"{result.Name}, {result.Added} file aggiunti";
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

    private static ProjectCard ToCard(Project project) => new(project, ProjectCard.Sign(project));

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
            _updating = target is not null && (ReferenceEquals(target, previous) || Detail is { IsDirty: true } || Detail?.IsSameProject(target) == true);
            SelectedCard = target;
            _updating = false;
            if (target is null && selected is not null) CloseDetail();
        }
        BuildTree();
        OnPropertyChanged(nameof(Categories));
        ApplyFilter();
    }

    private const string PersonalSection = "Le tue categorie";
    private const string SiteSection = "Categorie Thingiverse";

    private void BuildTree()
    {
        var expanded = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        Walk(Tree);
        Tree.Clear();
        Tree.Add(new TreeNode(NodeKind.All, "Tutti i progetti", "") { Count = Cards.Count });
        Tree.Add(new TreeNode(NodeKind.Favorites, "Preferiti", "") { Count = Cards.Count(c => c.Project.Metadata.Favorite) });
        var personal = new TreeNode(NodeKind.Section, PersonalSection, "") { IsExpanded = expanded.GetValueOrDefault(PersonalSection, true) };
        var site = new TreeNode(NodeKind.Section, SiteSection, "") { IsExpanded = expanded.GetValueOrDefault(SiteSection, true) };
        Tree.Add(personal);
        Tree.Add(site);
        var nodes = new Dictionary<string, TreeNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in CategoryPaths) Node(path);
        var repeated = Cards.GroupBy(c => c.Project.Name, StringComparer.CurrentCultureIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        foreach (var card in Cards.OrderBy(c => c.Project.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var p = card.Project;
            var parent = Node(p.Category);
            for (var path = p.Category; path.Length > 0; path = Path.GetDirectoryName(path) ?? "") Node(path).Count++;
            if (p.Category.Length == 0) parent.Count++;
            (CategoryCatalog.Contains(p.Category) ? site : personal).Count++;
            // L'autore distingue i progetti con lo stesso nome.
            parent.Children.Add(new TreeNode(NodeKind.Project, repeated.Contains(p.Name) && p.Metadata.Author is { Length: > 0 } author ? $"{p.Name} · {author}" : p.Name, p.RelativePath));
        }
        if (_node is not null)
        {
            var selected = Find(Tree);
            // Categoria tolta, rinominata o svuotata: il vecchio filtro mostrerebbe una libreria vuota.
            if (selected is null) (_node, selected) = (null, Tree[0]);
            selected.IsSelected = true;
        }

        TreeNode Node(string path)
        {
            var key = NameNormalizer.SnakePath(path);
            if (nodes.TryGetValue(key, out var node)) return node;
            var parent = Path.GetDirectoryName(path) is { Length: > 0 } up ? Node(up) : CategoryCatalog.Contains(path) ? site : personal;
            node = new TreeNode(NodeKind.Category, path.Length == 0 ? "Senza categoria" : Path.GetFileName(CategoryCatalog.TitleOf(path)), path) { IsExpanded = expanded.GetValueOrDefault(path.Length == 0 ? "Senza categoria" : path) };
            nodes.Add(key, node);
            parent.Children.Add(node);
            return node;
        }

        void Walk(IEnumerable<TreeNode> list)
        {
            foreach (var n in list)
            {
                expanded[n.Path.Length == 0 ? n.Label : n.Path] = n.IsExpanded;
                Walk(n.Children);
            }
        }

        TreeNode? Find(IEnumerable<TreeNode> list)
        {
            foreach (var n in list)
                if ((n.IsSame(_node) ? n : Find(n.Children)) is { } found) return found;
            return null;
        }
    }

    public void SelectNode(TreeNode? node)
    {
        if (node is null) return;
        // Dopo una rilettura l'albero riseleziona lo stesso nodo: non è una scelta dell'utente.
        var same = node.IsSame(_node);
        _node = node;
        RenameCategoryCommand.NotifyCanExecuteChanged();
        RemoveCategoryCommand.NotifyCanExecuteChanged();
        if (same) return;
        ApplyFilter();
        if (node.Kind == NodeKind.Project) SelectedCard = Cards.FirstOrDefault(c => c.Project.RelativePath.Equals(node.Path, StringComparison.OrdinalIgnoreCase));
    }

    [RelayCommand]
    private async Task AddCategoryAsync()
    {
        if (Root is not { } root) return;
        var start = _node is { Kind: NodeKind.Category, Path.Length: > 0 } ? CategoryCatalog.TitleOf(_node.Path) + "\\" : "";
        var dialog = new Views.CategoryDialog("Nuova categoria", "Scegli una categoria di Thingiverse o scrivine una tua. Usa \\ per le sottocategorie.", "Crea", start, Categories) { Owner = Application.Current.MainWindow };
        if ((Views.CategoryDialog.ShowHook is { } hook ? hook(dialog) : dialog.ShowDialog()) != true) return;
        var name = dialog.Category; // si legge qui: la modifica gira su un altro thread
        await ChangeCategoriesAsync(() => $"Categoria creata: {Labels.Category(CategoryFolders.Create(root, name))}.");
    }

    private bool CanChangeCategory => _node is { Kind: NodeKind.Category, Path.Length: > 0 } && !CategoryCatalog.IsFixed(_node.Path);

    [RelayCommand(CanExecute = nameof(CanChangeCategory))]
    private async Task RenameCategoryAsync()
    {
        if (Root is not { } root || _node is not { } node) return;
        var dialog = new Views.CategoryDialog("Rinomina categoria", $"Nuovo nome per «{node.Label}». I progetti al suo interno si spostano con la cartella.", "Rinomina", CategoryCatalog.TitleOf(node.Path), Categories) { Owner = Application.Current.MainWindow };
        if ((Views.CategoryDialog.ShowHook is { } hook ? hook(dialog) : dialog.ShowDialog()) != true) return;
        var name = dialog.Category;
        if (!await ConfirmLeaveAsync()) return;
        StopPreviews();
        await ChangeCategoriesAsync(() => $"Categoria rinominata: {Labels.Category(CategoryFolders.Rename(root, node.Path, name, LibraryScanner.Scan(root).Projects))}.");
    }

    [RelayCommand(CanExecute = nameof(CanChangeCategory))]
    private async Task RemoveCategoryAsync()
    {
        if (Root is not { } root || _node is not { } node) return;
        await ChangeCategoriesAsync(() =>
        {
            CategoryFolders.Remove(root, node.Path);
            return $"Categoria tolta: {node.Label}.";
        });
    }

    private async Task ChangeCategoriesAsync(Func<string> change)
    {
        var message = "";
        await RunExclusiveAsync(() => _status.RunAsync("Modifica delle categorie…", async () => message = await Task.Run(change)));
        if (message.Length == 0) return; // l'errore è già nella barra
        await RefreshAsync();
        _status.Message = message;
    }

    private bool Matches(ProjectCard card)
    {
        var p = card.Project;
        var inNode = _node?.Kind switch
        {
            NodeKind.Favorites => p.Metadata.Favorite,
            NodeKind.Section => CategoryCatalog.Contains(p.Category) == (_node.Label == SiteSection),
            NodeKind.Category => _node.Path.Length == 0 ? card.Category.Length == 0 : CategoryFolders.IsIn(card.Category, NameNormalizer.SnakePath(_node.Path)),
            NodeKind.Project => p.RelativePath.Equals(_node.Path, StringComparison.OrdinalIgnoreCase),
            _ => true,
        };
        if (!inNode) return false;
        foreach (var word in SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            bool Has(string? text) => text?.Contains(word, StringComparison.CurrentCultureIgnoreCase) == true;
            if (!(Has(p.Name) || Has(p.RelativePath) || Has(p.Category) || Has(CategoryCatalog.TitleOf(p.Category)) || Has(p.Metadata.ThingCode) || Has(p.Metadata.Author) || Has(p.Metadata.Notes)
                || p.Metadata.Tags.Any(Has) || p.Files.Any(f => Has(f.RelativePath)))) return false;
        }
        return true;
    }

    private void ApplyFilter()
    {
        View.Refresh();
        var count = View.Cast<object>().Count();
        Summary = count == Cards.Count ? Labels.Projects(count) : $"{count} di {Labels.Projects(Cards.Count)}";
        (IsFilteredEmpty, IsLibraryEmpty) = (count == 0 && Cards.Count > 0, Cards.Count == 0 && _isScanned);
        // Il filtro azzera la selezione: quando la scheda aperta torna visibile si riseleziona.
        if (SelectedCard is null && Detail is { } open && FindCard(open.Project.RelativePath) is { } card && Matches(card)) Select(card);
    }

    private ProjectCard? FindCard(string path) => Cards.FirstOrDefault(c => c.Project.RelativePath.Equals(path, StringComparison.OrdinalIgnoreCase));

    /// <summary>Cambia la selezione senza aprire il progetto.</summary>
    private void Select(ProjectCard? card)
    {
        var old = _updating;
        _updating = true;
        SelectedCard = card;
        _updating = old;
    }

    [RelayCommand]
    private void ClearFilters()
    {
        SearchText = "";
        if (Tree.Count > 0) Tree[0].IsSelected = true;
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    private bool _updating, _asking, _isScanned;

    partial void OnSelectedCardChanged(ProjectCard? value)
    {
        if (_updating || _asking) return;
        // Il filtro può togliere la scheda dalla vista: il dettaglio aperto resta visibile.
        if (value is null && Detail is not null && Cards.Any(c => c.Project.RelativePath == Detail.Project.RelativePath)) return;
        if (value is not null && Detail is { IsDirty: true } edited)
        {
            // La domanda arriva a selezione conclusa: un dialogo dentro il clic bloccherebbe la lista.
            var path = value.Project.RelativePath;
            if (!path.Equals(edited.Project.RelativePath, StringComparison.OrdinalIgnoreCase)) _ui.Post(_ => _ = LeaveForAsync(path), null);
            return;
        }
        OpenDetail(value);
    }

    private async Task LeaveForAsync(string path)
    {
        if (await ConfirmLeaveAsync())
        {
            if (FindCard(path) is not { } next) return;
            Select(next);
            OpenDetail(next);
        }
        else if (Detail is { } open) Select(FindCard(open.Project.RelativePath));
    }

    /// <summary>Chiede cosa fare delle modifiche non salvate. Falso se l'utente annulla o il salvataggio non riesce.</summary>
    public async Task<bool> ConfirmLeaveAsync()
    {
        if (Detail is not { IsDirty: true } detail) return true;
        if (_asking) return false;
        bool? answer;
        _asking = true;
        try { answer = MessageDialog.Ask("Modifiche non salvate", $"Salvare le modifiche a «{detail.Project.Name}»?", "Salva", "Non salvare"); }
        finally { _asking = false; }
        if (answer is null) return false;
        if (answer == false)
        {
            OpenDetail(FindCard(detail.Project.RelativePath));
            return true;
        }
        await detail.SaveCommand.ExecuteAsync(null);
        return !detail.IsDirty;
    }

    private void OpenDetail(ProjectCard? value)
    {
        var file = Detail is { } d && d.Project.RelativePath == value?.Project.RelativePath ? d.SelectedFile?.RelativePath : null;
        Detail?.Dispose();
        Detail = value is null || Root is null ? null : new DetailViewModel(Root, value.Project, file, this, _previews, _slicer, _status);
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
        var width = ThumbnailPixels;
        var first = cards.Where(c => c.ModelCount > 0 && (c.Thumbnail is null || c.ThumbnailWidth < width)).Select(c => (Card: (ProjectCard?)c, File: FullPath(c, c.Project.Models.First())));
        var rest = cards.SelectMany(c => c.Project.Models.Skip(1).Select(m => (Card: (ProjectCard?)null, File: FullPath(c, m))));
        var work = first.Concat(rest).ToList();
        var done = 0;
        try
        {
            await Parallel.ForEachAsync(work, new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = ct }, async (item, token) =>
            {
                var info = await _previews.GetAsync(item.File, token);
                var image = item.Card is not null && info.Hash is not null ? Shell.LoadImage(_previews.PathFor(info.Hash, PreviewView.Isometric), width) : null;
                var n = Interlocked.Increment(ref done);
                _ui.Post(_ =>
                {
                    if (item.Card is { } card) (card.Thumbnail, card.ThumbnailWidth, card.Problem) = (image, width, info.Error);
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

    public async Task ImportAsync(IReadOnlyList<string> sources)
    {
        if (Root is not { } root)
        {
            _status.Message = "Scegli prima la cartella di lavoro.";
            return;
        }
        var (projects, used) = (Projects, UsedCategories);
        var problems = new List<string>();
        var items = await Task.Run(() => sources.Select(source =>
        {
            try
            {
                return ToProposal(new Found(source, ProjectImporter.Inspect(root, source, projects, used)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            {
                problems.Add($"{Path.GetFileName(source)}: {e.Message}");
                return null;
            }
        }).OfType<ImportProposal>().ToList());
        if (problems.Count > 0) _status.Message = problems[0];
        // I file scelti a mano restano dove sono, a meno che l'utente chieda altro.
        await ReviewAsync(items, recycle: false);
    }

    private void StartWatchedFolders()
    {
        if (_settings.Current.WatchedFolders is null)
        {
            // Passaggio dalla 0.2: chi sorvegliava Download continua a farlo, ora con conferma.
            var old = _settings.Current;
            if (old.WatchDownloads) _inbox.Begin(Inbox.Downloads, old.WatchDownloadsSince);
            _settings.Update(s => s with { WatchedFolders = old.WatchDownloads ? [Inbox.Downloads] : [], WatchDownloads = false, WatchDownloadsSince = null });
        }
        foreach (var folder in _settings.Current.WatchedFolders!) WatchedFolders.Add(folder);
        WatchFolders();
    }

    private void WatchFolders()
    {
        foreach (var watcher in _folderWatchers) watcher.Dispose();
        _folderWatchers = [.. WatchedFolders.Where(Directory.Exists).Select(f => new LibraryWatcher(f, () => _ui.Post(_ => _ = FindNewAsync(), null), recursive: false))];
    }

    [RelayCommand]
    private async Task AddWatchedFolderAsync()
    {
        var dialog = new OpenFolderDialog { Title = "Scegli una cartella in cui cercare nuovi progetti" };
        if (dialog.ShowDialog() != true) return;
        var folder = dialog.FolderName;
        if (Root is { } root && ProjectImporter.IsInside(folder, root)) _status.Message = "Questa cartella fa già parte della libreria.";
        else if (WatchedFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)) _status.Message = "Questa cartella è già nell'elenco.";
        else
        {
            await _status.RunAsync("Lettura della cartella…", () => Task.Run(() => _inbox.Begin(folder)));
            WatchedFolders.Add(folder);
            SaveWatchedFolders();
            _status.Message = "Cartella aggiunta: verranno proposti i file nuovi da ora in poi.";
        }
    }

    [RelayCommand]
    private async Task RemoveWatchedFolderAsync(string folder)
    {
        WatchedFolders.Remove(folder);
        SaveWatchedFolders();
        await FindNewAsync();
    }

    private void SaveWatchedFolders()
    {
        _settings.Update(s => s with { WatchedFolders = [.. WatchedFolders] });
        WatchFolders();
    }

    public void Dispose()
    {
        _rootLifetime.Cancel();
        _watcher?.Dispose();
        foreach (var watcher in _folderWatchers) watcher.Dispose();
        Detail?.Dispose();
    }
}
