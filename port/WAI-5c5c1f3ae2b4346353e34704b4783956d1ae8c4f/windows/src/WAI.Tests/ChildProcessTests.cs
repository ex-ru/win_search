using System.Diagnostics;
using System.Globalization;
using System.IO;
using WAI.App;
using WAI.Core;
using Xunit;

namespace WAI.Tests;

public sealed class ChildProcessTests
{
    // Waits for a signal nobody sends: runs, but uses no processor time.
    private static ProcessStartInfo Idle() => new("waitfor.exe", $"/t 60 wai{Guid.NewGuid():N}");

    [Fact]
    public void A_process_over_the_limit_is_stopped()
    {
        var clock = Stopwatch.StartNew();
        Assert.Null(ChildProcess.Run(Idle(), TimeSpan.FromMilliseconds(500)));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), $"Took {clock.Elapsed}.");
    }

    [Fact]
    public void Much_error_output_does_not_block_the_process()
    {
        var result = ChildProcess.Run(new ProcessStartInfo("cmd.exe",
            "/c \"(for /L %i in (1,1,3000) do @echo a long line that fills the pipe buffer quickly 1>&2) & echo done\""), TimeSpan.FromSeconds(60));
        Assert.NotNull(result);
        Assert.Equal(0, result.Value.Exit);
        Assert.Equal("done", result.Value.Output.Trim());
    }

    [Fact]
    public void A_stalled_process_is_stopped()
    {
        var start = Idle();
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        using var process = Process.Start(start)!;
        using var guard = new StallGuard(process, TimeSpan.FromSeconds(1));
        bool exited = process.WaitForExit(20_000);
        if (!exited) process.Kill();
        Assert.True(exited, "The idle process was left running.");
        Assert.True(guard.Stalled);
    }

    [Theory]
    [InlineData("ru-RU")]
    [InlineData("en-US")]
    public void Video_moment_is_written_with_a_point(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try { Assert.Contains("-ss 12.5 ", Thumbs.FrameArguments(@"C:\a.mp4", 12.5, @"C:\t.jpg")); }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Fact]
    public void Simultaneous_thumbnails_do_not_clash()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wai_thumbs_" + Guid.NewGuid().ToString("N"));
        string dest = Path.Combine(folder, "a.jpg");
        try
        {
            using var together = new Barrier(4);
            var results = new string?[4];
            Parallel.For(0, 4, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => results[i] = Thumbs.Publish(dest, tmp =>
            {
                using var file = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                together.SignalAndWait(TimeSpan.FromSeconds(10));
                file.Write("picture"u8);
                return true;
            }));
            Assert.All(results, r => Assert.Equal(dest, r));
            Assert.Equal("picture", File.ReadAllText(dest));
            Assert.Null(Thumbs.Publish(Path.Combine(folder, "b.jpg"), tmp => { File.WriteAllText(tmp, "half"); return false; }));
            Assert.Equal([dest], Directory.GetFiles(folder));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void Hugging_Face_cache_folder_has_its_real_name()
    {
        string folder = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(ModelFiles.SnapshotDirectory())))!;
        Assert.Equal("models--" + string.Join("--", ModelFiles.Repository.Split('/')), folder);
        Assert.Equal(3, folder.Split("--").Length);
    }
}
