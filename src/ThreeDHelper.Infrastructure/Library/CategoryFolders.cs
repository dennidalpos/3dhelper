using ThreeDHelper.Core.Library;

namespace ThreeDHelper.Infrastructure.Library;

/// <summary>Aggiunge, rinomina e toglie le cartelle di categoria nella cartella di lavoro.</summary>
public static class CategoryFolders
{
    /// <returns>Il percorso relativo ripulito.</returns>
    public static string Create(string root, string category)
    {
        var clean = Clean(category);
        var path = Path.Combine(root, clean);
        if (File.Exists(path)) throw new IOException($"Esiste già un file con questo nome: {clean}");
        // Una categoria dentro un progetto verrebbe letta come parte del progetto.
        for (var parent = clean; parent.Length > 0; parent = Path.GetDirectoryName(parent) ?? "")
            if (File.Exists(MetadataStore.PathFor(Path.Combine(root, parent)))) throw new IOException($"«{parent}» è un progetto, non una categoria.");
        Directory.CreateDirectory(path);
        return clean;
    }

    /// <summary>Rinomina la cartella e aggiorna la categoria salvata nei suoi progetti.</summary>
    public static string Rename(string root, string category, string renamed, IReadOnlyList<Project> projects)
    {
        var clean = Clean(renamed);
        if (clean.Equals(category, StringComparison.Ordinal)) return clean;
        var (from, to) = (Path.Combine(root, category), Path.Combine(root, clean));
        if ((clean + "\\").StartsWith(category + "\\", StringComparison.OrdinalIgnoreCase) && clean.Length > category.Length) throw new IOException("Una categoria non può finire dentro sé stessa.");
        if (!clean.Equals(category, StringComparison.OrdinalIgnoreCase) && (Directory.Exists(to) || File.Exists(to))) throw new IOException($"La categoria «{clean}» esiste già.");
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        if (Directory.Exists(from)) Directory.Move(from, to);
        foreach (var project in projects.Where(p => p.Metadata.Category is { } c && IsIn(c, category)))
        {
            // La cartella del progetto si è spostata insieme alla categoria, a meno che stesse altrove.
            var relative = IsIn(project.RelativePath, category) ? clean + project.RelativePath[category.Length..] : project.RelativePath;
            MetadataStore.Write(Path.Combine(root, relative), project.Metadata with { Category = clean + project.Metadata.Category![category.Length..] });
        }
        return clean;
    }

    /// <summary>Toglie una categoria solo se non contiene file: i progetti non si eliminano mai da qui.</summary>
    public static void Remove(string root, string category)
    {
        // Il nome può precedere lo snake_case: si usa la cartella com'è, purché resti dentro la libreria.
        var path = Path.GetFullPath(Path.Combine(root, category));
        if (string.IsNullOrWhiteSpace(category) || !path.StartsWith(Path.GetFullPath(root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Categoria non valida.");
        if (!Directory.Exists(path)) return;
        if (Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }).Any())
            throw new IOException($"«{category}» contiene ancora dei file: sposta prima i suoi progetti in un'altra categoria.");
        Directory.Delete(path, recursive: true);
    }

    public static bool IsIn(string path, string category) =>
        path.Equals(category, StringComparison.OrdinalIgnoreCase) || path.StartsWith(category + "\\", StringComparison.OrdinalIgnoreCase);

    private static string Clean(string category) =>
        NameNormalizer.SnakePath(category) is { Length: > 0 } clean ? clean : throw new ArgumentException("Scrivi il nome della categoria.");
}
