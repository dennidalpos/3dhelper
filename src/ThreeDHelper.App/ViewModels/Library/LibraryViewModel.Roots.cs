using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Infrastructure.Import;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Reorganize;
using ThreeDHelper.Ui.Controls;

namespace ThreeDHelper.Ui.ViewModels;

/// <summary>Cartelle della libreria: aggiunta, ordine, scollegamento e ritorno.</summary>
public sealed partial class LibraryViewModel
{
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
}
