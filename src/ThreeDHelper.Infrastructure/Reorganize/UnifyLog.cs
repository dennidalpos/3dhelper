using System.Text.Json;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;

namespace ThreeDHelper.Infrastructure.Reorganize;

/// <summary>File aggiunto alla copia tenuta; dimensione e data dicono se è ancora quello.</summary>
public sealed record AddedFile(string Path, long Size, DateTime ModifiedUtc);

/// <summary>Un'unificazione o un'importazione registrata prima di togliere le altre copie, così si può annullare.</summary>
public sealed record Unification
{
    public required string Root { get; init; }
    public required string RelativePath { get; init; }
    public DateTime When { get; init; } = DateTime.UtcNow;
    /// <summary>Scheda della copia tenuta prima e dopo; nulla se non era mai stata salvata.</summary>
    public string? MetadataBefore { get; init; }
    public string? MetadataAfter { get; init; }
    public IReadOnlyList<AddedFile> Added { get; init; } = [];
    /// <summary>Cartelle originali delle copie spostate nel Cestino.</summary>
    public IReadOnlyList<string> Recycled { get; init; } = [];
    /// <summary>Vero se è un'importazione: <see cref="Recycled"/> contiene l'originale, se è andato nel Cestino.</summary>
    public bool IsImport { get; init; }
    /// <summary>Vero se l'importazione ha creato il progetto: annullandola si toglie tutta la cartella.</summary>
    public bool Created { get; init; }
}

/// <summary>Registro di unificazioni e importazioni, accanto a quello dei riordini.</summary>
public sealed class UnifyLog(AppPaths paths)
{
    private const string Extension = ".unify.json";

    public string NewFile()
    {
        Directory.CreateDirectory(paths.Journal);
        return Path.Combine(paths.Journal, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}{Extension}");
    }

    public static void Save(string file, Unification item) => AtomicFile.WriteAllText(file, JsonSerializer.Serialize(item, AtomicFile.Json));

    /// <summary>Le unificazioni recenti ancora annullabili, dalla più nuova. Il Cestino di solito non conserva oltre.</summary>
    public IReadOnlyList<(string File, Unification Item)> Load(int days = 30)
    {
        var result = new List<(string, Unification)>();
        if (!Directory.Exists(paths.Journal)) return result;
        foreach (var file in Directory.EnumerateFiles(paths.Journal, "*" + Extension).OrderDescending(StringComparer.Ordinal))
            try
            {
                if (JsonSerializer.Deserialize<Unification>(File.ReadAllText(file), AtomicFile.Json) is { } item && item.When > DateTime.UtcNow.AddDays(-days)) result.Add((file, item));
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { /* registro illeggibile: non si può annullare */ }
        return result;
    }

    /// <summary>Riporta le copie dal Cestino e toglie alla copia tenuta i file aggiunti, sempre passando dal Cestino. Se una copia non si trova, non cambia nulla.</summary>
    /// <returns>Gli elementi lasciati com'erano perché modificati dopo l'unificazione.</returns>
    public static IReadOnlyList<string> Undo(string file, Unification item, Func<string, string?> find, Action<string, string> restore, Action<string> remove)
    {
        var folder = Path.Combine(item.Root, item.RelativePath);
        if (!Directory.Exists(folder)) throw new IOException($"Il progetto non è più in {folder}.");
        if (item.Recycled.FirstOrDefault(p => Path.Exists(p) && find(p) is not null) is { } taken) throw new IOException($"Al posto {(item.IsImport ? "dell'originale c'è già un altro elemento" : "della copia c'è già un'altra cartella")}: {taken}. Non è stato cambiato nulla.");
        // Una copia già al suo posto viene da un'unificazione interrotta o da un annullamento riprovato.
        var missing = item.Recycled.Where(p => !Path.Exists(p)).Select(p => (Original: p, Found: find(p))).ToList();
        if (missing.FirstOrDefault(m => m.Found is null) is { Original: { } lost }) throw new IOException($"{(item.IsImport ? "L'originale" : "La copia")} non è più nel Cestino: {lost}. Non è stato cambiato nulla.");
        foreach (var (original, found) in missing) restore(found!, original);

        var after = item.IsImport ? "l'importazione" : "l'unificazione";
        var kept = new List<string>();
        if (item.Created)
        {
            var known = item.Added.Select(a => a.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            kept.AddRange(Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(f => !IsMetadata(folder, f) && !known.Contains(Path.GetRelativePath(folder, f)))
                .Select(f => $"{f}: aggiunto dopo l'importazione, resta dov'è"));
            if (kept.Count == 0 && !item.Added.Any(a => IsChanged(new FileInfo(Path.Combine(folder, a.Path)), a)))
            {
                remove(folder);
                File.Move(file, Path.ChangeExtension(file, ".undone"), overwrite: true);
                return kept;
            }
        }
        foreach (var added in item.Added)
        {
            var path = Path.Combine(folder, added.Path);
            var info = new FileInfo(path);
            if (!info.Exists) continue;
            if (IsChanged(info, added))
            {
                kept.Add($"{path}: modificato dopo {after}, resta dov'è");
                continue;
            }
            remove(path);
            for (var d = Path.GetDirectoryName(path)!; d.Length > folder.Length && !Directory.EnumerateFileSystemEntries(d).Any(); d = Path.GetDirectoryName(d)!) Directory.Delete(d);
        }
        var metadata = MetadataStore.PathFor(folder);
        if (File.Exists(metadata) && item.MetadataAfter is { } written && File.ReadAllText(metadata) is var current && current != item.MetadataBefore)
        {
            if (current != written) kept.Add($"{metadata}: scheda modificata dopo l'unificazione, resta com'è");
            else if (item.MetadataBefore is { } before) AtomicFile.WriteAllText(metadata, before);
            else File.Delete(metadata);
        }
        File.Move(file, Path.ChangeExtension(file, ".undone"), overwrite: true);
        return kept;

        static bool IsChanged(FileInfo info, AddedFile added) => info.Exists && (info.Length != added.Size || info.LastWriteTimeUtc != added.ModifiedUtc);
    }

    /// <summary>I file di un progetto appena importato, senza la sua scheda.</summary>
    public static IReadOnlyList<AddedFile> FilesIn(string folder) =>
        [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(f => !IsMetadata(folder, f)).Select(f => Describe(folder, f))];

    public static AddedFile Describe(string folder, string file) => new(Path.GetRelativePath(folder, file), new FileInfo(file).Length, File.GetLastWriteTimeUtc(file));

    private static bool IsMetadata(string folder, string file) => Path.GetRelativePath(folder, file).StartsWith(FileKinds.MetadataFolder + "\\", StringComparison.OrdinalIgnoreCase);
}
