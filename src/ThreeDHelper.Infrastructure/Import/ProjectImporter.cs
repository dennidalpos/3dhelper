using System.IO.Compression;
using System.Security.Cryptography;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Reorganize;

namespace ThreeDHelper.Infrastructure.Import;

/// <summary>Quello che si sa di un elemento prima di importarlo.</summary>
/// <param name="Existing">Progetto della libreria con la stessa origine, a cui verrebbero aggiunti i file mancanti.</param>
public sealed record SourceInfo(string Name, string? Author, string? SourceUrl, string Category, int Models, Project? Existing);

public sealed record ImportLimits(long MaxBytes = 8L << 30, int MaxFiles = 20_000);

/// <param name="Merged">Vero se i file sono stati aggiunti a un progetto già presente.</param>
/// <param name="Added">File copiati; zero se erano già tutti presenti.</param>
public sealed record ImportResult(string RelativePath, string Name, string Category, bool Merged = false, int Added = 0)
{
    /// <summary>In un'aggiunta a un progetto esistente, i file copiati con percorso relativo al progetto.</summary>
    public IReadOnlyList<string> AddedFiles { get; init; } = [];
}

/// <summary>Importa ZIP e cartelle passando da un'area temporanea: nella libreria arrivano solo progetti completi.</summary>
public sealed class ProjectImporter(ImportLimits? limits = null)
{
    private readonly ImportLimits _limits = limits ?? new();

    /// <param name="source">File ZIP, file di modello singolo o cartella. L'originale non viene modificato.</param>
    /// <param name="category">Categoria scelta; se manca viene suggerita.</param>
    /// <param name="extra">Dati noti, per esempio dal sito di origine.</param>
    public ImportResult Import(string root, string source, string? category, IReadOnlyCollection<string> existingCategories, ProjectMetadata? extra = null, CancellationToken ct = default) =>
        Import(root, source, category, existingCategories, extra, [], ct);

    /// <summary>Aggiunge a <paramref name="owner"/> i file che gli mancano, presi da una cartella con lo stesso progetto. La cartella di partenza non cambia.</summary>
    public ImportResult MergeInto(Project owner, string source, CancellationToken ct = default) => Import(owner.Root, source, null, [], null, [owner], ct, always: true);

    private const long MaxNestedPeek = 512L << 20;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, long, DateTime), IReadOnlyList<string>> Nested = new();

    private static bool IsZip(string name) => Path.GetExtension(name).Equals(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>Nomi dei file negli ZIP contenuti in un altro ZIP, a un solo livello. Il risultato si ricorda: la ricerca dei nuovi file si ripete spesso.</summary>
    private static IReadOnlyList<string> NestedNames(string archive, ZipArchive zip)
    {
        var inner = zip.Entries.Where(e => IsZip(e.Name) && !e.IsEncrypted && !e.FullName.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)).ToList();
        if (inner.Count == 0) return [];
        var info = new FileInfo(archive);
        return Nested.GetOrAdd((info.FullName, info.Length, info.LastWriteTimeUtc), _ =>
        {
            var names = new List<string>();
            var total = 0L;
            var buffer = new byte[1 << 17];
            foreach (var entry in inner)
                try
                {
                    using var copy = new FileStream(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.DeleteOnClose);
                    using (var input = entry.Open())
                        for (int n; (n = input.Read(buffer)) > 0;)
                        {
                            if ((total += n) > MaxNestedPeek) return names;
                            copy.Write(buffer, 0, n);
                        }
                    copy.Position = 0;
                    using var nested = new ZipArchive(copy, ZipArchiveMode.Read);
                    if (!nested.Entries.Any(e => e.IsEncrypted)) names.AddRange(nested.Entries.Where(e => !e.FullName.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)).Select(e => e.Name));
                }
                catch (InvalidDataException) { /* ZIP interno danneggiato: resta chiuso */ }
            return names;
        });
    }

    /// <summary>Vero se lo ZIP contiene almeno un STL, 3MF o OBJ, anche dentro uno ZIP interno. Non estrae nulla.</summary>
    public static bool HasModels(string archive)
    {
        try
        {
            using var zip = ZipFile.OpenRead(archive);
            return zip.Entries.Any(e => !e.FullName.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase) && FileKinds.Of(e.Name) == FileKind.Model)
                || NestedNames(archive, zip).Any(n => FileKinds.Of(n) == FileKind.Model);
        }
        catch (InvalidDataException e)
        {
            throw new InvalidDataException("ZIP danneggiato o incompleto.", e);
        }
    }

    /// <summary>Legge nome, autore e origine e propone la categoria, senza estrarre e senza modificare nulla.</summary>
    /// <param name="categories">Categorie già in uso.</param>
    /// <param name="extra">Dati già noti, per esempio dalla pagina da cui arriva il file.</param>
    public static SourceInfo Inspect(string root, string source, IReadOnlyList<Project> projects, IReadOnlyCollection<string> categories, ProjectMetadata? extra = null)
    {
        var metadata = extra ?? new ProjectMetadata();
        var names = new List<string>();
        string rawName;
        if (Directory.Exists(source))
        {
            rawName = new DirectoryInfo(source).Name;
            foreach (var file in new DirectoryInfo(source).EnumerateFiles("*", Recursive))
            {
                names.Add(file.Name);
                if (IsReadme(file.Name) && file.Length < 1 << 20) metadata = ReadmeParser.Apply(metadata, File.ReadAllText(file.FullName));
            }
        }
        else
        {
            rawName = Path.GetFileNameWithoutExtension(source);
            if (!Path.GetExtension(source).Equals(".zip", StringComparison.OrdinalIgnoreCase)) names.Add(Path.GetFileName(source));
            else
                try
                {
                    using var zip = ZipFile.OpenRead(source);
                    foreach (var entry in zip.Entries.Where(e => !e.FullName.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)))
                    {
                        names.Add(entry.Name);
                        if (!IsReadme(entry.Name)) continue;
                        using var reader = new StreamReader(entry.Open());
                        // Lettura limitata: la dimensione dichiarata nell'archivio può essere falsa.
                        var text = new char[1 << 16];
                        metadata = ReadmeParser.Apply(metadata, new string(text, 0, reader.ReadBlock(text)));
                    }
                    names.AddRange(NestedNames(source, zip));
                }
                catch (InvalidDataException e)
                {
                    throw new InvalidDataException("ZIP danneggiato o incompleto.", e);
                }
        }
        var parsed = NameNormalizer.ParseFolder(rawName);
        var url = metadata.SourceUrl ?? (parsed.ThingId is { } id ? ProjectMetadata.ThingAddress($"{id}") : null);
        var name = NameNormalizer.Clean(metadata.Name ?? parsed.Name);
        var models = names.Where(n => FileKinds.Of(n) == FileKind.Model).ToList();
        var existing = url is null ? null : projects.FirstOrDefault(p => !p.IsLoose && url.Equals(p.Metadata.SourceUrl, StringComparison.OrdinalIgnoreCase));
        // Un elemento già dentro una categoria della libreria ci resta.
        var folder = Path.GetRelativePath(root, Path.GetDirectoryName(Path.GetFullPath(source))!);
        var category = existing?.Category ?? categories.FirstOrDefault(c => c.Equals(folder, StringComparison.OrdinalIgnoreCase))
            ?? CategorySuggester.Suggest(name, metadata.Tags, categories, models.Select(m => Path.GetFileNameWithoutExtension(m)));
        return new SourceInfo(name, metadata.Author, url, category, models.Count, existing);
    }

    private static readonly EnumerationOptions Recursive = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };

    private static bool IsReadme(string name) => name.ToUpperInvariant() is "README.TXT" or "LICENSE.TXT";

    /// <summary>Aggiunge i file mancanti al progetto a cui appartengono, oppure ne crea uno nella categoria scelta o, se manca, in quella suggerita.</summary>
    public ImportResult Add(string root, string archive, IReadOnlyList<Project> projects, string? chosen = null, ProjectMetadata? extra = null, CancellationToken ct = default)
    {
        var categories = projects.Select(p => p.Category).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var folder = Path.GetRelativePath(root, Path.GetDirectoryName(Path.GetFullPath(archive))!);
        // Uno ZIP messo dentro un progetto ne fa parte; dentro una categoria ne eredita la categoria.
        var owner = projects.Where(p => !p.IsLoose && p.RelativePath.Equals(folder, StringComparison.OrdinalIgnoreCase)).ToList();
        var category = categories.FirstOrDefault(c => c.Equals(folder, StringComparison.OrdinalIgnoreCase));
        return Import(root, archive, string.IsNullOrWhiteSpace(chosen) ? category : chosen, categories, extra, owner.Count > 0 ? owner : projects, ct, always: owner.Count > 0);
    }

    private ImportResult Import(string root, string source, string? category, IReadOnlyCollection<string> existingCategories, ProjectMetadata? extra,
        IReadOnlyList<Project> mergeWith, CancellationToken ct, bool always = false)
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
                var used = new Usage();
                Extract(source, staging, used, ct);
                ExtractNested(staging, used, ct);
            }
            else if (FileKinds.Of(source) is FileKind.Model or FileKind.Source)
            {
                rawName = Path.GetFileNameWithoutExtension(source);
                File.Copy(source, Path.Combine(staging, Path.GetFileName(source)));
            }
            else throw new InvalidDataException("Tipo di file non supportato.");

            return Commit(root, Unwrap(staging), rawName, category, existingCategories, extra, mergeWith, always);
        }
        finally
        {
            TryDelete(staging);
            try { if (!Directory.EnumerateFileSystemEntries(stagingRoot).Any()) Directory.Delete(stagingRoot); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>File e byte estratti, contati insieme per l'archivio e per gli ZIP interni.</summary>
    private sealed class Usage
    {
        public int Files;
        public long Bytes;
    }

    /// <summary>Apre gli ZIP contenuti nell'archivio, un solo livello, ciascuno in una cartella col suo nome. Lo ZIP interno resta tra i sorgenti.</summary>
    private void ExtractNested(string staging, Usage used, CancellationToken ct)
    {
        var outer = new DirectoryInfo(staging).EnumerateFiles("*", SearchOption.AllDirectories).ToList();
        foreach (var inner in outer.Where(f => IsZip(f.Name)))
        {
            // Senza modelli, danneggiato o con password resta un file come gli altri.
            try
            {
                using var zip = ZipFile.OpenRead(inner.FullName);
                if (zip.Entries.Any(e => e.IsEncrypted) || !zip.Entries.Any(e => FileKinds.Of(e.Name) is FileKind.Model or FileKind.Source)) continue;
            }
            catch (InvalidDataException) { continue; }
            var wanted = SafePath(inner.DirectoryName!, Path.GetFileNameWithoutExtension(inner.Name));
            var target = wanted;
            for (var n = 2; Path.Exists(target); n++) target = $"{wanted}_{n}";
            Directory.CreateDirectory(target);
            Extract(inner.FullName, target, used, ct);
            // Spesso l'archivio ha gli stessi file sia sciolti sia nello ZIP interno: ne basta una copia.
            foreach (var file in new DirectoryInfo(target).EnumerateFiles("*", SearchOption.AllDirectories).ToList())
                if (outer.Where(o => o.Length == file.Length).Any(o => Hash(o.FullName).AsSpan().SequenceEqual(Hash(file.FullName)))) file.Delete();
        }
    }

    private static byte[] Hash(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return SHA256.HashData(stream);
    }

    private void Extract(string archive, string staging, Usage used, CancellationToken ct)
    {
        using var zip = ZipFile.OpenRead(archive);
        if ((used.Files += zip.Entries.Count) > _limits.MaxFiles) throw new InvalidDataException("L'archivio contiene troppi file.");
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
                    if ((used.Bytes += n) > _limits.MaxBytes) throw new InvalidDataException("Il contenuto dell'archivio supera la dimensione massima.");
                    output.Write(buffer, 0, n);
                }
            try { File.SetLastWriteTime(target, entry.LastWriteTime.LocalDateTime); }
            catch (ArgumentOutOfRangeException) { }
        }
    }

    public static string SafePath(string root, string relative)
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
        // Una parte illeggibile ferma la copia: l'originale può finire nel Cestino solo se è stato copiato tutto.
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };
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

    private static ImportResult Commit(string root, string content, string rawName, string? category, IReadOnlyCollection<string> existing, ProjectMetadata? extra,
        IReadOnlyList<Project> mergeWith, bool always)
    {
        var files = new DirectoryInfo(content).EnumerateFiles("*", SearchOption.AllDirectories)
            .Select(f => new ProjectFile(Path.GetRelativePath(content, f.FullName), FileKinds.Of(f.Name), f.Length, f.LastWriteTimeUtc))
            .Where(f => !f.RelativePath.StartsWith(FileKinds.MetadataFolder + "\\", StringComparison.OrdinalIgnoreCase)).ToList();
        if (!files.Any(f => f.Kind is FileKind.Model or FileKind.Source)) throw new InvalidDataException("Nessun modello 3D trovato.");

        var parsed = NameNormalizer.ParseFolder(rawName);
        var metadata = extra ?? MetadataStore.TryRead(content) ?? new ProjectMetadata();
        foreach (var file in files.Where(f => Path.GetFileName(f.RelativePath).ToUpperInvariant() is "README.TXT" or "LICENSE.TXT" && f.Size < 1 << 20))
            metadata = ReadmeParser.Apply(metadata, File.ReadAllText(Path.Combine(content, file.RelativePath)));
        if (metadata.SourceUrl is null && parsed.ThingId is { } id) metadata = metadata with { SourceUrl = ProjectMetadata.ThingAddress($"{id}") };

        var owner = mergeWith.FirstOrDefault(p => Directory.Exists(Path.Combine(root, p.RelativePath)) && !p.IsLoose
            && (always || (metadata.SourceUrl is { } url && url.Equals(p.Metadata.SourceUrl, StringComparison.OrdinalIgnoreCase))));
        if (owner is not null) return Merge(root, content, files, owner);

        var name = NameNormalizer.Clean(metadata.Name ?? parsed.Name);
        var folder = NameNormalizer.SnakePath(category ?? "");
        if (folder.Length == 0) folder = CategorySuggester.Suggest(name, metadata.Tags, existing,
            files.Where(f => f.Kind == FileKind.Model).Select(f => Path.GetFileNameWithoutExtension(f.RelativePath)));
        var wanted = Path.Combine(folder, NameNormalizer.Snake(name));
        var target = wanted;
        if (Taken(target) && NameNormalizer.WithAuthor(wanted, metadata.Author) is { } named) target = wanted = named;
        for (var n = 2; Taken(target); n++) target = $"{wanted}_{n}";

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
            metadata = metadata with { Name = name, Category = folder };
            MetadataStore.Write(assembled, metadata);
            Directory.CreateDirectory(Path.Combine(root, folder));
            Directory.Move(assembled, Path.Combine(root, target));
        }
        finally
        {
            TryDelete(assembled);
        }
        return new ImportResult(target, metadata.Name!, folder, Added: files.Count);

        bool Taken(string path) => Directory.Exists(Path.Combine(root, path)) || File.Exists(Path.Combine(root, path));
    }

    /// <summary>Aggiunge al progetto solo i file con un contenuto che non ha già. Non sostituisce mai un file esistente.</summary>
    private static ImportResult Merge(string root, string content, List<ProjectFile> files, Project owner)
    {
        var target = Path.Combine(root, owner.RelativePath);
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };
        var present = new DirectoryInfo(target).EnumerateFiles("*", options).ToLookup(f => f.Length, f => f.FullName);
        var missing = files.Where(f =>
        {
            var candidates = present[f.Size].ToList();
            if (candidates.Count == 0) return true;
            var hash = Hash(Path.Combine(content, f.RelativePath));
            return !candidates.Any(c => Hash(c).AsSpan().SequenceEqual(hash));
        }).ToList();
        var added = new List<string>();
        try
        {
            foreach (var move in ReorganizePlanner.MapFiles(owner with { RelativePath = "", Files = missing }, "new"))
            {
                var wanted = Path.Combine(target, Path.GetRelativePath("new", move.To));
                var to = wanted;
                for (var n = 2; Path.Exists(to); n++) to = Path.Combine(Path.GetDirectoryName(wanted)!, $"{Path.GetFileNameWithoutExtension(wanted)}_{n}{Path.GetExtension(wanted)}");
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Move(Path.Combine(content, move.From), to);
                added.Add(Path.GetRelativePath(target, to));
            }
        }
        catch
        {
            RemoveAdded(target, added);
            throw;
        }
        return new ImportResult(owner.RelativePath, owner.Name, owner.Category, Merged: true, missing.Count) { AddedFiles = added };
    }

    /// <summary>Toglie da un progetto i file appena aggiunti, quando l'operazione non si è completata. Sono copie: gli originali sono ancora al loro posto.</summary>
    public static void RemoveAdded(string folder, IReadOnlyList<string> added)
    {
        foreach (var relative in added)
            try
            {
                var path = Path.Combine(folder, relative);
                File.Delete(path);
                for (var d = Path.GetDirectoryName(path)!; d.Length > folder.Length && !Directory.EnumerateFileSystemEntries(d).Any(); d = Path.GetDirectoryName(d)!) Directory.Delete(d);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* si tolgono almeno gli altri */ }
    }

    public static bool IsInside(string path, string parent) =>
        (Path.GetFullPath(path).TrimEnd('\\') + "\\").StartsWith(Path.GetFullPath(parent).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    private static void TryDelete(string directory)
    {
        try { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* area temporanea: si riprova al prossimo import */ }
    }
}
