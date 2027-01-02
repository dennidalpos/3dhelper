using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Reorganize;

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

    /// <summary>Rinomina la categoria in tutte le cartelle indicate e aggiorna quella salvata nei progetti. Se qualcosa non riesce, torna tutto com'era.</summary>
    public static string Rename(AppPaths paths, string category, string renamed, IReadOnlyList<(string Root, IReadOnlyList<Project> Projects)> places)
    {
        var journals = new List<FileJournal>();
        try
        {
            foreach (var (root, projects) in places)
            {
                var journal = FileJournal.Create(paths, root);
                journals.Add(journal);
                Rename(root, category, renamed, projects, journal);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            var problems = new List<string>();
            foreach (var journal in Enumerable.Reverse(journals))
            {
                var left = journal.RollbackTo(0);
                problems.AddRange(left);
                // Con problemi il registro resta: si può ritentare da «Annulla ultimo riordino…».
                if (left.Count == 0) journal.Discard();
                else journal.Dispose();
            }
            if (e is ArgumentException) throw;
            throw new IOException($"{Problems.Describe(e)} {(problems.Count == 0 ? "La categoria non è stata cambiata." : $"Non è stato possibile riportare tutto com'era: {string.Join("; ", problems)}.")}", e);
        }
        foreach (var journal in journals) journal.Discard();
        return Clean(renamed);
    }

    private static void Rename(string root, string category, string renamed, IReadOnlyList<Project> projects, FileJournal journal)
    {
        var clean = Clean(renamed);
        if (clean.Equals(category, StringComparison.Ordinal)) return;
        var (from, to) = (Path.Combine(root, category), Path.Combine(root, clean));
        if ((clean + "\\").StartsWith(category + "\\", StringComparison.OrdinalIgnoreCase) && clean.Length > category.Length) throw new IOException("Una categoria non può finire dentro sé stessa.");
        if (!clean.Equals(category, StringComparison.OrdinalIgnoreCase) && (Directory.Exists(to) || File.Exists(to))) throw new IOException($"La categoria «{clean}» esiste già.");
        if (projects.FirstOrDefault(p => p.IsMetadataUnreadable) is { } locked) throw new IOException($"La scheda di «{locked.Name}» non si può leggere: è aperta in un altro programma o non è accessibile.");
        if (Directory.Exists(from)) journal.MoveDirectory(from, to);
        foreach (var project in projects.Where(p => p.Metadata.Category is { } c && IsIn(c, category)))
        {
            // La cartella del progetto si è spostata insieme alla categoria, a meno che stesse altrove.
            var relative = IsIn(project.RelativePath, category) ? clean + project.RelativePath[category.Length..] : project.RelativePath;
            var file = MetadataStore.PathFor(Path.Combine(root, relative));
            try { journal.Write(file, MetadataStore.Serialize(project.Metadata with { Category = clean + project.Metadata.Category![category.Length..] }), file); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new IOException($"La scheda di «{project.Name}» non si può scrivere. {Problems.Describe(e)}", e); }
        }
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
