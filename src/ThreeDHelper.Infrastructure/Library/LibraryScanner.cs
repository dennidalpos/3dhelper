using ThreeDHelper.Core.Library;

namespace ThreeDHelper.Infrastructure.Library;

/// <param name="Folders">Cartelle di categoria, anche vuote, con percorso relativo.</param>
public sealed record ScanResult(IReadOnlyList<Project> Projects, IReadOnlyList<string> Archives, IReadOnlyList<string> Unreadable, IReadOnlyList<string> Folders);

/// <summary>Legge la cartella di lavoro senza modificarla.</summary>
public static class LibraryScanner
{
    public const string StagingFolder = ".3dhelper-tmp";
    private static readonly EnumerationOptions Options = new() { IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };

    public static ScanResult Scan(string root, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        var projects = new List<Project>();
        var archives = new List<string>();
        var unreadable = new List<string>();
        var folders = new List<string>();
        var rootInfo = new DirectoryInfo(root);
        if (!rootInfo.Exists) throw new DirectoryNotFoundException($"Cartella non trovata: {root}");
        Visit(rootInfo, "");
        projects.Sort((a, b) => string.Compare(a.RelativePath, b.RelativePath, StringComparison.OrdinalIgnoreCase));
        // Una sottocartella senza modelli dentro un progetto (per esempio le foto) non è una categoria.
        var owners = projects.Where(p => !p.IsLoose).Select(p => p.RelativePath + "\\").ToList();
        folders.RemoveAll(f => owners.Any(o => f.StartsWith(o, StringComparison.OrdinalIgnoreCase)));
        return new ScanResult(projects, archives, unreadable, folders);

        // Restituisce i file non assegnati ad alcun progetto, che passano alla cartella superiore.
        List<FileInfo> Visit(DirectoryInfo directory, string relative)
        {
            ct.ThrowIfCancellationRequested();
            List<FileInfo> own;
            List<DirectoryInfo> children;
            try
            {
                own = [.. directory.EnumerateFiles("*", Options)];
                children = [.. directory.EnumerateDirectories("*", Options).Where(d => d.Name is not (FileKinds.MetadataFolder or StagingFolder))];
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                unreadable.Add(directory.FullName);
                return [];
            }

            ProjectMetadata? saved = null;
            var isLocked = false;
            try { saved = MetadataStore.Load(directory.FullName); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { isLocked = true; }
            // Una scheda che ora non si legge è comunque quella di un progetto salvato.
            var hasName = isLocked || saved?.Name is not null;
            var before = projects.Count;
            foreach (var child in children)
            {
                // Dentro un progetto con dati salvati le sottocartelle sono varianti, a meno che contengano altri progetti salvati.
                if (saved?.IncludeSubfolders == true || FileKinds.IsStandardFolder(child.Name) || (hasName && !HasSavedProjects(child))) Collect(child, own);
                else own.AddRange(Visit(child, Path.Combine(relative, child.Name)));
            }
            archives.AddRange(own.Where(f => f.DirectoryName == directory.FullName && FileKinds.Of(f.Name) == FileKind.Archive).Select(f => f.FullName));

            var isProject = isLocked || saved is not null || own.Any(f => FileKinds.Of(f.Name) is FileKind.Model or FileKind.Source);
            if (!isProject)
            {
                if (relative.Length > 0) folders.Add(relative);
                return own;
            }

            var isLoose = relative.Length == 0 || (projects.Count > before && !hasName);
            // Gli archivi accanto ad altri progetti sono download da importare, non parte dei file sciolti.
            if (isLoose && relative.Length > 0) folders.Add(relative);
            if (isLoose) own.RemoveAll(f => FileKinds.Of(f.Name) == FileKind.Archive);
            projects.Add(Build(root, directory, relative, own, saved, isLoose) with { IsMetadataUnreadable = isLocked });
            progress?.Report(projects.Count);
            return [];
        }

        void Collect(DirectoryInfo directory, List<FileInfo> target)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                target.AddRange(directory.EnumerateFiles("*", Options));
                foreach (var child in directory.EnumerateDirectories("*", Options))
                    if (child.Name != FileKinds.MetadataFolder) Collect(child, target);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                unreadable.Add(directory.FullName);
            }
        }
    }

    private static bool HasSavedProjects(DirectoryInfo directory) =>
        directory.EnumerateDirectories(FileKinds.MetadataFolder, new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System }).Any();

    private static Project Build(string root, DirectoryInfo directory, string relative, List<FileInfo> files, ProjectMetadata? saved, bool isLoose)
    {
        var metadata = saved ?? new ProjectMetadata();
        var parsed = NameNormalizer.ParseFolder(directory.Name);
        if (!isLoose)
        {
            foreach (var readme in files.Where(f => f.Name.Equals("README.txt", StringComparison.OrdinalIgnoreCase) || f.Name.Equals("LICENSE.txt", StringComparison.OrdinalIgnoreCase)))
                try
                {
                    if (readme.Length < 1 << 20) metadata = ReadmeParser.Apply(metadata, File.ReadAllText(readme.FullName));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* dato facoltativo */ }
            if (metadata.SourceUrl is null && parsed.ThingId is { } id)
                metadata = metadata with { SourceUrl = ProjectMetadata.ThingAddress($"{id}") };
        }
        var name = metadata.Name ?? (relative.Length == 0 ? "File sciolti" : isLoose ? "Varie" : parsed.Name);
        var category = metadata.Category ?? (isLoose ? relative : Path.GetDirectoryName(relative) ?? "");
        return new Project
        {
            Root = root,
            RelativePath = relative,
            Name = name,
            Category = category,
            Metadata = metadata,
            IsLoose = isLoose,
            Files = [.. files.OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase)
                .Select(f => new ProjectFile(Path.GetRelativePath(directory.FullName, f.FullName), FileKinds.Of(f.Name), f.Length, f.LastWriteTimeUtc))],
        };
    }
}
