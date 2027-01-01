namespace ThreeDHelper.Infrastructure.Library;

/// <summary>Segnala una sola volta gruppi di modifiche ravvicinate. In caso di errore chiede comunque una riscansione.</summary>
public sealed class LibraryWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;
    private readonly Timer _timer;
    private readonly TimeSpan _delay;

    public LibraryWatcher(string root, Action changed, TimeSpan? delay = null, bool recursive = true)
    {
        _delay = delay ?? TimeSpan.FromSeconds(2);
        _timer = new Timer(_ => changed());
        _watcher = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = recursive,
            InternalBufferSize = 64 * 1024,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        };
        _watcher.Created += OnEvent;
        _watcher.Deleted += OnEvent;
        _watcher.Changed += OnEvent;
        _watcher.Renamed += OnEvent;
        _watcher.Error += (_, _) => Restart();
        _watcher.EnableRaisingEvents = true;
    }

    private void OnEvent(object sender, FileSystemEventArgs e)
    {
        if (!e.FullPath.Contains(LibraryScanner.StagingFolder, StringComparison.OrdinalIgnoreCase)) Restart();
    }

    private void Restart()
    {
        try { _timer.Change(_delay, Timeout.InfiniteTimeSpan); }
        catch (ObjectDisposedException) { }
    }

    public void Dispose()
    {
        _watcher.Dispose();
        _timer.Dispose();
    }
}
