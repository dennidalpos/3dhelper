using ThreeDHelper.Core.Library;

namespace ThreeDHelper.Infrastructure.Reorganize;

/// <summary>Percorsi relativi alla cartella di lavoro.</summary>
public sealed record FileMove(string From, string To);

public sealed record PlannedProject(Project Project, string Target, IReadOnlyList<FileMove> Moves, ProjectMetadata Metadata, string? Warning)
{
    public bool IsMoved => !Project.RelativePath.Equals(Target, StringComparison.OrdinalIgnoreCase);
}

public static class ReorganizePlanner
{
    private const int SafePathLength = 250;

    /// <summary>Calcola le proposte senza toccare il disco. I progetti già in ordine non compaiono.</summary>
    public static IReadOnlyList<PlannedProject> Plan(string root, IReadOnlyList<Project> projects)
    {
        var categories = projects.Select(p => NameNormalizer.CleanCategory(p.Category)).Where(c => c.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var wanted = projects.Where(p => p.RelativePath.Length > 0).Select(p => (Project: p, Target: Wanted(p, categories))).ToList();

        // Chi è già al posto giusto lo conserva; gli altri ricevono un suffisso in caso di conflitto.
        var used = wanted.Where(w => Same(w.Project.RelativePath, w.Target)).Select(w => w.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new List<PlannedProject>();
        foreach (var (project, clean) in wanted)
        {
            var desired = clean;
            var target = desired;
            if (!Same(project.RelativePath, desired))
            {
                // Due progetti con lo stesso nome si distinguono con l'autore; il numero serve solo se non basta.
                if (!IsFree(target) && NameNormalizer.WithAuthor(desired, project.Metadata.Author) is { } named) target = desired = named;
                for (var n = 2; !IsFree(target); n++) target = $"{desired} ({n})";
                used.Add(target);
            }
            var moves = MapFiles(project, target);
            if (moves.Count == 0 && Same(project.RelativePath, target)) continue;
            var metadata = project.Metadata with { Name = Path.GetFileName(target), Category = Path.GetDirectoryName(target) ?? "" };
            var longest = moves.Select(m => Path.Combine(root, m.To).Length).DefaultIfEmpty().Max();
            result.Add(new PlannedProject(project, target, moves, metadata, longest > SafePathLength ? "Percorso molto lungo: alcuni slicer potrebbero non aprirlo." : null));

            bool IsFree(string candidate) => !used.Contains(candidate)
                && (Same(candidate, project.RelativePath) || (!Directory.Exists(Path.Combine(root, candidate)) && !File.Exists(Path.Combine(root, candidate))));
        }
        return result;
    }

    private static string Wanted(Project project, HashSet<string> categories)
    {
        var category = NameNormalizer.CleanCategory(project.Category);
        if (category.Length == 0) category = CategorySuggester.Suggest(project.Name, project.Metadata.Tags, categories);
        if (categories.TryGetValue(category, out var existing)) category = existing;
        return Path.Combine(category, NameNormalizer.Clean(project.Name));
    }

    /// <summary>Associa ogni file alla cartella standard. I file già in una cartella standard vi restano.</summary>
    public static IReadOnlyList<FileMove> MapFiles(Project project, string target)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var moves = new List<FileMove>();
        foreach (var file in project.Files)
        {
            var parts = file.RelativePath.Split('\\');
            var folder = parts.Length > 1 && FileKinds.IsStandardFolder(parts[0])
                ? Path.GetDirectoryName(file.RelativePath)!
                : Path.Combine(FolderFor(file), Path.GetDirectoryName(file.RelativePath) ?? "");
            var name = NameNormalizer.CleanFileName(parts[^1]);
            var to = Path.Combine(target, folder, name);
            for (var n = 2; !used.Add(to); n++)
                to = Path.Combine(target, folder, $"{Path.GetFileNameWithoutExtension(name)} ({n}){Path.GetExtension(name)}");
            var from = Path.Combine(project.RelativePath, file.RelativePath);
            if (!from.Equals(to, StringComparison.Ordinal)) moves.Add(new FileMove(from, to));
        }
        return moves;
    }

    // I materiali OBJ devono restare accanto al modello che li richiama.
    private static string FolderFor(ProjectFile file) =>
        Path.GetExtension(file.RelativePath).Equals(".mtl", StringComparison.OrdinalIgnoreCase) ? "files" : FileKinds.FolderFor(file.Kind);

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
}
