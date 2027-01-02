using ThreeDHelper.Core.Library;

namespace ThreeDHelper.Infrastructure.Library;

/// <param name="SharedModels">Quanti modelli hanno in comune, se una copia ne contiene solo una parte e manca un'origine che la confermi. Zero se è lo stesso progetto.</param>
public sealed record ProjectCopy(Project Project, int SharedModels = 0)
{
    /// <summary>Stessa origine, oppure esattamente gli stessi modelli.</summary>
    public bool IsCertain => SharedModels == 0;
}

/// <summary>Riconosce lo stesso progetto presente in cartelle diverse della libreria. Segnala soltanto.</summary>
public static class DuplicateFinder
{
    /// <summary>Un solo modello in comune può essere un pezzo generico: non basta per una copia incompleta.</summary>
    private const int MinShared = 2;

    /// <summary>Identità di un progetto: cartella della libreria e percorso relativo.</summary>
    public static string Key(Project project) => project.Root + "\0" + project.RelativePath;

    /// <param name="hashOf">Hash già noto di un modello, nullo se non è ancora stato calcolato.</param>
    /// <returns>Per ogni progetto doppio, le sue copie nelle altre cartelle: prima quelle certe.</returns>
    public static Dictionary<string, IReadOnlyList<ProjectCopy>> Find(IReadOnlyList<Project> projects, Func<Project, ProjectFile, string?> hashOf)
    {
        var items = projects.Where(p => !p.IsLoose && p.Files.Any(f => f.Kind is FileKind.Model or FileKind.Source))
            .Select(p => new Item(p, SourceOf(p), HashesOf(p, hashOf))).ToList();
        var found = new Dictionary<string, List<ProjectCopy>>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in items.Where(i => i.Source is not null).GroupBy(i => i.Source))
            foreach (var a in group)
                foreach (var b in group) Link(a, b);
        // I modelli decidono solo quando manca l'origine: due origini diverse restano due progetti.
        var byHash = items.Where(i => i.Hashes is not null).SelectMany(i => i.Hashes!.Select(h => (Hash: h, Item: i))).ToLookup(x => x.Hash, x => x.Item);
        foreach (var a in items.Where(i => i.Hashes is not null))
            foreach (var b in byHash[a.Hashes!.First()].Where(b => (a.Source is null || b.Source is null) && a.Hashes!.IsSubsetOf(b.Hashes!)))
                if (a.Hashes!.Count == b.Hashes!.Count) Link(a, b);
                else if (a.Hashes.Count >= MinShared)
                {
                    Link(a, b, a.Hashes.Count);
                    Link(b, a, a.Hashes.Count);
                }
        return found.ToDictionary(f => f.Key, f => (IReadOnlyList<ProjectCopy>)[.. f.Value.OrderByDescending(c => c.IsCertain)], StringComparer.OrdinalIgnoreCase);

        void Link(Item a, Item b, int shared = 0)
        {
            if (a.Project.Root.Equals(b.Project.Root, StringComparison.OrdinalIgnoreCase)) return;
            if (!found.TryGetValue(Key(a.Project), out var list)) found.Add(Key(a.Project), list = []);
            list.Add(new ProjectCopy(b.Project, shared));
        }
    }

    private sealed record Item(Project Project, string? Source, SortedSet<string>? Hashes);

    private static string? SourceOf(Project project) =>
        project.Metadata.ThingCode ?? (project.Metadata.SourceUrl?.Trim().TrimEnd('/').ToLowerInvariant() is { Length: > 0 } url ? url : null);

    /// <summary>I modelli del progetto, in qualsiasi ordine e con qualsiasi nome. Nullo se un hash manca.</summary>
    private static SortedSet<string>? HashesOf(Project project, Func<Project, ProjectFile, string?> hashOf)
    {
        var hashes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var model in project.Models)
        {
            if (hashOf(project, model) is not { } hash) return null;
            hashes.Add(hash);
        }
        return hashes.Count == 0 ? null : hashes;
    }
}
