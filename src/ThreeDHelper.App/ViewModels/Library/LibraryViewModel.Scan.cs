using System.IO;
using CommunityToolkit.Mvvm.Input;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;

namespace ThreeDHelper.Ui.ViewModels;

/// <summary>Lettura delle cartelle e aggiornamento delle schede mostrate.</summary>
public sealed partial class LibraryViewModel
{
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
}
