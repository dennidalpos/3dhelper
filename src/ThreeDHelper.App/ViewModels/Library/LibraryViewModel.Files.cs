using System.IO;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Import;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Reorganize;
using ThreeDHelper.Ui.Controls;

namespace ThreeDHelper.Ui.ViewModels;

/// <summary>Eliminazione, unificazione e doppioni.</summary>
public sealed partial class LibraryViewModel
{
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
}
