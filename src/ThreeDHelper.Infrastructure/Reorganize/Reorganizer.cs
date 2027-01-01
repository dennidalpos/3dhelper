using ThreeDHelper.Infrastructure.Library;

namespace ThreeDHelper.Infrastructure.Reorganize;

public sealed record ReorganizeResult(int Completed, IReadOnlyList<string> Failures);

public sealed class Reorganizer(AppPaths paths)
{
    public ReorganizeResult Apply(string root, IReadOnlyList<PlannedProject> plan, IProgress<int>? progress = null, CancellationToken ct = default)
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
                failures.Add($"{item.Project.RelativePath}: {e.Message}");
                failures.AddRange(journal.RollbackTo(mark));
            }
        }
        return new ReorganizeResult(completed, failures);
    }

    public bool CanUndo(string root) => FileJournal.FindLast(paths, root) is not null;

    public IReadOnlyList<string> UndoLast(string root) => FileJournal.FindLast(paths, root) is { } journal ? FileJournal.Undo(journal) : [];

    private static void ApplyOne(string root, PlannedProject item, FileJournal journal)
    {
        var source = Path.Combine(root, item.Project.RelativePath);
        var target = Path.Combine(root, item.Target);
        foreach (var move in item.Moves) journal.Move(Path.Combine(root, move.From), Path.Combine(root, move.To));

        var oldSidecar = MetadataStore.PathFor(source);
        var newSidecar = MetadataStore.PathFor(target);
        if (File.Exists(oldSidecar) && !oldSidecar.Equals(newSidecar, StringComparison.OrdinalIgnoreCase)) journal.Move(oldSidecar, newSidecar);
        journal.Write(newSidecar, MetadataStore.Serialize(item.Metadata), oldSidecar);

        foreach (var directory in item.Moves.Select(m => Path.GetDirectoryName(Path.Combine(root, m.From))!).Append(Path.GetDirectoryName(oldSidecar)!)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(d => d.Length))
            if (Directory.Exists(directory)) journal.RemoveEmptyUpwards(directory);
    }
}
