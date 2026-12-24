// The one place that knows where the bundled native tools live.

namespace WAI.Core;

public static class NativeTools
{
    /// <summary>ffmpeg and ffprobe: the folder in WAI_FFMPEG (tests, your own install), else next
    /// to the exe, else the app's tools folder. Never PATH. The files may still be missing.</summary>
    public static FFmpegPaths FFmpeg()
    {
        string folder = Environment.GetEnvironmentVariable("WAI_FFMPEG") is { Length: > 0 } configured ? configured
            : File.Exists(Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe")) ? AppContext.BaseDirectory
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WAI", "tools", "ffmpeg");
        return new FFmpegPaths(Path.Combine(folder, "ffmpeg.exe"), Path.Combine(folder, "ffprobe.exe"));
    }

    /// <summary>The PDFium the app ships with, next to the exe. May be missing.</summary>
    public static string BundledPdfium => Path.Combine(AppContext.BaseDirectory, "pdfium.dll");

    /// <summary>PDFium for the preview, which also works from a build
    /// tree: native\x64 in any folder above the exe.</summary>
    public static string PreviewPdfium()
    {
        string[] inApp =
        [
            BundledPdfium,
            Path.Combine(AppContext.BaseDirectory, "native", "x64", "pdfium.dll"),
            Path.Combine(AppContext.BaseDirectory, "runtimes", "win-x64", "native", "pdfium.dll"),
        ];
        if (inApp.FirstOrDefault(File.Exists) is { } found) return found;
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string candidate = Path.Combine(folder.FullName, "native", "x64", "pdfium.dll");
            if (File.Exists(candidate)) return candidate;
        }
        return BundledPdfium;
    }
}
