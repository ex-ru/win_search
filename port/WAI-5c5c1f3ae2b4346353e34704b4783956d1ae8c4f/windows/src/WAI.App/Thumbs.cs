// Thumbnails: small JPEGs in %LocalAppData%\WAI\thumbs\, one per file +
// moment, capped at 200 MB (oldest pruned on startup). Images decode with
// GDI+; video frames come from FFmpeg at the result's moment (bundled exe,
// else WAI_FFMPEG test override). Anything missing gives null: the UI
// shows an icon instead. Never throws.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using WAI.Core;

namespace WAI.App;

public static class Thumbs
{
    public const int Size = 320;
    private const long CapBytes = 200L << 20;

    public static string Dir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "WAI", "thumbs");

    public static void Prune()
    {
        try
        {
            var dir = new DirectoryInfo(Dir);
            if (!dir.Exists) return;
            var files = dir.GetFiles("*.jpg").OrderBy(f => f.LastWriteTimeUtc).ToList();
            long total = files.Sum(f => f.Length);
            foreach (var f in files)
            {
                if (total <= CapBytes) break;
                total -= f.Length;
                try { f.Delete(); } catch { }
            }
        }
        catch { }
    }

    /// <summary>Thumbnail for an image file, or null.</summary>
    public static string? ForImage(string path)
    {
        string key = Key(path, "img");
        string dest = Path.Combine(Dir, key);
        if (File.Exists(dest)) { Touch(dest); return dest; }
        try
        {
            using var src = Image.FromFile(path);
            using var thumb = Fit(src, Size);
            return Publish(dest, tmp => { thumb.Save(tmp, ImageFormat.Jpeg); return true; });
        }
        catch { return null; }
    }

    /// <summary>Video frame at seconds, or null (needs ffmpeg).</summary>
    public static string? ForVideo(string path, double seconds)
    {
        string key = Key(path, $"frame{(int)seconds}");
        string dest = Path.Combine(Dir, key);
        if (File.Exists(dest)) { Touch(dest); return dest; }
        string? ffmpeg = FindFFmpeg();
        if (ffmpeg is null) return null;
        try
        {
            return Publish(dest, tmp => ChildProcess.Run(
                new System.Diagnostics.ProcessStartInfo(ffmpeg, FrameArguments(path, seconds, tmp)),
                TimeSpan.FromSeconds(30)) is { Exit: 0 });
        }
        catch { return null; }
    }

    // FFmpeg reads only a decimal point, whatever the system language is.
    internal static string FrameArguments(string path, double seconds, string output) => string.Create(CultureInfo.InvariantCulture,
        $"-hide_banner -v error -ss {seconds:0.0} -i \"{path}\" -frames:v 1 -vf scale={Size}:-1 \"{output}\"");

    /// <summary>Writes to a file of its own, then moves it into place: two requests for the
    /// same thumbnail don't touch each other, and nobody sees half a picture.</summary>
    internal static string? Publish(string dest, Func<string, bool> write)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        string tmp = $"{dest}.{Guid.NewGuid():N}.tmp.jpg";
        try
        {
            if (!write(tmp) || !File.Exists(tmp)) return null;
            try { File.Move(tmp, dest, overwrite: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Another request put the same picture there and it is in use.
                if (!File.Exists(dest)) return null;
            }
            return dest;
        }
        finally { try { File.Delete(tmp); } catch { } }
    }

    private static Bitmap Fit(Image src, int max)
    {
        double scale = Math.Min(1.0, (double)max / Math.Max(src.Width, src.Height));
        int w = Math.Max(1, (int)Math.Round(src.Width * scale));
        int h = Math.Max(1, (int)Math.Round(src.Height * scale));
        var bmp = new Bitmap(w, h);
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(src, 0, 0, w, h);
        return bmp;
    }

    private static string Key(string path, string what)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(what + "|" + path.ToLowerInvariant()));
        return Convert.ToHexString(hash)[..16] + ".jpg";
    }

    private static void Touch(string dest)
    {
        try { File.SetLastWriteTimeUtc(dest, DateTime.UtcNow); } catch { }
    }

    private static string? FindFFmpeg()
    {
        if (Environment.GetEnvironmentVariable("WAI_FFMPEG") is { Length: > 0 } dir)
        {
            string f = Path.Combine(dir, "ffmpeg.exe");
            if (File.Exists(f)) return f;
        }
        string next = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        if (File.Exists(next)) return next;
        string localTool = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WAI", "tools", "ffmpeg", "ffmpeg.exe");
        return File.Exists(localTool) ? localTool : null;
    }
}
