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

public sealed partial class ProjectCard(Project project, bool isAvailable = true) : ObservableObject
{
    public Project Project { get; } = project;
    /// <summary>Falso se la sua cartella è scollegata: la scheda viene dall'indice e non si può modificare.</summary>
    public bool IsAvailable { get; } = isAvailable;
    public double Opacity => IsAvailable ? 1 : 0.55;
    public string Signature { get; } = Sign(project, isAvailable);
    public int ModelCount { get; } = project.Models.Count();
    public string Author => Labels.Author(Project.Metadata.Author);
    /// <summary>Nome sul disco; i file sciolti nella radice non hanno una cartella propria.</summary>
    public string FileName { get; } = Path.GetFileName(project.RelativePath) is { Length: > 0 } name ? name : project.Name;
    /// <summary>File di cui è composto il progetto: modelli e sorgenti, non testi, foto o archivi.</summary>
    public int PartCount { get; } = project.Files.Count(IsPart);
    /// <summary>Numero di file mostrato sull'anteprima; nullo se è uno solo.</summary>
    public string? PartsBadge => PartCount > 1 ? $"{PartCount}" : null;
    public string Models => Labels.Models(ModelCount);
    /// <summary>Nell'elenco, dove l'anteprima è troppo piccola per il numero.</summary>
    public string Size => PartCount > 1 ? $"{PartCount} file" : Models;
    /// <summary>Numero e tipi dei file, dal più numeroso. Con un solo file basta il numero di modelli.</summary>
    public string Parts { get; } = project.Files.Count(IsPart) is > 1 and var count
        ? $"{count} file: " + string.Join(", ", project.Files.Where(IsPart).GroupBy(f => Path.GetExtension(f.RelativePath).TrimStart('.').ToUpperInvariant()).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Count()} {g.Key}"))
        : Labels.Models(project.Models.Count());
    public string Code => Labels.Code(Project.Metadata.ThingCode);
    /// <summary>Categoria in formato leggibile, mostrata sulla scheda.</summary>
    public string CategoryTitle => Labels.Category(Project.Category);
    /// <summary>Nome della cartella della libreria da cui viene il progetto.</summary>
    public string Origin => Labels.RootLabel(Project.Root);
    public string FullName => $"{Project.Name}, {Author}, {Parts}, {Code}, {CategoryTitle}{(IsAvailable ? "" : ", cartella non disponibile")}{(DuplicateLabel is { } label ? $", {label}" : "")}";
    /// <summary>Lo stesso progetto in altre cartelle della libreria.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DuplicateLabel), nameof(DuplicateBadge), nameof(FullName))] public partial IReadOnlyList<ProjectCopy> Duplicates { get; set; } = [];
    /// <summary>Sull'anteprima solo lo stesso progetto; i modelli in comune stanno nell'elenco e nel pannello.</summary>
    public string? DuplicateBadge => Duplicates.Count > 0 && Duplicates[0].IsCertain ? "In più cartelle" : null;
    public string? DuplicateLabel => Duplicates.Count == 0 ? null : Labels.Duplicate(Duplicates[0]);
    /// <summary>Categoria in snake_case, uguale anche per le cartelle non ancora riordinate.</summary>
    public string Category { get; } = NameNormalizer.SnakePath(project.Category);
    /// <summary>Larghezza in pixel con cui è stata letta l'anteprima.</summary>
    public int ThumbnailWidth { get; set; }
    [ObservableProperty] public partial ImageSource? Thumbnail { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PreviewMessage))] public partial string? Problem { get; set; }
    /// <summary>Titolo leggibile, lo stesso dell'albero e del pannello.</summary>
    public string Title => Project.Name;
    /// <summary>Dati completi più il nome sul disco, che può essere diverso dal titolo.</summary>
    public string Tip => $"{FullName}\nCartella: {FileName}";
    public DateTime Modified { get; } = project.Files.Count == 0 ? default : project.Files.Max(f => f.ModifiedUtc);
    public string? PreviewMessage => Problem is not null ? "Anteprima non disponibile" : ModelCount == 0 ? "Nessun modello" : null;

    private static bool IsPart(ProjectFile file) => file.Kind is FileKind.Model or FileKind.Source;

    public static string Sign(Project project, bool isAvailable = true) => JsonSerializer.Serialize(project) + (isAvailable ? "" : "!");
}

/// <summary>Ordine dei progetti nella libreria; il nome decide a parità di valore.</summary>
public sealed record SortChoice(string Key, string Label, Func<ProjectCard, ProjectCard, int> Order) : System.Collections.IComparer
{
    private static int ByName(ProjectCard a, ProjectCard b) => string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
    private static int ByText(string a, string b) => (a.Length == 0).CompareTo(b.Length == 0) is var empty and not 0 ? empty : string.Compare(a, b, StringComparison.CurrentCultureIgnoreCase); // i vuoti in fondo

    public static IReadOnlyList<SortChoice> All { get; } =
    [
        new("name", "Per nome", ByName),
        new("author", "Per autore", (a, b) => ByText(a.Project.Metadata.Author?.Trim() ?? "", b.Project.Metadata.Author?.Trim() ?? "")),
        new("category", "Per categoria", (a, b) => ByText(a.Project.Category.Length == 0 ? "" : a.CategoryTitle, b.Project.Category.Length == 0 ? "" : b.CategoryTitle)),
        new("date", "Per data dei file", (a, b) => b.Modified.CompareTo(a.Modified)),
    ];

    public int Compare(object? x, object? y)
    {
        var (a, b) = ((ProjectCard)x!, (ProjectCard)y!);
        if (Order(a, b) is var order and not 0) return order;
        if (ByName(a, b) is var name and not 0) return name;
        return string.Compare(a.Project.Root + a.Project.RelativePath, b.Project.Root + b.Project.RelativePath, StringComparison.OrdinalIgnoreCase);
    }
}

public enum NodeKind { All, Favorites, Section, Category, Project }

public sealed partial class TreeNode(NodeKind kind, string label, string path) : ObservableObject
{
    public NodeKind Kind { get; } = kind;
    public string Label { get; } = label;
    public string Path { get; } = path;
    /// <summary>Cartella della libreria, solo per i nodi progetto: le categorie sono unificate.</summary>
    public string Root { get; init; } = "";
    public int Count { get; set; }
    /// <summary>Solo per i nodi progetto: la categoria mostrata nella griglia quando lo si sceglie.</summary>
    public string Category { get; init; } = "";
    public string Text => Kind == NodeKind.Project ? Label : $"{Label} ({Count})";
    public string Tip => Kind == NodeKind.Project ? System.IO.Path.Combine(Root, Path) : Text;
    public FontWeight Weight => Kind is NodeKind.Project or NodeKind.Category ? FontWeights.Normal : FontWeights.SemiBold;
    public bool IsAvailable { get; init; } = true;
    /// <summary>Le categorie vuote e i progetti non disponibili restano visibili ma in secondo piano.</summary>
    public double Opacity => !IsAvailable || (Kind == NodeKind.Category && Count == 0) ? 0.6 : 1;
    public ObservableCollection<TreeNode> Children { get; } = [];
    [ObservableProperty] public partial bool IsExpanded { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    /// <summary>È il progetto aperto.</summary>
    [ObservableProperty] public partial bool IsCurrent { get; set; }
    /// <summary>È il progetto aperto o una delle voci che lo contengono.</summary>
    [ObservableProperty] public partial bool IsOnPath { get; set; }

    public bool IsSame(TreeNode? other) => other is not null && Kind == other.Kind && Label == other.Label
        && Path.Equals(other.Path, StringComparison.OrdinalIgnoreCase) && Root.Equals(other.Root, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Voce del filtro per cartella: il percorso vuoto mostra tutte le cartelle.</summary>
public sealed record RootChoice(string Path)
{
    public string Label => Path.Length == 0 ? "Tutte le cartelle" : Labels.RootLabel(Path);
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
    /// <summary>Cartella della libreria in cui importare. Per un progetto già presente è la sua e non si cambia.</summary>
    public string Root { get; set; } = "";
    public IReadOnlyList<string> RootChoices { get; set; } = [];
    public bool CanChooseRoot => InLibrary is null;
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
    private Task _previewing = Task.CompletedTask;
    private readonly Inbox _inbox;
    private readonly Reorganizer _reorganizer;
    private readonly string _browserDownloads;
    private readonly AppPaths _paths;
    private readonly UnifyLog _unifyLog;
    private List<(string File, Unification Item)> _unifications = [];
    private readonly Dictionary<string, LibraryWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private List<LibraryWatcher> _folderWatchers = [];
    // Schede, archivi e cartelle di categoria, per cartella della libreria.
    private readonly Dictionary<string, List<ProjectCard>> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IReadOnlyList<string>> _archives = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IReadOnlyList<string>> _folders = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _unavailable = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ProjectMetadata> _pages = new(StringComparer.OrdinalIgnoreCase);
    private bool _finding, _findAgain;
    private TreeNode? _node;
    // Importazioni e riordini cambiano gli stessi file: uno alla volta.
    private readonly SemaphoreSlim _fileGate = new(1);

    public LibraryViewModel(SettingsStore settings, LibraryIndex index, PreviewService previews, ProjectImporter importer, Inbox inbox, Reorganizer reorganizer, AppPaths paths, SlicerViewModel slicer, StatusViewModel status)
    {
        (_settings, _index, _previews, _importer, _inbox, _reorganizer, _slicer, _status) = (settings, index, previews, importer, inbox, reorganizer, slicer, status);
        _paths = paths;
        _browserDownloads = Path.Combine(paths.Root, "downloads");
        _unifyLog = new UnifyLog(paths);
        View = CollectionViewSource.GetDefaultView(Cards);
        View.Filter = o => Matches((ProjectCard)o);
        ((ListCollectionView)View).CustomSort = Sort;
        Roots.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Root));
            OnPropertyChanged(nameof(HasRoot));
            OnPropertyChanged(nameof(HasManyRoots));
            OnPropertyChanged(nameof(RootFilters));
        };
    }

    public ObservableCollection<ProjectCard> Cards { get; } = [];
    public ICollectionView View { get; }
    public ObservableCollection<TreeNode> Tree { get; } = [];
    public IReadOnlyList<SortChoice> SortChoices => SortChoice.All;
    public SortChoice Sort
    {
        get => SortChoice.All.FirstOrDefault(s => s.Key == _settings.Current.SortBy) ?? SortChoice.All[0];
        set
        {
            if (value is null || value == Sort) return;
            _settings.Update(s => s with { SortBy = value.Key });
            OnPropertyChanged();
            var open = SelectedCard;
            ((ListCollectionView)View).CustomSort = value;
            if (SelectedCard is null && open is not null) Select(open);
        }
    }
    public ObservableCollection<ImportProposal> Pending { get; } = [];
    public ObservableCollection<string> WatchedFolders { get; } = [];
    /// <summary>Cartelle della libreria, indipendenti. La prima è la destinazione predefinita delle importazioni.</summary>
    public ObservableCollection<string> Roots { get; } = [];
    public string? Root => Roots.FirstOrDefault();
    public bool HasRoot => Roots.Count > 0;
    private List<string> AvailableRoots => [.. Roots.Where(r => !_unavailable.Contains(r))];
    /// <summary>La principale, o la prima raggiungibile quando la principale è scollegata.</summary>
    private string? ImportRoot => AvailableRoots.FirstOrDefault();
    // Nelle prove sostituisce il Cestino vero.
    internal Action<string> Recycle { get; set; } = RecycleBin.Send;
    internal Func<string, bool> HasRecycleBin { get; set; } = RecycleBin.IsAvailableFor;
    internal Func<string, string?> FindRecycled { get; set; } = RecycleBin.Find;
    internal Action<string, string> RestoreRecycled { get; set; } = RecycleBin.Restore;
    /// <summary>Ogni quanto si controlla se una cartella scollegata è tornata.</summary>
    internal TimeSpan ReturnCheck { get; set; } = TimeSpan.FromSeconds(5);
    public bool HasManyRoots => Roots.Count > 1;
    public IReadOnlyList<RootChoice> RootFilters => [new(""), .. Roots.Select(r => new RootChoice(r))];
    /// <summary>La finestra principale la collega al salto alla scheda Riordina con le proposte per una cartella appena aggiunta.</summary>
    public Action<string>? ShowReorganize { get; set; }

    [ObservableProperty] public partial string RootFilter { get; set; } = "";
    partial void OnRootFilterChanged(string value)
    {
        // La casella azzera la scelta quando la voce sparisce dall'elenco.
        if (value is null) RootFilter = "";
        else ApplyFilter();
    }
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
            if (Cards.Any(c => c.Thumbnail is not null && c.ThumbnailWidth < ThumbnailPixels)) StartPreviews(_rootLifetime.Token);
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
        [.. Cards.Select(c => c.Project.Category).Concat(_folders.Values.SelectMany(f => f)).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    public IReadOnlyList<Project> Projects => [.. Cards.Select(c => c.Project)];

    private List<Project> ProjectsIn(string root) => [.. _cards.GetValueOrDefault(root, []).Select(c => c.Project)];

    private List<ProjectCard> MergedCards() => [.. Roots.SelectMany(r => _cards.GetValueOrDefault(r, []))];

    public async Task StartAsync()
    {
        StartWatchedFolders();
        foreach (var root in _settings.Current.LibraryRoots!) Roots.Add(root);
        foreach (var root in Roots.ToList())
        {
            (var exists, _cards[root]) = await Task.Run(() =>
            {
                var found = Directory.Exists(root);
                IReadOnlyList<Project> known;
                try { known = _index.LoadProjects(root); }
                catch (IndexException) { known = []; } // la lettura della cartella, subito dopo, non ne ha bisogno
                return (found, known.Select(p => new ProjectCard(p, found)).ToList());
            });
            if (!exists) _unavailable.Add(root);
        }
        _unifications = [.. await Task.Run(() => _unifyLog.Load())];
        Show(MergedCards());
        ResumeWatching();
        if (_unavailable.Count > 0) _ = WaitForReturnAsync(_rootLifetime.Token);
        if (_unavailable.Count > 0) _status.ShowProblem($"Cartelle non disponibili: {string.Join(", ", _unavailable)}.");
        await RefreshAsync();
        if (_settings.Problem is { } problem) _status.ShowProblem(problem);
    }

    [RelayCommand]
    private async Task AddRootAsync()
    {
        var dialog = new OpenFolderDialog { Title = "Aggiungi una cartella di progetti", InitialDirectory = Root ?? "" };
        if (dialog.ShowDialog() == true) await AdoptRootAsync(dialog.FolderName);
    }

    /// <summary>Aggiunge una cartella alla libreria e propone di normalizzarla. Nessun file si tocca senza conferma.</summary>
    public async Task AdoptRootAsync(string folder)
    {
        if (Roots.Any(r => r.TrimEnd('\\').Equals(folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
        {
            _status.ShowProblem("Questa cartella fa già parte della libreria.");
            return;
        }
        if (Roots.Any(r => ProjectImporter.IsInside(folder, r)))
        {
            _status.ShowProblem("Questa cartella è già dentro una cartella della libreria.");
            return;
        }
        if (Roots.Any(r => ProjectImporter.IsInside(r, folder)))
        {
            _status.ShowProblem("Questa cartella contiene già una cartella della libreria: aggiungile separatamente.");
            return;
        }
        ScanResult? scan = null;
        await _status.RunAsync($"Lettura di {Labels.RootLabel(folder)}…", async () =>
        {
            scan = await Task.Run(() =>
            {
                var result = LibraryScanner.Scan(folder);
                try { _index.ReplaceProjects(folder, result.Projects); }
                catch (IndexException) { } // ci riprova la prossima lettura
                return result;
            });
        });
        if (scan is null) return; // l'errore è già nella barra
        Roots.Add(folder);
        SaveRoots();
        (_cards[folder], _archives[folder], _folders[folder]) = ([.. scan.Projects.Select(ToCard)], scan.Archives, scan.Folders);
        _isScanned = true;
        Show(MergedCards());
        ResumeWatching();
        await FindNewAsync();
        StartPreviews(_rootLifetime.Token);
        _status.Message = $"Cartella aggiunta: {Labels.Projects(scan.Projects.Count)} in {Labels.RootLabel(folder)}.";
        var plan = ReorganizePlanner.Plan(folder, scan.Projects);
        if (plan.Count > 0 && MessageDialog.Ask("Metti in ordine la cartella",
            $"«{Labels.RootLabel(folder)}» ha {Labels.Projects(plan.Count)} da normalizzare ({plan.Sum(p => p.Moves.Count)} file da spostare).\nVuoi vedere le proposte? Finché non confermi, nessun file viene toccato.",
            "Mostra proposte") == true)
            ShowReorganize?.Invoke(folder);
    }

    /// <summary>Toglie una cartella dalla libreria: i file restano dove sono.</summary>
    [RelayCommand]
    private async Task RemoveRootAsync(string root)
    {
        if (Roots.FirstOrDefault(r => r.Equals(root, StringComparison.OrdinalIgnoreCase)) is not { } own) return;
        if (Detail is { } detail && detail.Project.Root.Equals(own, StringComparison.OrdinalIgnoreCase) && !await ConfirmLeaveAsync()) return;
        if (RootFilter.Equals(own, StringComparison.OrdinalIgnoreCase)) RootFilter = "";
        Roots.Remove(own);
        SaveRoots();
        if (_watchers.Remove(own, out var watcher)) watcher.Dispose();
        _cards.Remove(own);
        _archives.Remove(own);
        _folders.Remove(own);
        _unavailable.Remove(own);
        foreach (var item in Pending.Where(p => p.Root.Equals(own, StringComparison.OrdinalIgnoreCase)).ToList()) Pending.Remove(item);
        PendingChanged();
        if (Detail is { } open && open.Project.Root.Equals(own, StringComparison.OrdinalIgnoreCase))
        {
            SelectedCard = null;
            CloseDetail();
        }
        Show(MergedCards());
        StartPreviews(_rootLifetime.Token);
        await FindNewAsync();
        _status.Message = $"Cartella tolta dalla libreria: {Labels.RootLabel(own)}. I file restano dove sono.";
    }

    [RelayCommand]
    private Task MoveRootUpAsync(string root) => MoveRootAsync(root, -1);

    [RelayCommand]
    private Task MoveRootDownAsync(string root) => MoveRootAsync(root, 1);

    /// <summary>Cambia l'ordine delle cartelle: la prima è la principale. Nessun file si sposta.</summary>
    private async Task MoveRootAsync(string root, int step)
    {
        var from = Roots.IndexOf(root);
        var to = from + step;
        if (from < 0 || to < 0 || to >= Roots.Count) return;
        var (primary, destination) = (Root, ImportRoot);
        Roots.Move(from, to);
        SaveRoots();
        // I nuovi download ancora in attesa erano destinati alla vecchia principale: si ricalcolano.
        if (destination is not null && ImportRoot != destination)
            foreach (var item in Pending.Where(p => p.CanChooseRoot && p.Root == destination && !ProjectImporter.IsInside(p.Source, destination)).ToList()) Pending.Remove(item);
        PendingChanged();
        Show(MergedCards());
        await FindNewAsync();
        _status.Message = Root == primary ? "Ordine delle cartelle aggiornato." : $"Cartella principale: {Labels.RootLabel(Root!)}.";
    }

    [RelayCommand]
    private void OpenRootFolder(string root) => Shell.OpenFolder(root);

    /// <summary>Il pulsante Cartelle: elenco, aggiunta e rimozione senza passare dalle impostazioni.</summary>
    [RelayCommand]
    private async Task ManageRootsAsync()
    {
        var dialog = new Views.FoldersDialog(this) { Owner = Application.Current.MainWindow };
        if ((Views.FoldersDialog.ShowHook is { } hook ? hook(dialog) : dialog.ShowDialog()) != true) return;
        if (dialog.AddRequested) await AddRootAsync();
        else if (dialog.RootToRemove is { } root) await RemoveRootAsync(root);
    }

    private void SaveRoots() => _settings.Update(s => s with { LibraryRoots = [.. Roots], PendingRenames = [.. s.PendingRenames.Where(r => Roots.Contains(r.Root, StringComparer.OrdinalIgnoreCase))] });

    /// <summary>Sospende la sorveglianza durante le operazioni dell'app sui file.</summary>
    private void PauseWatching()
    {
        foreach (var watcher in _watchers.Values) watcher.Dispose();
        _watchers.Clear();
    }

    private void ResumeWatching()
    {
        PauseWatching();
        WatchAvailable();
    }

    private void WatchAvailable()
    {
        foreach (var root in AvailableRoots.Where(r => !_watchers.ContainsKey(r)))
            try { _watchers[root] = new LibraryWatcher(root, () => _ui.Post(_ => _ = ScanAsync(announce: false, onlyRoot: root), null)); }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { /* scollegata in questo istante: la prossima lettura la segnala */ }
    }

    /// <summary>La cartella non risponde: i suoi progetti restano visibili in secondo piano, come erano all'ultima lettura.</summary>
    private void MarkUnavailable(string root)
    {
        _unavailable.Add(root);
        _ = WaitForReturnAsync(_rootLifetime.Token);
        if (_watchers.Remove(root, out var watcher)) watcher.Dispose();
        _archives.Remove(root);
        _cards[root] = [.. _cards.GetValueOrDefault(root, []).Select(c => c.IsAvailable ? new ProjectCard(c.Project, false) { Thumbnail = c.Thumbnail, ThumbnailWidth = c.ThumbnailWidth } : c)];
    }

    private bool _waitingReturn;

    /// <summary>Finché manca una cartella controlla se è tornata e rilegge solo quella. Il controllo gira fuori dall'interfaccia: un percorso di rete può rispondere dopo molti secondi.</summary>
    private async Task WaitForReturnAsync(CancellationToken ct)
    {
        if (_waitingReturn) return;
        _waitingReturn = true;
        try
        {
            while (_unavailable.Count > 0)
            {
                await Task.Delay(ReturnCheck, ct);
                foreach (var root in _unavailable.ToList())
                {
                    if (!await Task.Run(() => Directory.Exists(root), ct) || !_unavailable.Contains(root) || _fileGate.CurrentCount == 0) continue;
                    await ScanAsync(announce: false, onlyRoot: root, probing: true);
                    if (!_unavailable.Contains(root) && !_status.IsBusy) _status.Message = $"Cartella di nuovo disponibile: {Labels.RootLabel(root)}.";
                }
            }
        }
        catch (OperationCanceledException) { }
        finally { _waitingReturn = false; }
    }

    private bool _offering;
    private readonly HashSet<PendingRename> _postponed = [];

    /// <summary>Propone di completare le rinomine di categoria fatte mentre una cartella era scollegata.</summary>
    private async Task OfferRenamesAsync()
    {
        if (_offering) return;
        _offering = true;
        try
        {
            foreach (var item in _settings.Current.PendingRenames.Where(r => AvailableRoots.Contains(r.Root, StringComparer.OrdinalIgnoreCase) && !_postponed.Contains(r)).ToList())
            {
                var answer = MessageDialog.Ask("Completare la rinomina",
                    $"La cartella «{Labels.RootLabel(item.Root)}» era scollegata quando hai rinominato la categoria «{Labels.Category(item.From)}» in «{Labels.Category(item.To)}».\nRinominarla anche lì?",
                    "Rinomina", "Lascia com'è");
                if (answer is null || (answer == true && !await ConfirmLeaveAsync()))
                {
                    _postponed.Add(item); // si richiede al prossimo avvio
                    continue;
                }
                _settings.Update(s => s with { PendingRenames = [.. s.PendingRenames.Where(r => r != item)] });
                if (answer == false) continue;
                StopPreviews();
                await ChangeCategoriesAsync(() =>
                {
                    var projects = LibraryScanner.Scan(item.Root).Projects;
                    return $"Categoria rinominata: {Labels.Category(CategoryFolders.Rename(_paths, item.From, item.To, [(item.Root, projects)]))}.";
                });
            }
        }
        finally { _offering = false; }
    }

    [RelayCommand]
    public Task RefreshAsync() => ScanAsync(announce: true);

    /// <summary>Rilegge la libreria senza messaggi.</summary>
    public Task RescanAsync() => ScanAsync(announce: false);

    /// <summary>La riscansione avviata dalla sorveglianza non annuncia nulla, così non copre l'esito di altre operazioni.</summary>
    private async Task ScanAsync(bool announce, string? onlyRoot = null, bool probing = false)
    {
        if (Roots.Count == 0) return;
        var ct = _rootLifetime.Token;
        var roots = onlyRoot is null ? Roots.ToList() : [onlyRoot];
        var many = Roots.Count > 1;
        await _status.RunAsync(announce ? "Lettura della libreria…" : null, async () =>
        {
            await _scanGate.WaitAsync(ct);
            try
            {
                var (unreadable, locked) = (0, 0);
                string? indexProblem = null;
                var missing = new List<string>();
                foreach (var root in roots)
                {
                    var progress = new Progress<int>(n =>
                    {
                        if (announce && _status.IsBusy)
                            _status.Message = many ? $"Lettura di {Labels.RootLabel(root)}: {Labels.Projects(n)}…" : $"Lettura della cartella di lavoro: {Labels.Projects(n)}…";
                    });
                    try
                    {
                        var (scan, cards) = await Task.Run(() =>
                        {
                            var result = LibraryScanner.Scan(root, progress, ct);
                            // Scollegata durante la lettura: il risultato è incompleto e non deve sostituire l'indice.
                            if (!Directory.Exists(root) || result.Unreadable.Any(u => u.TrimEnd('\\').Equals(root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) throw new DirectoryNotFoundException(root);
                            // Senza indice la libreria si vede lo stesso: la cartella è stata letta.
                            try { _index.ReplaceProjects(root, result.Projects); }
                            catch (IndexException e) { indexProblem = e.Message; }
                            return (result, result.Projects.Select(ToCard).ToList());
                        }, ct);
                        (_cards[root], _archives[root], _folders[root]) = (cards, scan.Archives, scan.Folders);
                        _unavailable.Remove(root);
                        unreadable += scan.Unreadable.Count;
                        locked += scan.Projects.Count(p => p.IsMetadataUnreadable);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        missing.Add(root);
                        if (Roots.Contains(root)) MarkUnavailable(root);
                    }
                }
                // Una cartella tornata si sorveglia di nuovo; durante un'operazione sui file ci pensa chi la esegue.
                if (_fileGate.CurrentCount > 0) WatchAvailable();
                _isScanned = true;
                Show(MergedCards());
                var problems = new List<string>();
                if (unreadable > 0) problems.Add($"{Labels.Count(unreadable, "cartella non leggibile", "cartelle non leggibili")}.");
                if (locked > 0) problems.Add($"{Labels.Count(locked, "progetto con la scheda non leggibile", "progetti con la scheda non leggibile")}: rileggi la libreria per rivederne i dati.");
                if (indexProblem is not null) problems.Add(indexProblem);
                if (announce && problems.Count == 0) _status.Message = "Libreria aggiornata.";
                else if (announce) _status.ShowProblem($"Libreria aggiornata. {string.Join(" ", problems)}");
                if (missing.Count > 0 && !probing) _status.ShowProblem($"Cartelle non disponibili: {string.Join(", ", missing)}.");
            }
            finally
            {
                _scanGate.Release();
            }
        });
        if (ct.IsCancellationRequested) return;
        await FindNewAsync();
        StartPreviews(ct);
        await OfferRenamesAsync();
    }

    private sealed record Found(string Root, string Source, SourceInfo Info, ProjectMetadata? Extra = null, Project? InLibrary = null, bool IsTemporary = false);

    private sealed record RootSnapshot(string Root, IReadOnlyList<Project> Projects, IReadOnlyList<string> Archives);

    /// <summary>Cerca novità nelle cartelle della libreria, nelle cartelle analizzate e tra i download del browser. Propone soltanto.</summary>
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
                var roots = Roots.ToList();
                if (ImportRoot is not { } primary)
                {
                    Pending.Clear();
                    PendingChanged();
                    return;
                }
                var available = AvailableRoots;
                var snapshots = available.Select(r => new RootSnapshot(r, ProjectsIn(r), _archives.GetValueOrDefault(r, []))).ToList();
                var (used, folders, pages) = (UsedCategories, WatchedFolders.ToList(), new Dictionary<string, ProjectMetadata>(_pages, StringComparer.OrdinalIgnoreCase));
                var (found, waiting) = await Task.Run(() => Collect(snapshots, roots, primary, used, folders, pages));
                // Le cartelle possono essere cambiate durante la lettura: si riprova con quelle attuali.
                if (!Roots.SequenceEqual(roots) || !AvailableRoots.SequenceEqual(available))
                {
                    _findAgain = true;
                    continue;
                }
                // Una proposta già mostrata resta com'è: l'utente può averne cambiato la categoria.
                var old = Pending.ToDictionary(p => p.Source, StringComparer.OrdinalIgnoreCase);
                var next = found.Select(f => old.TryGetValue(f.Source, out var p) && p.Note == NoteFor(f.Info) && available.Contains(p.Root) ? p : ToProposal(f)).ToList();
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

    private (List<Found> Items, bool Waiting) Collect(IReadOnlyList<RootSnapshot> roots, IReadOnlyList<string> all, string primary, IReadOnlyList<string> used, List<string> folders,
        Dictionary<string, ProjectMetadata> pages)
    {
        var items = new List<Found>();
        var waiting = false;
        foreach (var (root, projects, archives) in roots)
        {
            foreach (var archive in archives.Where(File.Exists))
                Try(archive, () =>
                {
                    if (!Inbox.IsReady(archive)) waiting = true;
                    else if (ProjectImporter.HasModels(archive)) Add(root, archive);
                });
            // Cartelle messe direttamente nella libreria e mai salvate: manca solo la categoria.
            foreach (var project in projects.Where(p => p is { IsLoose: false, Category: "", Metadata.Name: null, RelativePath.Length: > 0 }))
                Try(Path.Combine(root, project.RelativePath), () => Add(root, Path.Combine(root, project.RelativePath), project));
            foreach (var file in projects.Where(p => p.RelativePath.Length == 0).SelectMany(p => p.Models).Select(m => Path.Combine(root, m.RelativePath)).Where(File.Exists))
                Try(file, () => Add(root, file));
        }
        // Cartelle analizzate e download del browser: una sola proposta, verso la prima cartella della libreria.
        foreach (var folder in folders)
        {
            Inbox.Result result;
            try { result = _inbox.Find(folder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            waiting |= result.Waiting;
            foreach (var item in result.Items.Where(i => !all.Any(r => ProjectImporter.IsInside(r, i) || ProjectImporter.IsInside(i, r)))) Try(item, () => Add(primary, item));
        }
        if (Directory.Exists(_browserDownloads))
            foreach (var file in Directory.EnumerateFiles(_browserDownloads, "*", SearchOption.AllDirectories).Where(f => FileKinds.Of(f) is FileKind.Model or FileKind.Source || (f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && Inbox.IsReady(f))))
                Try(file, () => Add(primary, file, temporary: true));
        return (items, waiting);

        void Add(string root, string source, Project? inLibrary = null, bool temporary = false)
        {
            if (_inbox.IsSeen(source) || items.Any(i => i.Source.Equals(source, StringComparison.OrdinalIgnoreCase))) return;
            var extra = pages.GetValueOrDefault(source);
            var projects = roots.First(r => r.Root.Equals(root, StringComparison.OrdinalIgnoreCase)).Projects;
            items.Add(new Found(root, source, ProjectImporter.Inspect(root, source, inLibrary is null ? projects : [], used, extra), extra, inLibrary, temporary));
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
        Source = f.Source, Name = f.Info.Name, Author = f.Info.Author ?? "", Note = NoteFor(f.Info), Category = CategoryCatalog.TitleOf(f.Info.Category), Extra = f.Extra, InLibrary = f.InLibrary, IsTemporary = f.IsTemporary, Root = f.Root,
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
        if (item is null) _status.ShowProblem(Root is null ? "Aggiungi prima una cartella alla libreria: il download resta in attesa." : $"{Path.GetFileName(file)}: nessun modello 3D riconosciuto.");
        else await ReviewAsync([item], recycle: true);
    }

    public string NewDownloadFolder() => Directory.CreateDirectory(Path.Combine(_browserDownloads, Guid.NewGuid().ToString("N"))).FullName;

    private async Task ReviewAsync(IReadOnlyList<ImportProposal> items, bool recycle)
    {
        if (items.Count == 0) return;
        foreach (var item in items)
        {
            item.Categories = Categories;
            item.RootChoices = AvailableRoots;
        }
        var dialog = new Views.ImportDialog(items, recycle) { Owner = Application.Current.MainWindow };
        if ((Views.ImportDialog.ShowHook is { } hook ? hook(dialog) : dialog.ShowDialog()) == true) await ApplyAsync(dialog.Selected, dialog.MoveToRecycleBin);
        else PendingChanged();
    }

    private async Task ApplyAsync(IReadOnlyList<ImportProposal> items, bool recycle)
    {
        if (ImportRoot is not { } primary || items.Count == 0) return;
        // Un progetto già nella libreria cambia cartella: il pannello aperto potrebbe essere il suo.
        if (items.Any(i => i.InLibrary is not null) && !await ConfirmLeaveAsync()) return;
        var done = new List<string>();
        var failures = new List<string>();
        var kept = 0; // originali rimasti al loro posto perché il disco non ha il Cestino
        StopPreviews();
        using var stop = _status.AllowStop(items.Count);
        await RunExclusiveAsync(() => _status.RunAsync("Importazione…", async () =>
        {
            foreach (var item in items)
            {
                if (stop.Token.IsCancellationRequested) break; // mai a metà di un progetto
                _status.Message = $"Importazione di {item.Name}…";
                try
                {
                    var canRecycle = recycle && await Task.Run(() => HasRecycleBin(item.Source));
                    done.Add(await Task.Run(() => ApplyOne(item.Root.Length > 0 ? item.Root : primary, item, canRecycle)));
                    if (recycle && !canRecycle && !item.IsTemporary && item.InLibrary is null) kept++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
                {
                    failures.Add($"{Path.GetFileName(item.Source)}: {Infrastructure.Problems.Describe(e)}");
                }
            }
        }));
        _unifications = [.. await Task.Run(() => _unifyLog.Load())];
        await RefreshAsync();
        ShowUndo();
        var summary = done.Count switch { 0 => "", 1 => $"Importato: {done[0]}. ", _ => $"Importati {Labels.Projects(done.Count)}. " };
        if (items.Count - done.Count - failures.Count is > 0 and var left) summary = $"Importazione interrotta. {summary}{(left == 1 ? "Un elemento non è stato importato" : $"{left} elementi non sono stati importati")}: i file sono rimasti dov'erano. ";
        if (kept > 0) summary += kept == 1 ? "L'originale resta al suo posto: il suo disco non ha il Cestino. " : $"{kept} originali restano al loro posto: il loro disco non ha il Cestino. ";
        if (failures.Count == 0) _status.Message = summary.Trim();
        else _status.ShowProblem($"{summary}Non riusciti: {failures.Count}.");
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
            if (projects.Any(p => p.IsMetadataUnreadable && p.RelativePath.Equals(own.RelativePath, StringComparison.OrdinalIgnoreCase))) throw new IOException("la scheda del progetto non si può leggere. Chiudi il programma che la usa e riprova.");
            var plan = ReorganizePlanner.Plan(root, [.. projects.Select(p => p.RelativePath.Equals(own.RelativePath, StringComparison.OrdinalIgnoreCase) ? p with { Category = category } : p)])
                .Where(p => p.Project.RelativePath.Equals(own.RelativePath, StringComparison.OrdinalIgnoreCase)).ToList();
            if (_reorganizer.Apply(root, plan).Failures is [var problem, ..]) throw new IOException(problem);
            return $"{own.Name} in {Labels.Category(category)}";
        }
        var result = _importer.Add(root, item.Source, projects, item.Category, item.Extra);
        var folder = Path.Combine(root, result.RelativePath);
        // Il registro si scrive prima del Cestino: un'interruzione resta annullabile.
        if (!result.Merged || result.Added > 0)
            try
            {
                UnifyLog.Save(_unifyLog.NewFile(), new Unification
                {
                    Root = root, RelativePath = result.RelativePath, IsImport = true, Created = !result.Merged,
                    Added = result.Merged ? [.. result.AddedFiles.Select(f => UnifyLog.Describe(folder, Path.Combine(folder, f)))] : UnifyLog.FilesIn(folder),
                    Recycled = recycle && !item.IsTemporary ? [Path.GetFullPath(item.Source)] : [],
                });
            }
            catch when (result.Merged)
            {
                ProjectImporter.RemoveAdded(folder, result.AddedFiles); // senza registro non si potrebbe annullare
                throw;
            }
        // L'importazione è completa: se il Cestino non risponde non va riproposta.
        _inbox.MarkSeen([item.Source]);
        if (item.IsTemporary) Directory.Delete(Path.GetDirectoryName(item.Source)!, recursive: true);
        else if (recycle)
        {
            Recycle(item.Source);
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

    /// <summary>Elimina un progetto: nel Cestino o definitivamente. La scelta e la conferma sono di chi chiama.</summary>
    public async Task DeleteProjectAsync(Project project, bool permanent)
    {
        StopPreviews();
        var name = project.Name;
        var shared = project.IsLoose || HasNested(project, Projects);
        var done = false;
        await RunExclusiveAsync(() => _status.RunAsync("Eliminazione…", async () =>
        {
            await Task.Run(() =>
            {
                var folder = Path.Combine(project.Root, project.RelativePath);
                // La cartella contiene anche altri progetti: si eliminano solo i propri file, mai la cartella intera.
                if (shared)
                {
                    foreach (var file in project.Files) Remove(Path.Combine(folder, file.RelativePath), permanent);
                    var metadata = Path.Combine(folder, FileKinds.MetadataFolder);
                    if (permanent && Directory.Exists(metadata)) Directory.Delete(metadata, recursive: true);
                    else if (Directory.Exists(metadata)) RecycleSafely(metadata);
                    if (project.RelativePath.Length > 0) RemoveIfEmpty(project.Root, folder);
                }
                else if (permanent) Directory.Delete(folder, recursive: true);
                else RecycleSafely(folder);
            });
            done = true;
        }));
        if (!done) // l'errore è già nella barra; una parte dei file può essere già stata tolta
        {
            await RescanAsync();
            return;
        }
        if (Detail is { } detail && SamePlace(detail.Project, project))
        {
            SelectedCard = null;
            CloseDetail();
        }
        await RefreshAsync();
        _status.Message = permanent ? $"Eliminato definitivamente: {name}." : $"Spostato nel Cestino: {name}.";
    }

    /// <summary>Vero se dentro la cartella del progetto ci sono altri progetti.</summary>
    private static bool HasNested(Project project, IEnumerable<Project> all) =>
        all.Any(p => p.Root.Equals(project.Root, StringComparison.OrdinalIgnoreCase) && p.RelativePath.StartsWith(project.RelativePath + "\\", StringComparison.OrdinalIgnoreCase));

    private void Remove(string file, bool permanent)
    {
        if (permanent) File.Delete(file);
        else RecycleSafely(file);
    }

    /// <summary>Dove il Cestino manca Windows eliminerebbe per sempre: meglio fermarsi prima.</summary>
    private void RecycleSafely(string path)
    {
        if (!HasRecycleBin(path)) throw new IOException($"Questo disco non ha il Cestino: {path} andrebbe perso. Non è stato eliminato.");
        Recycle(path);
    }

    /// <summary>Elimina un solo file. Il progetto resta con gli altri, anche se era l'ultimo modello.</summary>
    public async Task DeleteFileAsync(Project project, ProjectFile file, bool permanent)
    {
        StopPreviews();
        var done = false;
        await RunExclusiveAsync(() => _status.RunAsync("Eliminazione…", async () =>
        {
            await Task.Run(() =>
            {
                var folder = Path.Combine(project.Root, project.RelativePath);
                var path = Path.Combine(folder, file.RelativePath);
                // Senza modelli una cartella mai salvata non verrebbe più letta come progetto: se ne salva la scheda.
                if (!project.IsLoose && !project.Files.Any(f => f != file && f.Kind is FileKind.Model or FileKind.Source) && MetadataStore.TryRead(folder) is null)
                    MetadataStore.Write(folder, project.Metadata with { Name = project.Name });
                Remove(path, permanent);
                if (Path.GetDirectoryName(path) is { } parent && !parent.Equals(folder, StringComparison.OrdinalIgnoreCase)) RemoveIfEmpty(project.Root, parent);
            });
            done = true;
        }));
        if (!done)
        {
            StartPreviews(_rootLifetime.Token);
            return;
        }
        await RefreshAsync();
        var name = Path.GetFileName(file.RelativePath);
        _status.Message = permanent ? $"Eliminato definitivamente: {name}." : $"Spostato nel Cestino: {name}.";
    }

    /// <summary>Unifica le copie dello stesso progetto: aggiunge a <paramref name="keep"/> i file mancanti e sposta le altre nel Cestino. La conferma è di chi chiama.</summary>
    public async Task UnifyAsync(Project keep, IReadOnlyList<Project> others)
    {
        if (others.Count == 0) return;
        StopPreviews();
        var (added, merged) = (0, 0);
        await RunExclusiveAsync(() => _status.RunAsync("Unificazione…", () => Task.Run(() =>
        {
            // Dalla segnalazione alla conferma i file possono essere cambiati: si riparte da una lettura nuova.
            Project Fresh(Project p, out IReadOnlyList<Project> all)
            {
                var found = (all = LibraryScanner.Scan(p.Root).Projects).FirstOrDefault(f => SamePlace(f, p) && !f.IsLoose)
                    ?? throw new IOException($"Il progetto non è più in {Path.Combine(p.Root, p.RelativePath)}: rileggi la libreria.");
                return !found.IsMetadataUnreadable ? found : throw new IOException($"La scheda di «{p.Name}» in {Labels.RootLabel(p.Root)} non si può leggere: chiudi il programma che la usa e riprova.");
            }
            if (others.FirstOrDefault(o => !HasRecycleBin(o.Root)) is { } unsafeCopy)
                throw new IOException($"«{Labels.RootLabel(unsafeCopy.Root)}» è su un disco senza Cestino e la sua copia andrebbe persa: tieni quella, oppure eliminala a mano. Non è stato cambiato nulla.");
            var owner = Fresh(keep, out _);
            var folder = Path.Combine(owner.Root, owner.RelativePath);
            var metadataFile = MetadataStore.PathFor(folder);
            var metadata = MetadataStore.Load(folder) ?? owner.Metadata;
            metadata = metadata with { Name = metadata.Name ?? owner.Name };
            var log = _unifyLog.NewFile();
            var record = new Unification { Root = owner.Root, RelativePath = owner.RelativePath, MetadataBefore = File.Exists(metadataFile) ? File.ReadAllText(metadataFile) : null };
            foreach (var other in others)
            {
                var extra = Fresh(other, out var around);
                var from = Path.Combine(extra.Root, extra.RelativePath);
                if (ProjectImporter.IsInside(from, folder) || HasNested(extra, around)) throw new IOException($"«{extra.Name}» contiene altri progetti o è dentro la copia da tenere: spostalo prima di unificare.");
                var result = _importer.MergeInto(owner, from);
                metadata = metadata.FillFrom(extra.Metadata);
                try
                {
                    MetadataStore.Write(folder, metadata);
                    // Il registro si scrive prima del Cestino: un'interruzione resta annullabile.
                    var next = record with
                    {
                        MetadataAfter = File.ReadAllText(metadataFile),
                        Added = [.. record.Added, .. result.AddedFiles.Select(f => UnifyLog.Describe(folder, Path.Combine(folder, f)))],
                        Recycled = [.. record.Recycled, from],
                    };
                    UnifyLog.Save(log, next);
                    record = next;
                }
                catch
                {
                    // Senza registro non si potrebbe annullare: si torna a com'era prima di questa copia.
                    ProjectImporter.RemoveAdded(folder, result.AddedFiles);
                    RestoreMetadata(metadataFile, record.MetadataAfter ?? record.MetadataBefore);
                    throw;
                }
                Recycle(from);
                added += result.Added;
                merged++;
            }
        })));
        _unifications = [.. await Task.Run(() => _unifyLog.Load())];
        if (merged < others.Count) // l'errore è già nella barra
        {
            await RescanAsync();
            ShowUndo();
            return;
        }
        var wasOpen = Detail is { } open && others.Any(o => SamePlace(open.Project, o));
        await RefreshAsync();
        if (wasOpen) SelectedCard = FindCard(keep.Root, keep.RelativePath);
        ShowUndo();
        _status.Message = $"Progetto unificato in {Labels.RootLabel(keep.Root)}: {(added == 0 ? "non mancava nessun file" : Labels.Count(added, "file aggiunto", "file aggiunti"))}. {(merged == 1 ? "L'altra copia è" : $"Le altre {merged} copie sono")} nel Cestino.";
    }

    private static void RestoreMetadata(string file, string? before)
    {
        try
        {
            if (before is null) File.Delete(file);
            else if (File.ReadAllText(file) != before) File.WriteAllText(file, before);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* l'errore da mostrare è quello che ha fermato l'unificazione */ }
    }

    private (string File, Unification Item)? LastUnification(Project project) =>
        _unifications.Where(u => u.Item.Root.Equals(project.Root, StringComparison.OrdinalIgnoreCase) && u.Item.RelativePath.Equals(project.RelativePath, StringComparison.OrdinalIgnoreCase))
            .Select(u => ((string, Unification)?)u).FirstOrDefault();

    private void ShowUndo()
    {
        if (Detail is { } open) open.Unified = LastUnification(open.Project)?.Item;
    }

    /// <summary>Annulla l'ultima unificazione o importazione di questo progetto: le copie o l'originale tornano dal Cestino e i file aggiunti ci vanno.</summary>
    public async Task UndoUnifyAsync(Project project)
    {
        if (LastUnification(project) is not { } last) return;
        StopPreviews();
        IReadOnlyList<string>? kept = null;
        await RunExclusiveAsync(() => _status.RunAsync(last.Item.IsImport ? "Annullamento dell'importazione…" : "Annullamento dell'unificazione…", async () => kept = await Task.Run(() =>
        {
            if (last.Item.IsImport && !HasRecycleBin(last.Item.Root)) throw new IOException($"«{Labels.RootLabel(last.Item.Root)}» è su un disco senza Cestino: i file importati andrebbero persi. Usa Elimina… se vuoi toglierli. Non è stato cambiato nulla.");
            return UnifyLog.Undo(last.File, last.Item, FindRecycled, RestoreRecycled, Recycle);
        })));
        _unifications = [.. await Task.Run(() => _unifyLog.Load())];
        if (kept is null)
        {
            await RescanAsync();
            ShowUndo();
            return;
        }
        if (last.Item.Created && !Directory.Exists(Path.Combine(last.Item.Root, last.Item.RelativePath)) && Detail is { } gone && SamePlace(gone.Project, project))
        {
            SelectedCard = null;
            CloseDetail();
        }
        await RefreshAsync();
        ShowUndo();
        _status.Message = last.Item.IsImport ? $"Importazione annullata: i file importati sono nel Cestino{(last.Item.Recycled.Count > 0 ? " e l'originale è tornato al suo posto" : "")}." : last.Item.Recycled.Count == 1 ? "Unificazione annullata: l'altra copia è tornata al suo posto." : $"Unificazione annullata: {last.Item.Recycled.Count} copie tornate al loro posto.";
        if (kept.Count > 0) MessageDialog.ShowProblems("Elementi lasciati com'erano", kept);
    }

    private int _duplicateRun;

    /// <summary>Aggiorna la segnalazione dei progetti presenti in più cartelle, con gli hash già calcolati per le anteprime.</summary>
    private async Task UpdateDuplicatesAsync()
    {
        var run = ++_duplicateRun;
        Dictionary<string, IReadOnlyList<ProjectCopy>> found = [];
        if (HasManyRoots)
        {
            var projects = Projects;
            await _status.RunAsync(null, () => Task.Run(() =>
            {
                var hashes = _index.LoadHashes();
                found = DuplicateFinder.Find(projects, (p, f) => hashes.TryGetValue(Path.Combine(p.Root, p.RelativePath, f.RelativePath), out var known)
                    && known.Size == f.Size && known.Modified == f.ModifiedUtc.Ticks ? known.Hash : null);
            }));
        }
        if (run != _duplicateRun) return;
        foreach (var card in Cards)
        {
            var next = found.GetValueOrDefault(Key(card.Project), []);
            if (next.Count > 0 || card.Duplicates.Count > 0) card.Duplicates = next;
        }
        ShowDuplicate();
    }

    /// <summary>Riporta nel pannello aperto la copia segnalata sulla scheda.</summary>
    private void ShowDuplicate()
    {
        if (Detail is { } open) open.Copies = FindCard(open.Project.Root, open.Project.RelativePath)?.Duplicates ?? [];
    }

    public bool IsAvailable(Project project) => !_unavailable.Contains(project.Root);

    /// <summary>Esegue una modifica ai file della libreria da sola e con la sorveglianza sospesa.</summary>
    public async Task RunExclusiveAsync(Func<Task> action)
    {
        await _fileGate.WaitAsync();
        PauseWatching();
        try
        {
            // Windows non sposta una cartella con un file aperto: si lasciano finire le letture dell'app, senza aspettarle all'infinito.
            var reads = new[] { Detail?.Reading ?? Task.CompletedTask, _previewRun is { IsCancellationRequested: true } ? _previewing : Task.CompletedTask };
            if (reads.Any(r => !r.IsCompleted)) await Task.WhenAny(Task.WhenAll(reads), Task.Delay(TimeSpan.FromSeconds(3)));
            await action();
        }
        finally
        {
            ResumeWatching();
            _fileGate.Release();
        }
    }

    private static ProjectCard ToCard(Project project) => new(project);

    // Con più cartelle lo stesso percorso relativo può esistere due volte: l'identità è cartella + percorso.
    private static string Key(Project project) => DuplicateFinder.Key(project);

    private static bool SamePlace(Project a, Project b) =>
        a.Root.Equals(b.Root, StringComparison.OrdinalIgnoreCase) && a.RelativePath.Equals(b.RelativePath, StringComparison.OrdinalIgnoreCase);

    private void Show(List<ProjectCard> fresh)
    {
        // Le schede invariate restano, così selezione, immagini e scorrimento non cambiano.
        var old = Cards.ToDictionary(c => Key(c.Project), StringComparer.OrdinalIgnoreCase);
        var selected = SelectedCard is { } current ? Key(current.Project) : null;
        var next = fresh.Select(c => old.TryGetValue(Key(c.Project), out var o) && o.Signature == c.Signature ? o : c).ToList();
        if (!next.SequenceEqual(Cards))
        {
            // Svuotare la lista azzera la selezione: il dettaglio si aggiorna solo alla fine, se serve.
            var previous = SelectedCard;
            _updating = true;
            Cards.Clear();
            foreach (var card in next) Cards.Add(card);
            var target = selected is null ? null : Cards.FirstOrDefault(c => Key(c.Project).Equals(selected, StringComparison.OrdinalIgnoreCase));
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
        var many = Roots.Count > 1;
        foreach (var card in Cards.OrderBy(c => c.Project.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var p = card.Project;
            var parent = Node(p.Category);
            for (var path = p.Category; path.Length > 0; path = Path.GetDirectoryName(path) ?? "") Node(path).Count++;
            if (p.Category.Length == 0) parent.Count++;
            (CategoryCatalog.Contains(p.Category) ? site : personal).Count++;
            // L'autore distingue i progetti con lo stesso nome; la cartella distingue i file sciolti di ogni radice.
            var label = repeated.Contains(p.Name) && p.Metadata.Author is { Length: > 0 } author ? $"{p.Name} · {author}" : p.Name;
            if (many && p.IsLoose) label += $" · {Labels.RootLabel(p.Root)}";
            parent.Children.Add(new TreeNode(NodeKind.Project, label, p.RelativePath) { Root = p.Root, IsAvailable = card.IsAvailable, Category = card.Category });
        }
        if (_node is not null)
        {
            var selected = Find(Tree);
            // Categoria tolta, rinominata o svuotata: il vecchio filtro mostrerebbe una libreria vuota.
            if (selected is null) (_node, selected) = (null, Tree[0]);
            else _node = selected; // un progetto può aver cambiato categoria
            selected.IsSelected = true;
        }
        ShowPosition();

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

    private List<TreeNode> _position = [];
    private string? _shownPosition;
    /// <summary>La vista la collega allo scorrimento dell'albero: voci dalla sezione al progetto aperto.</summary>
    internal Action<IReadOnlyList<TreeNode>>? RevealPosition { get; set; }

    partial void OnDetailChanged(DetailViewModel? value) => ShowPosition();

    /// <summary>Evidenzia nell'albero dove si trova il progetto aperto. La voce scelta, che filtra l'elenco, non cambia.</summary>
    private void ShowPosition()
    {
        foreach (var node in _position) (node.IsCurrent, node.IsOnPath) = (false, false);
        _position = Detail is { } open ? Trail(Tree, open.Project) : [];
        if (_position.Count == 0)
        {
            if (Detail is null) _shownPosition = null;
            return;
        }
        foreach (var node in _position) node.IsOnPath = true;
        _position[^1].IsCurrent = true;
        // I rami si aprono solo quando il progetto o la sua categoria cambiano: una rilettura non riapre quelli chiusi a mano.
        var place = $"{Key(Detail!.Project)}|{Detail.Project.Category}";
        if (place != _shownPosition)
            foreach (var node in _position.SkipLast(1)) node.IsExpanded = true;
        _shownPosition = place;
        if (_position.SkipLast(1).All(n => n.IsExpanded)) RevealPosition?.Invoke(_position);

        static List<TreeNode> Trail(IEnumerable<TreeNode> nodes, Project project)
        {
            foreach (var node in nodes)
            {
                if (node.Kind == NodeKind.Project && node.Root.Equals(project.Root, StringComparison.OrdinalIgnoreCase) && node.Path.Equals(project.RelativePath, StringComparison.OrdinalIgnoreCase)) return [node];
                if (Trail(node.Children, project) is { Count: > 0 } inner) return [node, .. inner];
            }
            return [];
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
        var card = node.Kind == NodeKind.Project ? FindCard(node.Root, node.Path) : null;
        // Il progetto scelto si deve vedere: ricerca e cartella che lo nascondono non valgono più.
        if (card is not null && !Matches(card)) (SearchText, RootFilter) = ("", "");
        ApplyFilter();
        if (card is not null) SelectedCard = card;
    }

    [RelayCommand]
    private async Task AddCategoryAsync()
    {
        if (ImportRoot is not { } root) return;
        var start = _node is { Kind: NodeKind.Category, Path.Length: > 0 } ? CategoryCatalog.TitleOf(_node.Path) + "\\" : "";
        var dialog = new Views.CategoryDialog("Nuova categoria", "Scegli una categoria di Thingiverse o scrivine una tua. Usa \\ per le sottocategorie.", "Crea", start, Categories, AvailableRoots) { Owner = Application.Current.MainWindow };
        if ((Views.CategoryDialog.ShowHook is { } hook ? hook(dialog) : dialog.ShowDialog()) != true) return;
        var name = dialog.Category; // si legge qui: la modifica gira su un altro thread
        root = dialog.Root ?? root;
        await ChangeCategoriesAsync(() => $"Categoria creata: {Labels.Category(CategoryFolders.Create(root, name))}.");
    }

    private bool CanChangeCategory => _node is { Kind: NodeKind.Category, Path.Length: > 0 } && !CategoryCatalog.IsFixed(_node.Path);

    [RelayCommand(CanExecute = nameof(CanChangeCategory))]
    private async Task RenameCategoryAsync()
    {
        if (!HasRoot || _node is not { } node) return;
        var dialog = new Views.CategoryDialog("Rinomina categoria", $"Nuovo nome per «{node.Label}». I progetti al suo interno si spostano con la cartella.", "Rinomina", CategoryCatalog.TitleOf(node.Path), Categories) { Owner = Application.Current.MainWindow };
        if ((Views.CategoryDialog.ShowHook is { } hook ? hook(dialog) : dialog.ShowDialog()) != true) return;
        var name = dialog.Category;
        if (!await ConfirmLeaveAsync()) return;
        StopPreviews();
        var roots = AvailableRoots;
        var absent = _unavailable.Where(r => _folders.GetValueOrDefault(r, []).Concat(ProjectsIn(r).Select(p => p.Category)).Any(c => CategoryFolders.IsIn(NameNormalizer.SnakePath(c), NameNormalizer.SnakePath(node.Path)))).ToList();
        List<PendingRename> waiting = [];
        var clean = "";
        // La categoria è unificata: si rinomina in ogni cartella della libreria che la contiene.
        await ChangeCategoriesAsync(() =>
        {
            var places = roots.Select(r => (Root: r, LibraryScanner.Scan(r).Projects))
                .Where(p => Directory.Exists(Path.Combine(p.Root, node.Path)) || p.Projects.Any(x => x.Metadata.Category is { } c && CategoryFolders.IsIn(c, node.Path))).ToList();
            if (places.Count > 0) clean = CategoryFolders.Rename(_paths, node.Path, name, places);
            waiting = [.. absent.Where(r => clean.Length > 0 && !clean.Equals(node.Path, StringComparison.Ordinal)).Select(r => new PendingRename(r, node.Path, clean))];
            return clean.Length == 0 ? throw new IOException("La categoria è solo in una cartella non disponibile: ricollegala per rinominarla.") : $"Categoria rinominata: {Labels.Category(clean)}.{(waiting.Count == 0 ? "" : $" In {string.Join(", ", waiting.Select(w => $"«{Labels.RootLabel(w.Root)}»"))}, scollegata, verrà proposta al suo ritorno.")}";
        }, () =>
        {
            // Una rinomina già in attesa verso questa categoria segue il nuovo nome.
            if (waiting.Count > 0 || _settings.Current.PendingRenames.Count > 0)
                _settings.Update(s => s with { PendingRenames = [.. s.PendingRenames.Select(r => clean.Length > 0 && CategoryFolders.IsIn(r.To, node.Path) ? r with { To = clean + r.To[node.Path.Length..] } : r)
                    .Where(r => !waiting.Any(w => w.Root == r.Root && w.From == r.From)), .. waiting] });
        });
    }

    [RelayCommand(CanExecute = nameof(CanChangeCategory))]
    private async Task RemoveCategoryAsync()
    {
        if (!HasRoot || _node is not { } node) return;
        await ChangeCategoriesAsync(() =>
        {
            foreach (var r in Roots.ToList())
                if (Directory.Exists(Path.Combine(r, node.Path))) CategoryFolders.Remove(r, node.Path);
            return $"Categoria tolta: {node.Label}.";
        });
    }

    private async Task ChangeCategoriesAsync(Func<string> change, Action? done = null)
    {
        var message = "";
        await RunExclusiveAsync(() => _status.RunAsync("Modifica delle categorie…", async () => message = await Task.Run(change)));
        if (message.Length == 0) return; // l'errore è già nella barra
        done?.Invoke();
        await RefreshAsync();
        _status.Message = message;
    }

    private bool Matches(ProjectCard card)
    {
        var p = card.Project;
        if (RootFilter is { Length: > 0 } && !p.Root.Equals(RootFilter, StringComparison.OrdinalIgnoreCase)) return false;
        var inNode = _node?.Kind switch
        {
            NodeKind.Favorites => p.Metadata.Favorite,
            NodeKind.Section => CategoryCatalog.Contains(p.Category) == (_node.Label == SiteSection),
            NodeKind.Category => InCategory(_node.Path),
            // Un progetto nell'albero mostra la sua categoria, non solo sé stesso.
            NodeKind.Project => InCategory(_node.Category),
            _ => true,
        };
        if (!inNode) return false;

        bool InCategory(string path) => path.Length == 0 ? card.Category.Length == 0 : CategoryFolders.IsIn(card.Category, NameNormalizer.SnakePath(path));

        foreach (var word in SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            bool Has(string? text) => text?.Contains(word, StringComparison.CurrentCultureIgnoreCase) == true;
            if (!(Has(p.Name) || Has(p.RelativePath) || Has(p.Root) || Has(p.Category) || Has(CategoryCatalog.TitleOf(p.Category)) || Has(p.Metadata.ThingCode) || Has(p.Metadata.Author) || Has(p.Metadata.Notes)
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
        if (SelectedCard is null && Detail is { } open && FindCard(open.Project.Root, open.Project.RelativePath) is { } card && Matches(card)) Select(card);
    }

    private ProjectCard? FindCard(string root, string path) =>
        Cards.FirstOrDefault(c => c.Project.Root.Equals(root, StringComparison.OrdinalIgnoreCase) && c.Project.RelativePath.Equals(path, StringComparison.OrdinalIgnoreCase));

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
        (SearchText, RootFilter) = ("", "");
        if (Tree.Count > 0) Tree[0].IsSelected = true;
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    private bool _updating, _asking, _isScanned;

    partial void OnSelectedCardChanged(ProjectCard? value)
    {
        if (_updating || _asking) return;
        // Il filtro può togliere la scheda dalla vista: il dettaglio aperto resta visibile.
        if (value is null && Detail is not null && Cards.Any(c => SamePlace(c.Project, Detail.Project))) return;
        if (value is not null && Detail is { IsDirty: true } edited)
        {
            // La domanda arriva a selezione conclusa: un dialogo dentro il clic bloccherebbe la lista.
            if (!SamePlace(value.Project, edited.Project)) _ui.Post(_ => _ = LeaveForAsync(value), null);
            return;
        }
        OpenDetail(value);
    }

    private async Task LeaveForAsync(ProjectCard card)
    {
        if (await ConfirmLeaveAsync())
        {
            if (FindCard(card.Project.Root, card.Project.RelativePath) is not { } next) return;
            Select(next);
            OpenDetail(next);
        }
        else if (Detail is { } open) Select(FindCard(open.Project.Root, open.Project.RelativePath));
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
            OpenDetail(FindCard(detail.Project.Root, detail.Project.RelativePath));
            return true;
        }
        await detail.SaveCommand.ExecuteAsync(null);
        return !detail.IsDirty;
    }

    private void OpenDetail(ProjectCard? value)
    {
        var file = Detail is { } d && value is not null && SamePlace(d.Project, value.Project) ? d.SelectedFile?.RelativePath : null;
        Detail?.Dispose();
        Detail = value is null ? null : new DetailViewModel(value.Project.Root, value.Project, file, this, _previews, _slicer, _status, value.IsAvailable);
        ShowDuplicate();
        ShowUndo();
    }

    private void CloseDetail()
    {
        Detail?.Dispose();
        Detail = null;
    }

    private void StartPreviews(CancellationToken lifetime)
    {
        StopPreviews();
        _ = UpdateDuplicatesAsync();
        var run = _previewRun = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        _previewing = Task.WhenAll(_previewing, CreatePreviewsAsync([.. Cards], run.Token));
    }

    private async Task CreatePreviewsAsync(List<ProjectCard> cards, CancellationToken ct)
    {
        // Prima una miniatura per scheda, poi tutti gli altri modelli.
        var width = ThumbnailPixels;
        foreach (var card in cards.Where(c => !c.IsAvailable && c.ModelCount > 0 && c.Thumbnail is null))
        {
            // Cartella scollegata: si mostra solo un'anteprima già pronta.
            var model = card.Project.Models.First();
            card.Thumbnail = await Task.Run(() => _previews.FindCached(FullPath(card, model), model.Size, model.ModifiedUtc) is { Hash: { } hash } ? Shell.LoadImage(_previews.PathFor(hash, PreviewView.Isometric), width) : null);
            if (card.Thumbnail is null) card.Problem = "La cartella non è disponibile.";
            else card.ThumbnailWidth = width;
        }
        cards = [.. cards.Where(c => c.IsAvailable)];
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
            // Ora gli hash ci sono tutti: si riconoscono anche i doppioni senza origine.
            if (work.Count > 0) await UpdateDuplicatesAsync();
        }
        catch (OperationCanceledException) { }

        string FullPath(ProjectCard c, ProjectFile f) => Path.Combine(c.Project.Root, c.Project.RelativePath, f.RelativePath);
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
        if (ImportRoot is not { } root)
        {
            _status.ShowProblem(HasRoot ? "Le cartelle della libreria non sono disponibili: ricollegale per importare." : "Aggiungi prima una cartella alla libreria.");
            return;
        }
        var (projects, used) = (ProjectsIn(root), UsedCategories);
        var problems = new List<string>();
        var items = await Task.Run(() => sources.Select(source =>
        {
            try
            {
                return ToProposal(new Found(root, source, ProjectImporter.Inspect(root, source, projects, used)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            {
                problems.Add($"{Path.GetFileName(source)}: {Infrastructure.Problems.Describe(e)}");
                return null;
            }
        }).OfType<ImportProposal>().ToList());
        if (problems.Count > 0) _status.ShowProblem(problems.Count == 1 ? problems[0] : $"{problems.Count} elementi non si possono importare.");
        if (problems.Count > 1) MessageDialog.ShowProblems("Elementi non importati", problems);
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
        if (Roots.Any(r => ProjectImporter.IsInside(folder, r))) _status.ShowProblem("Questa cartella fa già parte della libreria.");
        else if (WatchedFolders.Contains(folder, StringComparer.OrdinalIgnoreCase)) _status.ShowProblem("Questa cartella è già nell'elenco.");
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
        foreach (var watcher in _watchers.Values) watcher.Dispose();
        foreach (var watcher in _folderWatchers) watcher.Dispose();
        Detail?.Dispose();
    }
}
