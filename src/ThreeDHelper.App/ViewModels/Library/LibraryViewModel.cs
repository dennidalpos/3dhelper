using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Infrastructure.Import;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Previews;
using ThreeDHelper.Infrastructure.Reorganize;

namespace ThreeDHelper.Ui.ViewModels;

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
        foreach (var root in _settings.Current.LibraryRoots) Roots.Add(root);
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
            if (reads.Any(r => !r.IsCompleted)) await Task.WhenAll(reads).WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            await action();
        }
        finally
        {
            ResumeWatching();
            _fileGate.Release();
        }
    }

    public void Dispose()
    {
        _rootLifetime.Cancel();
        foreach (var watcher in _watchers.Values) watcher.Dispose();
        foreach (var watcher in _folderWatchers) watcher.Dispose();
        Detail?.Dispose();
    }
}
