using System.Text.Json;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;

namespace ThreeDHelper.Infrastructure.Import;

/// <summary>Trova ZIP, modelli e cartelle di progetto nuovi nelle cartelle analizzate. Ricorda quelli già visti e non tocca nessun file.</summary>
public sealed class Inbox(AppPaths paths)
{
    private readonly string _file = Path.Combine(paths.Root, "inbox.json");
    private readonly Lock _gate = new();
    private HashSet<string>? _seen;
    private static readonly EnumerationOptions Top = new() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
    private static readonly EnumerationOptions Deep = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System | FileAttributes.ReparsePoint };
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(2);

    public static string Downloads => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    private HashSet<string> Seen
    {
        get
        {
            if (_seen is not null) return _seen;
            try
            {
                _seen = File.Exists(_file) ? JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllText(_file)) ?? [] : [];
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
            {
                _seen = [];
            }
            // Un elemento spostato o eliminato non va ricordato per sempre.
            _seen.RemoveWhere(k => k.Split('|')[0] is var path && !File.Exists(path) && !Directory.Exists(path));
            return _seen;
        }
    }

    // Un file sostituito con un altro contenuto è di nuovo una novità.
    private static string Key(string path)
    {
        var file = new FileInfo(path);
        return file.Exists ? $"{file.FullName.ToUpperInvariant()}|{file.Length}|{file.LastWriteTimeUtc.Ticks}"
            : $"{Path.GetFullPath(path).ToUpperInvariant()}|{Directory.GetCreationTimeUtc(path).Ticks}";
    }

    public bool IsSeen(string path)
    {
        lock (_gate) return Seen.Contains(Key(path));
    }

    /// <summary>Non propone più questi elementi.</summary>
    public void MarkSeen(IEnumerable<string> items)
    {
        lock (_gate)
        {
            foreach (var item in items) Seen.Add(Key(item));
            AtomicFile.WriteAllText(_file, JsonSerializer.Serialize(Seen));
        }
    }

    /// <summary>Inizia ad analizzare una cartella: quello che contiene già non è una novità.</summary>
    /// <param name="since">Se indicato, sono novità anche gli elementi creati dopo questo momento.</param>
    public void Begin(string folder, DateTime? since = null) => MarkSeen(Entries(folder).Where(e => since is null || e.CreationTimeUtc < since).Select(e => e.FullName));

    /// <param name="Waiting">Vero se qualcosa è ancora in scrittura: conviene riprovare tra poco.</param>
    public sealed record Result(IReadOnlyList<string> Items, bool Waiting);

    public Result Find(string folder)
    {
        var items = new List<string>();
        var waiting = false;
        foreach (var entry in Entries(folder))
        {
            try
            {
                if (IsSeen(entry.FullName)) continue;
                if (entry is DirectoryInfo directory)
                {
                    var files = directory.EnumerateFiles("*", Deep).ToList();
                    if (!files.Any(f => FileKinds.Of(f.Name) == FileKind.Model)) continue;
                    if (files.Any(f => IsRecent(f) || !IsReady(f.FullName))) waiting = true;
                    else items.Add(directory.FullName);
                }
                else if (!IsReady(entry.FullName)) waiting = true;
                else if (FileKinds.Of(entry.Name) == FileKind.Model || ProjectImporter.HasModels(entry.FullName)) items.Add(entry.FullName);
            }
            catch (InvalidDataException) { /* ZIP danneggiato: si guarda di nuovo solo se cambia qualcosa */ }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { waiting = true; }
        }
        return new Result(items, waiting);

        // Durante la copia di una cartella i file compaiono uno alla volta.
        static bool IsRecent(FileInfo file) => DateTime.UtcNow - file.CreationTimeUtc is var age && age >= TimeSpan.Zero && age < Quiet;
    }

    private static IEnumerable<FileSystemInfo> Entries(string folder) => !Directory.Exists(folder) ? [] :
        new DirectoryInfo(folder).EnumerateFileSystemInfos("*", Top).Where(e => e is DirectoryInfo
            ? e.Name is not (FileKinds.MetadataFolder or LibraryScanner.StagingFolder)
            : FileKinds.Of(e.Name) == FileKind.Model || e.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase));

    /// <summary>Falso se un altro programma sta ancora scrivendo il file.</summary>
    public static bool IsReady(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return stream.Length > 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
