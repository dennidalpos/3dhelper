using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Infrastructure.Import;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Reorganize;
using ThreeDHelper.Ui.Controls;

namespace ThreeDHelper.Ui.ViewModels;

/// <summary>Nuovi file: ricerca, proposte, importazione e cartelle sorvegliate.</summary>
public sealed partial class LibraryViewModel
{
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
        Source = f.Source,
        Name = f.Info.Name,
        Author = f.Info.Author ?? "",
        Note = NoteFor(f.Info),
        Category = CategoryCatalog.TitleOf(f.Info.Category),
        Extra = f.Extra,
        InLibrary = f.InLibrary,
        IsTemporary = f.IsTemporary,
        Root = f.Root,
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

    private async Task ReviewAsync(List<ImportProposal> items, bool recycle)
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
                    Root = root,
                    RelativePath = result.RelativePath,
                    IsImport = true,
                    Created = !result.Merged,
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
        foreach (var folder in _settings.Current.WatchedFolders) WatchedFolders.Add(folder);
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
}
