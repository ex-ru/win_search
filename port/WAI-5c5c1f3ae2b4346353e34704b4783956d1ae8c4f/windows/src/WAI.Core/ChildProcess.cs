using System.Diagnostics;

namespace WAI.Core;

/// <summary>Runs a console helper to completion without letting it hang the caller.</summary>
public static class ChildProcess
{
    /// <summary>Reads both output streams while waiting, so a chatty process can't block on
    /// a full pipe. Null when it didn't start or didn't finish in time; it is stopped then.
    /// <paramref name="started"/> sees the running process first.</summary>
    public static (int Exit, string Output)? Run(ProcessStartInfo start, TimeSpan timeout, Action<Process>? started = null)
    {
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        using var process = Process.Start(start);
        if (process is null) return null;
        started?.Invoke(process);
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        var deadline = Stopwatch.StartNew();
        if (process.WaitForExit(timeout))
        {
            // A grandchild can keep the pipes open after the process itself is gone.
            var left = timeout - deadline.Elapsed;
            if (Task.WaitAll([output, errors], left > TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1)))
                return (process.ExitCode, output.Result);
        }
        Stop(process);
        return null;
    }

    public static void Stop(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            process.WaitForExit(3000);
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }
}

/// <summary>Stops a process that uses no processor time for <c>limit</c>. A long film may
/// decode for many minutes, so a fixed total would cut off honest work.</summary>
public sealed class StallGuard : IDisposable
{
    private const int Ticks = 4;
    private readonly Process _process;
    private readonly Timer _timer;
    private TimeSpan _last = TimeSpan.MinValue;
    private int _idle;

    public StallGuard(Process process, TimeSpan limit)
    {
        _process = process;
        // Ticks rather than wall time: sleep mode must not count as a stall.
        _timer = new Timer(_ => Check(), null, limit / Ticks, limit / Ticks);
    }

    public bool Stalled { get; private set; }

    private void Check()
    {
        lock (_timer)
        {
            if (Stalled) return;
            try
            {
                _process.Refresh();
                if (_process.HasExited) return;
                var used = _process.TotalProcessorTime;
                _idle = used == _last ? _idle + 1 : 0;
                _last = used;
            }
            catch (InvalidOperationException) { return; }
            catch (System.ComponentModel.Win32Exception) { return; }
            if (_idle < Ticks) return;
            Stalled = true;
        }
        ChildProcess.Stop(_process);
    }

    public void Dispose()
    {
        using var stopped = new ManualResetEvent(false);
        if (_timer.Dispose(stopped)) stopped.WaitOne();
    }
}
