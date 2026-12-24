using System.Collections.Concurrent;

namespace WAI.Core;

/// <summary>Bounded local diagnostics; failure to log must never interrupt file search.</summary>
public static class LocalLog
{
    private static readonly ConcurrentDictionary<string, object> Gates = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, (string Text, long At)> Reported = new();

    /// <summary>Where <see cref="Error"/> goes: the app's journal, or the command line's stderr.</summary>
    public static Action<string>? Sink { get; set; }

    /// <summary>Records a database or indexing error the caller recovers from. The same error
    /// in the same place is repeated at most every ten minutes: some callers poll.</summary>
    public static void Error(string context, Exception error)
    {
        if (Sink is not { } sink || error is OperationCanceledException) return;
        string text = $"{context}: {error.GetType().Name} - {error.Message}";
        long now = Environment.TickCount64;
        if (Reported.TryGetValue(context, out var last) && last.Text == text && now - last.At < 600_000) return;
        Reported[context] = (text, now);
        try { sink(text); }
        catch (Exception) { } // logging never interrupts the search
    }

    public static void Write(string path, string message, long maxBytes = 2 * 1024 * 1024)
    {
        try
        {
            path = Path.GetFullPath(path);
            lock (Gates.GetOrAdd(path, _ => new object()))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length >= maxBytes)
                    File.Move(path, path + ".previous", overwrite: true);
                // Native runtimes sometimes emit a whole tensor dump as one line.
                if (message.Length > 16 * 1024) message = message[..(16 * 1024)] + "…";
                File.AppendAllText(path, $"[{DateTimeOffset.Now:O}] {message}{Environment.NewLine}");
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { }
    }
}
