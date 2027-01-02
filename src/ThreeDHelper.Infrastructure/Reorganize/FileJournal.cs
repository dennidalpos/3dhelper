using System.Text.Json;

namespace ThreeDHelper.Infrastructure.Reorganize;

/// <summary>Esegue operazioni su file registrandole prima, così si possono annullare anche dopo un'interruzione.</summary>
public sealed class FileJournal : IDisposable
{
    private sealed record Entry(string Op, string Path, string? Other = null, string? Before = null, string? After = null);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly StreamWriter _writer;
    private readonly string _root;
    private readonly List<Entry> _entries = [];

    private FileJournal(string path, string root)
    {
        FilePath = path;
        _root = root;
        _writer = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
        _writer.WriteLine(JsonSerializer.Serialize(new Entry("root", root), Json));
    }

    public string FilePath { get; }
    public int Mark => _entries.Count;

    public static FileJournal Create(AppPaths paths, string root)
    {
        Directory.CreateDirectory(paths.Journal);
        return new FileJournal(Path.Combine(paths.Journal, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}.jsonl"), root);
    }

    public void CreateDirectory(string directory)
    {
        if (Directory.Exists(directory)) return;
        if (Path.GetDirectoryName(directory) is { } parent) CreateDirectory(parent);
        Log(new Entry("mkdir", directory));
        Directory.CreateDirectory(directory);
    }

    public void Move(string from, string to)
    {
        CreateDirectory(Path.GetDirectoryName(to)!);
        Log(new Entry("move", from, to));
        File.Move(from, to);
    }

    /// <summary>Sposta una cartella intera.</summary>
    public void MoveDirectory(string from, string to)
    {
        CreateDirectory(Path.GetDirectoryName(to)!);
        Log(new Entry("movedir", from, to));
        Directory.Move(from, to);
    }

    /// <summary>Corregge maiuscole e minuscole delle cartelle fino alla radice: per Windows "Vasi" e "vasi" sono la stessa, quindi spostare i file non basta.</summary>
    public void MatchCase(string directory)
    {
        if (directory.Length <= _root.Length || Path.GetDirectoryName(directory) is not { } parent) return;
        MatchCase(parent);
        var name = Path.GetFileName(directory);
        if (Directory.EnumerateDirectories(parent, name).Select(Path.GetFileName).FirstOrDefault(n => name.Equals(n, StringComparison.OrdinalIgnoreCase)) is not { } actual || actual == name) return;
        Log(new Entry("recase", Path.Combine(parent, actual), directory));
        Directory.Move(Path.Combine(parent, actual), directory);
    }

    /// <param name="original">Dove riportare il file se l'utente lo modifica prima dell'annullamento.</param>
    public void Write(string path, string text, string original)
    {
        CreateDirectory(Path.GetDirectoryName(path)!);
        var before = File.Exists(path) ? File.ReadAllText(path) : null;
        Log(new Entry("write", path, original, before, text));
        AtomicFile.WriteAllText(path, text);
    }

    /// <summary>Rimuove la cartella se è vuota, poi le superiori vuote, senza mai toccare la radice.</summary>
    public void RemoveEmptyUpwards(string directory)
    {
        for (var d = directory; d.Length > _root.Length && d.StartsWith(_root, StringComparison.OrdinalIgnoreCase); d = Path.GetDirectoryName(d)!)
        {
            if (!Directory.Exists(d)) continue;
            if (Directory.EnumerateFileSystemEntries(d).Any()) return;
            Log(new Entry("rmdir", d));
            Directory.Delete(d);
        }
    }

    /// <summary>Annulla le operazioni registrate dopo <paramref name="mark"/>.</summary>
    public IReadOnlyList<string> RollbackTo(int mark)
    {
        var problems = Revert(_entries.Skip(mark));
        // Se resta un problema le voci servono ancora: l'annullamento completo ci riproverà.
        if (problems.Count == 0) _entries.RemoveRange(mark, _entries.Count - mark);
        return problems;
    }

    private void Log(Entry entry)
    {
        _writer.WriteLine(JsonSerializer.Serialize(entry, Json));
        _entries.Add(entry);
    }

    /// <summary>Chiude ed elimina il registro, quando non contiene operazioni da annullare.</summary>
    public void Discard()
    {
        _writer.Dispose();
        File.Delete(FilePath);
    }

    public void Dispose() => _writer.Dispose();

    /// <summary>Ultimo registro annullabile per questa cartella di lavoro, o null.</summary>
    public static string? FindLast(AppPaths paths, string root)
    {
        if (!Directory.Exists(paths.Journal)) return null;
        return Directory.EnumerateFiles(paths.Journal, "*.jsonl").OrderDescending(StringComparer.Ordinal).FirstOrDefault(f =>
        {
            var entries = Read(f);
            return entries.Count > 1 && entries[0].Op == "root" && entries[0].Path.Equals(root, StringComparison.OrdinalIgnoreCase);
        });
    }

    /// <summary>Annulla un intero registro. Restituisce gli elementi che non è stato possibile ripristinare.</summary>
    public static IReadOnlyList<string> Undo(string journal)
    {
        var problems = Revert(Read(journal).Skip(1));
        // Con problemi il registro resta disponibile: un nuovo tentativo salta ciò che è già ripristinato.
        if (problems.Count == 0) File.Move(journal, Path.ChangeExtension(journal, ".undone"), overwrite: true);
        return problems;
    }

    private static List<Entry> Read(string journal)
    {
        var entries = new List<Entry>();
        foreach (var line in File.ReadLines(journal))
            try
            {
                if (JsonSerializer.Deserialize<Entry>(line, Json) is { } entry) entries.Add(entry);
            }
            catch (JsonException)
            {
                break; // riga finale incompleta dopo un'interruzione: l'operazione non era ancora iniziata
            }
        return entries;
    }

    private static List<string> Revert(IEnumerable<Entry> entries)
    {
        var problems = new List<string>();
        foreach (var entry in entries.Reverse())
            try
            {
                switch (entry.Op)
                {
                    case "mkdir":
                        if (Directory.Exists(entry.Path) && !Directory.EnumerateFileSystemEntries(entry.Path).Any()) Directory.Delete(entry.Path);
                        break;
                    case "rmdir":
                        Directory.CreateDirectory(entry.Path);
                        break;
                    case "recase":
                        if (Directory.Exists(entry.Other)) Directory.Move(entry.Other, entry.Path);
                        break;
                    case "movedir":
                        if (!Directory.Exists(entry.Other))
                        {
                            if (!Directory.Exists(entry.Path)) problems.Add($"{entry.Other}: cartella non trovata");
                        }
                        else if (Directory.Exists(entry.Path) && !entry.Path.Equals(entry.Other, StringComparison.OrdinalIgnoreCase)) problems.Add($"{entry.Path}: esiste già un'altra cartella");
                        else Directory.Move(entry.Other, entry.Path);
                        break;
                    case "move":
                        var renamedCase = entry.Path.Equals(entry.Other, StringComparison.OrdinalIgnoreCase);
                        if (!File.Exists(entry.Other))
                        {
                            if (!File.Exists(entry.Path)) problems.Add($"{entry.Other}: file non trovato");
                        }
                        else if (File.Exists(entry.Path) && !renamedCase)
                        {
                            problems.Add($"{entry.Path}: esiste già un altro file");
                        }
                        else
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(entry.Path)!);
                            File.Move(entry.Other!, entry.Path);
                        }
                        break;
                    case "write":
                        if (!File.Exists(entry.Path)) break;
                        var current = File.ReadAllText(entry.Path);
                        if (current == entry.Before) break;
                        if (current != entry.After)
                        {
                            // Modificato dall'utente dopo il riordino: i suoi dati seguono il progetto.
                            if (!entry.Path.Equals(entry.Other, StringComparison.OrdinalIgnoreCase))
                            {
                                AtomicFile.WriteAllText(entry.Other!, current);
                                File.Delete(entry.Path);
                            }
                        }
                        else if (entry.Before is null) File.Delete(entry.Path);
                        else AtomicFile.WriteAllText(entry.Path, entry.Before);
                        break;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                problems.Add($"{entry.Path}: {Problems.Describe(e)}");
            }
        return problems;
    }
}
