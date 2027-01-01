using System.IO.Compression;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Reorganize;

namespace ThreeDHelper.Infrastructure.Import;

public sealed record ImportLimits(long MaxBytes = 8L << 30, int MaxFiles = 20_000);

public sealed record ImportResult(string RelativePath, string Name, string Category);

/// <summary>Importa ZIP e cartelle passando da un'area temporanea: nella libreria arrivano solo progetti completi.</summary>
public sealed class ProjectImporter(ImportLimits? limits = null)
{
    private readonly ImportLimits _limits = limits ?? new();

    /// <param name="source">File ZIP, file di modello singolo o cartella. L'originale non viene modificato.</param>
    /// <param name="category">Categoria scelta; se manca viene suggerita.</param>
    /// <param name="extra">Dati noti, per esempio dal sito di origine.</param>
    public ImportResult Import(string root, string source, string? category, IReadOnlyCollection<string> existingCategories, ProjectMetadata? extra = null, CancellationToken ct = default)
    {
        var stagingRoot = Path.Combine(root, LibraryScanner.StagingFolder);
        var staging = Path.Combine(stagingRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            File.SetAttributes(stagingRoot, File.GetAttributes(stagingRoot) | FileAttributes.Hidden);
            string rawName;
            if (Directory.Exists(source))
            {
                if (IsInside(root, source)) throw new InvalidDataException("La cartella contiene la libreria e non può essere importata.");
                rawName = new DirectoryInfo(source).Name;
                CopyFolder(source, staging, ct);
            }
            else if (FileKinds.Of(source) == FileKind.Archive)
            {
                if (!Path.GetExtension(source).Equals(".zip", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Sono supportati solo gli archivi ZIP.");
                rawName = Path.GetFileNameWithoutExtension(source);
                Extract(source, staging, ct);
            }
            else if (FileKinds.Of(source) is FileKind.Model or FileKind.Source)
            {
                rawName = Path.GetFileNameWithoutExtension(source);
                File.Copy(source, Path.Combine(staging, Path.GetFileName(source)));
            }
            else throw new InvalidDataException("Tipo di file non supportato.");

            return Commit(root, Unwrap(staging), rawName, category, existingCategories, extra);
        }
        finally
        {
            TryDelete(staging);
            try { if (!Directory.EnumerateFileSystemEntries(stagingRoot).Any()) Directory.Delete(stagingRoot); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private void Extract(string archive, string staging, CancellationToken ct)
    {
        using var zip = ZipFile.OpenRead(archive);
        if (zip.Entries.Count > _limits.MaxFiles) throw new InvalidDataException("L'archivio contiene troppi file.");
        long total = 0;
        var buffer = new byte[1 << 17];
        foreach (var entry in zip.Entries)
        {
            ct.ThrowIfCancellationRequested();
            var name = entry.FullName.Replace('/', '\\');
            if (name.EndsWith('\\') || name.StartsWith("__MACOSX\\", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".DS_Store", StringComparison.Ordinal)) continue;
            var target = SafePath(staging, name);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target)) throw new InvalidDataException($"L'archivio contiene due volte lo stesso file: {entry.FullName}");
            using (var input = entry.Open())
            using (var output = new FileStream(target, FileMode.CreateNew))
                // Si contano i byte reali: la dimensione dichiarata nell'archivio può essere falsa.
                for (int n; (n = input.Read(buffer)) > 0;)
                {
                    ct.ThrowIfCancellationRequested();
                    if ((total += n) > _limits.MaxBytes) throw new InvalidDataException("Il contenuto dell'archivio supera la dimensione massima.");
                    output.Write(buffer, 0, n);
                }
            try { File.SetLastWriteTime(target, entry.LastWriteTime.LocalDateTime); }
            catch (ArgumentOutOfRangeException) { }
        }
    }

    internal static string SafePath(string root, string relative)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var parts = relative.Split('\\');
        if (Path.IsPathRooted(relative) || parts.Any(p => p is ".." || p.Contains(':')))
            throw new InvalidDataException($"Percorso non consentito nell'archivio: {relative}");
        var clean = parts.Where(p => p is not ("" or ".")).Select(p =>
        {
            var s = string.Concat(p.Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c)).TrimEnd(' ', '.');
            if (s.Length == 0) return "_";
            // I nomi riservati di Windows (CON, NUL...) non si possono creare.
            return NameNormalizer.Clean(Path.GetFileNameWithoutExtension(s)).StartsWith('_') ? "_" + s : s;
        });
        var full = Path.GetFullPath(Path.Combine([root, .. clean]));
        if (!full.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"Percorso non consentito nell'archivio: {relative}");
        return full;
    }

    private void CopyFolder(string source, string staging, CancellationToken ct)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };
        var count = 0;
        foreach (var file in Directory.EnumerateFiles(source, "*", options))
        {
            ct.ThrowIfCancellationRequested();
            if (++count > _limits.MaxFiles) throw new InvalidDataException("La cartella contiene troppi file.");
            var target = Path.Combine(staging, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    /// <summary>Salta le cartelle contenitore che racchiudono tutto l'archivio.</summary>
    private static string Unwrap(string directory)
    {
        while (!Directory.EnumerateFiles(directory).Any() && Directory.GetDirectories(directory) is [var only] && !FileKinds.IsStandardFolder(Path.GetFileName(only)))
            directory = only;
        return directory;
    }

    private static ImportResult Commit(string root, string content, string rawName, string? category, IReadOnlyCollection<string> existing, ProjectMetadata? extra)
    {
        var files = new DirectoryInfo(content).EnumerateFiles("*", SearchOption.AllDirectories)
            .Select(f => new ProjectFile(Path.GetRelativePath(content, f.FullName), FileKinds.Of(f.Name), f.Length, f.LastWriteTimeUtc))
            .Where(f => !f.RelativePath.StartsWith(FileKinds.MetadataFolder + "\\", StringComparison.OrdinalIgnoreCase)).ToList();
        if (!files.Any(f => f.Kind is FileKind.Model or FileKind.Source)) throw new InvalidDataException("Nessun modello 3D trovato.");

        var parsed = NameNormalizer.ParseFolder(rawName);
        var metadata = extra ?? MetadataStore.TryRead(content) ?? new ProjectMetadata();
        foreach (var file in files.Where(f => Path.GetFileName(f.RelativePath).ToUpperInvariant() is "README.TXT" or "LICENSE.TXT" && f.Size < 1 << 20))
            metadata = ReadmeParser.Apply(metadata, File.ReadAllText(Path.Combine(content, file.RelativePath)));
        if (metadata.SourceUrl is null && parsed.ThingId is { } id) metadata = metadata with { SourceUrl = $"https://www.thingiverse.com/thing:{id}" };

        var name = NameNormalizer.Clean(metadata.Name ?? parsed.Name);
        var folder = NameNormalizer.CleanCategory(category ?? "");
        if (folder.Length == 0) folder = CategorySuggester.Suggest(name, metadata.Tags, existing);
        var wanted = Path.Combine(folder, name);
        var target = wanted;
        for (var n = 2; Directory.Exists(Path.Combine(root, target)) || File.Exists(Path.Combine(root, target)); n++) target = $"{wanted} ({n})";

        // Il progetto si compone nell'area temporanea e poi si sposta con una sola operazione.
        var assembled = Path.Combine(root, LibraryScanner.StagingFolder, Guid.NewGuid().ToString("N"));
        try
        {
            var project = new Project { RelativePath = "", Name = name, Category = folder, Metadata = metadata, Files = files };
            foreach (var move in ReorganizePlanner.MapFiles(project, "new"))
            {
                var to = Path.Combine(assembled, Path.GetRelativePath("new", move.To));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Move(Path.Combine(content, move.From), to);
            }
            metadata = metadata with { Name = Path.GetFileName(target), Category = folder };
            MetadataStore.Write(assembled, metadata);
            Directory.CreateDirectory(Path.Combine(root, folder));
            Directory.Move(assembled, Path.Combine(root, target));
        }
        finally
        {
            TryDelete(assembled);
        }
        return new ImportResult(target, metadata.Name!, folder);
    }

    private static bool IsInside(string path, string parent) =>
        (Path.GetFullPath(path).TrimEnd('\\') + "\\").StartsWith(Path.GetFullPath(parent).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    private static void TryDelete(string directory)
    {
        try { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* area temporanea: si riprova al prossimo import */ }
    }
}
