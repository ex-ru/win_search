// Tells the engine which files changed, once the folders have calmed down.
using System.IO;
using WAI.Core;

namespace WAI.App;

// Debounce restarts on every event. Rename includes both names; overflow forces reconciliation.
public sealed class FileSystemWatcherRunner : IDisposable
{
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly System.Timers.Timer _debounce;
    private readonly Action<IReadOnlyCollection<string>?> _onCalm;
    private readonly object _gate = new();
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);
    private bool _fullScan, _disposed;

    public FileSystemWatcherRunner(Settings settings, Action onCalm) : this(settings, _ => onCalm()) { }
    public FileSystemWatcherRunner(Settings settings, Action<IReadOnlyCollection<string>?> onCalm, double debounceMilliseconds = 15000)
    {
        _onCalm = onCalm;
        _debounce = new System.Timers.Timer(debounceMilliseconds) { AutoReset = false };
        _debounce.Elapsed += (_, _) => Flush();
        foreach (string folder in settings.Folders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(folder)) continue;
            try
            {
                var watcher = new FileSystemWatcher(folder) {
                    IncludeSubdirectories = true, InternalBufferSize = 64 * 1024,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.DirectoryName | NotifyFilters.Size
                };
                watcher.Changed += (_, e) => Queue(e.FullPath);
                watcher.Created += (_, e) => Queue(e.FullPath);
                watcher.Deleted += (_, e) => Queue(e.FullPath);
                watcher.Renamed += (_, e) => { Queue(e.OldFullPath); Queue(e.FullPath); };
                watcher.Error += (_, _) => Queue(null);
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            { ErrorLog.Write("watch folder: " + ex.Message); Queue(null); }
        }
    }

    private void Queue(string? path)
    {
        lock (_gate)
        {
            if (_disposed) return;
            // Missing paths can be deleted/renamed directories, even if their names end in .tmp.
            if (path is not null && File.Exists(path) && Rules.IsTemporaryOrLockFile(Path.GetFileName(path))) return;
            if (path is null || _paths.Count >= 10000) { _fullScan = true; _paths.Clear(); }
            else if (!_fullScan) _paths.Add(path);
            _debounce.Stop(); _debounce.Start();
        }
    }
    private void Flush()
    {
        lock (_gate)
        {
            if (_disposed) return;
            var paths = _fullScan ? null : _paths.ToArray();
            _fullScan = false; _paths.Clear();
            _onCalm(paths);
        }
    }
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _debounce.Stop(); _debounce.Dispose();
            foreach (var watcher in _watchers) watcher.Dispose();
        }
    }
}
