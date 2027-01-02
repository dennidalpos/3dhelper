using ThreeDHelper.Core.Library;

namespace ThreeDHelper.Infrastructure.Reorganize;

/// <summary>Percorsi relativi alla cartella di lavoro.</summary>
public sealed record FileMove(string From, string To);

public sealed record PlannedProject(Project Project, string Target, IReadOnlyList<FileMove> Moves, ProjectMetadata Metadata, string? Warning)
{
    public bool IsMoved => !Project.RelativePath.Equals(Target, StringComparison.Ordinal);
}

public static class ReorganizePlanner
{
    private const int SafePathLength = 250;

    /// <summary>Calcola le proposte senza toccare il disco. I progetti già in ordine non compaiono.</summary>
    public static IReadOnlyList<PlannedProject> Plan(string root, IReadOnlyList<Project> projects)
    {
        var categories = projects.Select(p => NameNormalizer.SnakePath(p.Category)).Where(c => c.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var wanted = projects.Where(p => p.RelativePath.Length > 0).Select(p => (Project: p, Target: Wanted(p, categories))).ToList();

        // Chi è già al posto giusto lo conserva; gli altri ricevono un suffisso in caso di conflitto.
        var used = wanted.Where(w => Same(w.Project.RelativePath, w.Target)).Select(w => w.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new List<PlannedProject>();
        foreach (var (project, clean) in wanted)
        {
            // Senza la sua scheda nome e categoria sarebbero sbagliati.
            if (project.IsMetadataUnreadable) continue;
            var desired = clean;
            var target = desired;
            if (!Same(project.RelativePath, desired))
            {
                // Due progetti con lo stesso nome si distinguono con l'autore; il numero serve solo se non basta.
                if (!IsFree(target) && NameNormalizer.WithAuthor(desired, project.Metadata.Author) is { } named) target = desired = named;
                for (var n = 2; !IsFree(target); n++) target = $"{desired}_{n}";
                used.Add(target);
            }
            var moves = MapFiles(project, target);
            if (moves.Count == 0 && project.RelativePath.Equals(target, StringComparison.Ordinal)) continue;
            var metadata = project.Metadata with { Name = project.Name, Category = Path.GetDirectoryName(target) ?? "" };
            var longest = moves.Select(m => Path.Combine(root, m.To).Length).DefaultIfEmpty().Max();
            result.Add(new PlannedProject(project, target, moves, metadata, longest > SafePathLength ? "Percorso molto lungo: alcuni slicer potrebbero non aprirlo." : null));

            bool IsFree(string candidate) => !used.Contains(candidate)
                && (Same(candidate, project.RelativePath) || (!Directory.Exists(Path.Combine(root, candidate)) && !File.Exists(Path.Combine(root, candidate))));
        }
        return result;
    }

    private static string Wanted(Project project, HashSet<string> categories)
    {
        var category = NameNormalizer.SnakePath(project.Category);
        if (category.Length == 0) category = CategorySuggester.Suggest(project.Name, project.Metadata.Tags, categories);
        return Path.Combine(category, NameNormalizer.Snake(project.Name));
    }

    /// <summary>Associa ogni file alla cartella standard e a un nome in snake_case.</summary>
    public static IReadOnlyList<FileMove> MapFiles(Project project, string target)
    {
        var extensions = project.Files.Select(f => Path.GetExtension(f.RelativePath).ToLowerInvariant()).ToList();
        var hasMaterials = extensions.Contains(".mtl");
        var manyScripts = extensions.Count(e => e == ".scad") > 1;
        var wanted = project.Files.Select(f => (File: f, To: WantedFile(f))).ToList();
        // Chi ha già il nome giusto lo conserva: un altro file non deve prenderne il posto durante lo spostamento.
        var used = wanted.Where(w => Same(w.File.RelativePath, w.To)).Select(w => w.To).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var isSameFolder = Same(project.RelativePath, target);
        var moves = new List<FileMove>();
        foreach (var (file, clean) in wanted)
        {
            var to = clean;
            if (!Same(file.RelativePath, clean))
                for (var n = 2; !used.Add(to); n++) to = Path.Combine(Path.GetDirectoryName(clean)!, $"{Path.GetFileNameWithoutExtension(clean)}_{n}{Path.GetExtension(clean)}");
            if (!isSameFolder || !file.RelativePath.Equals(to, StringComparison.Ordinal)) moves.Add(new FileMove(Path.Combine(project.RelativePath, file.RelativePath), Path.Combine(target, to)));
        }
        return moves;

        string WantedFile(ProjectFile file)
        {
            var folder = Path.GetDirectoryName(file.RelativePath) ?? "";
            if (!FileKinds.IsStandardFolder(folder.Split('\\')[0])) folder = Path.Combine(FolderFor(file), folder);
            var name = Path.GetFileName(file.RelativePath);
            // OBJ, materiali e immagini si richiamano per nome, come gli script SCAD tra loro: rinominarli romperebbe il modello.
            var extension = Path.GetExtension(name).ToLowerInvariant();
            var isLinked = (hasMaterials && (extension is ".obj" or ".mtl" || (file.Kind == FileKind.Image && !folder.StartsWith("images", StringComparison.OrdinalIgnoreCase)))) || (manyScripts && extension == ".scad");
            return Path.Combine(NameNormalizer.SnakePath(folder), isLinked ? name : NameNormalizer.SnakeFile(name));
        }
    }

    // I materiali OBJ devono restare accanto al modello che li richiama.
    private static string FolderFor(ProjectFile file) =>
        Path.GetExtension(file.RelativePath).Equals(".mtl", StringComparison.OrdinalIgnoreCase) ? "files" : FileKinds.FolderFor(file.Kind);

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
}
