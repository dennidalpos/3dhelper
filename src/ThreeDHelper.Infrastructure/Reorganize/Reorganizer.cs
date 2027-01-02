using ThreeDHelper.Infrastructure.Library;

namespace ThreeDHelper.Infrastructure.Reorganize;

public sealed record ReorganizeResult(int Completed, IReadOnlyList<string> Failures);

public sealed class Reorganizer(AppPaths paths)
{
    private readonly object _gate = new();

    public ReorganizeResult Apply(string root, IReadOnlyList<PlannedProject> plan, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        // Due operazioni sugli stessi file non devono mai sovrapporsi.
        if (!Monitor.TryEnter(_gate)) throw new IOException("Un riordino è già in corso.");
        try
        {
            return ApplyAll(root, plan, progress, ct);
        }
        finally
        {
            Monitor.Exit(_gate);
        }
    }

    private ReorganizeResult ApplyAll(string root, IReadOnlyList<PlannedProject> plan, IProgress<int>? progress, CancellationToken ct)
    {
        var failures = new List<string>();
        var completed = 0;
        using var journal = FileJournal.Create(paths, root);
        foreach (var item in plan)
        {
            if (ct.IsCancellationRequested) break; // mai a metà di un progetto
            var mark = journal.Mark;
            try
            {
                ApplyOne(root, item, journal);
                completed++;
                progress?.Report(completed);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                failures.Add($"{item.Project.RelativePath}: {Problems.Describe(e)}");
                failures.AddRange(journal.RollbackTo(mark));
            }
        }
        // Senza modifiche riuscite non c'è nulla da annullare: resta disponibile il riordino precedente.
        if (journal.Mark == 0) journal.Discard();
        return new ReorganizeResult(completed, failures);
    }

    public bool CanUndo(string root) => FileJournal.FindLast(paths, root) is not null;

    public IReadOnlyList<string> UndoLast(string root)
    {
        if (!Monitor.TryEnter(_gate)) throw new IOException("Un riordino è già in corso.");
        try
        {
            return FileJournal.FindLast(paths, root) is { } journal ? FileJournal.Undo(journal) : [];
        }
        finally
        {
            Monitor.Exit(_gate);
        }
    }

    private static void ApplyOne(string root, PlannedProject item, FileJournal journal)
    {
        var source = Path.Combine(root, item.Project.RelativePath);
        var target = Path.Combine(root, item.Target);
        // Dalla proposta alla conferma la scheda può essere cambiata: valgono i dati salvati adesso. Se non si può leggere, il progetto resta dov'è.
        var metadata = MetadataStore.Current(source, item.Metadata);
        metadata = metadata with { Name = metadata.Name ?? item.Metadata.Name, Category = item.Metadata.Category };
        foreach (var move in item.Moves) journal.Move(Path.Combine(root, move.From), Path.Combine(root, move.To));

        var oldSidecar = MetadataStore.PathFor(source);
        var newSidecar = MetadataStore.PathFor(target);
        if (File.Exists(oldSidecar) && !oldSidecar.Equals(newSidecar, StringComparison.OrdinalIgnoreCase)) journal.Move(oldSidecar, newSidecar);
        journal.Write(newSidecar, MetadataStore.Serialize(metadata), oldSidecar);

        foreach (var directory in item.Moves.Select(m => Path.GetDirectoryName(Path.Combine(root, m.To))!).Append(target).Distinct(StringComparer.OrdinalIgnoreCase)) journal.MatchCase(directory);

        foreach (var directory in item.Moves.Select(m => Path.GetDirectoryName(Path.Combine(root, m.From))!).Append(Path.GetDirectoryName(oldSidecar)!)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(d => d.Length))
            if (Directory.Exists(directory)) journal.RemoveEmptyUpwards(directory);
    }
}
