namespace ThreeDHelper.Infrastructure.Import;

/// <summary>Segnala gli ZIP completi arrivati nella cartella Download, anche quelli scaricati mentre l'app era chiusa. Non li apre e non li sposta.</summary>
public sealed class DownloadsWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;
    private readonly Action<string> _found;

    /// <param name="since">Gli ZIP già presenti prima di questo momento (UTC) vengono ignorati.</param>
    public DownloadsWatcher(string folder, DateTime since, Action<string> found)
    {
        _found = found;
        _watcher = new FileSystemWatcher(folder, "*.zip") { NotifyFilter = NotifyFilters.FileName };
        _watcher.Created += (_, e) => _ = NotifyWhenReady(e.FullPath);
        // I browser scaricano con un nome provvisorio e rinominano alla fine.
        _watcher.Renamed += (_, e) => _ = NotifyWhenReady(e.FullPath);
        _watcher.EnableRaisingEvents = true;
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*.zip").Where(f => f.CreationTimeUtc >= since)) _ = NotifyWhenReady(file.FullName);
    }

    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    private async Task NotifyWhenReady(string path)
    {
        if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) return;
        for (var attempt = 0; attempt < 60; attempt++)
        {
            await Task.Delay(1000).ConfigureAwait(false);
            try
            {
                if (!File.Exists(path)) return;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                    if (stream.Length == 0) continue;
                _found(path);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* ancora in scrittura */ }
        }
    }

    public void Dispose() => _watcher.Dispose();
}
