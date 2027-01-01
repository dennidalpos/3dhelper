using ThreeDHelper.Core.Library;
using ThreeDHelper.Core.Sources;
using ThreeDHelper.Infrastructure.Import;

namespace ThreeDHelper.Infrastructure.Online;

/// <summary>Scarica i file scelti in un'area temporanea e li importa come un normale progetto.</summary>
public sealed class OnlineImporter(AppPaths paths, ProjectImporter importer)
{
    public async Task<ImportResult> DownloadAsync(IModelSource source, SourceDetails details, IReadOnlyList<SourceFile> files, string root, string? category,
        IReadOnlyCollection<string> categories, IProgress<double>? progress, CancellationToken ct)
    {
        var folder = Path.Combine(paths.Root, "downloads", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var total = Math.Max(1, files.Sum(f => f.Size));
            long done = 0;
            foreach (var file in files)
            {
                var target = ProjectImporter.SafePath(folder, file.Name.Replace('/', '_').Replace('\\', '_'));
                for (var n = 2; File.Exists(target); n++)
                    target = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(file.Name)} ({n}){Path.GetExtension(file.Name)}");
                var start = done;
                await using (var output = new FileStream(target, FileMode.CreateNew))
                    await source.DownloadAsync(file, output, new Relay(bytes => progress?.Report(Math.Min(1, (double)(start + bytes) / total))), ct).ConfigureAwait(false);
                done += new FileInfo(target).Length;
            }
            var metadata = new ProjectMetadata
            {
                Name = details.Model.Title,
                Author = details.Model.Author,
                License = details.License,
                Tags = details.Tags,
                SourceUrl = details.Model.PageUrl,
                SourceConfirmed = true,
            };
            return await Task.Run(() => importer.Import(root, folder, category, categories, metadata, ct), ct).ConfigureAwait(false);
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private sealed class Relay(Action<long> report) : IProgress<long>
    {
        public void Report(long value) => report(value);
    }
}
