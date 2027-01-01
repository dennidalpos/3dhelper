using ThreeDHelper.Core.Library;

namespace ThreeDHelper.Infrastructure.Library;

/// <summary>Riconosce lo stesso progetto presente in cartelle diverse della libreria. Segnala soltanto.</summary>
public static class DuplicateFinder
{
    /// <summary>Identità di un progetto: cartella della libreria e percorso relativo.</summary>
    public static string Key(Project project) => project.Root + "\0" + project.RelativePath;

    /// <param name="hashOf">Hash già noto di un modello, nullo se non è ancora stato calcolato.</param>
    /// <returns>Per ogni progetto doppio, le sue copie nelle altre cartelle.</returns>
    public static Dictionary<string, IReadOnlyList<Project>> Find(IReadOnlyList<Project> projects, Func<Project, ProjectFile, string?> hashOf)
    {
        var items = projects.Where(p => !p.IsLoose && p.Files.Any(f => f.Kind is FileKind.Model or FileKind.Source))
            .Select(p => (Project: p, Source: SourceOf(p), Print: Fingerprint(p, hashOf))).ToList();
        var found = new Dictionary<string, List<Project>>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in items.Where(i => i.Source is not null).GroupBy(i => i.Source)) Link([.. group], (_, _) => true);
        // L'hash decide solo quando manca l'origine: due origini diverse restano due progetti.
        foreach (var group in items.Where(i => i.Print is not null).GroupBy(i => i.Print)) Link([.. group], (a, b) => a is null || b is null);
        return found.ToDictionary(f => f.Key, f => (IReadOnlyList<Project>)f.Value, StringComparer.OrdinalIgnoreCase);

        void Link(List<(Project Project, string? Source, string? Print)> group, Func<string?, string?, bool> match)
        {
            foreach (var a in group)
                foreach (var b in group)
                {
                    if (a.Project.Root.Equals(b.Project.Root, StringComparison.OrdinalIgnoreCase) || !match(a.Source, b.Source)) continue;
                    if (!found.TryGetValue(Key(a.Project), out var list)) found.Add(Key(a.Project), list = []);
                    list.Add(b.Project);
                }
        }
    }

    private static string? SourceOf(Project project) =>
        project.Metadata.ThingCode ?? (project.Metadata.SourceUrl?.Trim().TrimEnd('/').ToLowerInvariant() is { Length: > 0 } url ? url : null);

    /// <summary>I modelli del progetto, in qualsiasi ordine e con qualsiasi nome. Nullo se un hash manca.</summary>
    private static string? Fingerprint(Project project, Func<Project, ProjectFile, string?> hashOf)
    {
        var hashes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var model in project.Models)
        {
            if (hashOf(project, model) is not { } hash) return null;
            hashes.Add(hash);
        }
        return hashes.Count == 0 ? null : string.Join('|', hashes);
    }
}
