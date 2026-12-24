// The colored type badge (PDF, IMG, CODE…) next to each search result.

using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;

namespace WAI.App;

/// <summary>What a badge shows. The brushes are frozen and shared by all results.</summary>
public sealed record FileBadge(string TextRu, string TextEn, Brush Background, Brush Border, Brush Foreground)
{
    private static readonly FileBadge Pdf = Make("PDF", "PDF", "#3D1818", "#E53935", "#FF8A80");
    private static readonly FileBadge Screenshot = Make("СКРИН", "SCREEN", "#0D2E35", "#00ACC1", "#80DEEA");
    private static readonly FileBadge Image = Make("IMG", "IMG", "#2A183D", "#AB47BC", "#E1BEE7");
    private static readonly FileBadge Code = Make("CODE", "CODE", "#182E19", "#43A047", "#A5D6A7");
    private static readonly FileBadge Video = Make("ВИДЕО", "VIDEO", "#3D2714", "#FB8C00", "#FFCC80");
    private static readonly FileBadge Audio = Make("АУДИО", "AUDIO", "#3A162B", "#E91E63", "#F48FB1");
    private static readonly FileBadge PlainText = Make("TXT", "TXT", "#1A2E26", "#26A69A", "#80CBC4");
    private static readonly FileBadge Document = Make("DOC", "DOC", "#0D243D", "#1E88E5", "#90CAF9");

    public string Text => Loc.IsRu ? TextRu : TextEn;

    /// <summary>The badge for an indexed kind; the lower-case extension (with its dot)
    /// decides when the kind alone does not. The order matters: the first match wins.</summary>
    public static FileBadge For(string kind, string extension) => (kind, extension) switch
    {
        ("Pdf", _) or (_, ".pdf") => Pdf,
        ("Screenshot", _) => Screenshot,
        ("Image", _) or (_, ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".bmp" or ".tiff" or ".tif" or ".svg") => Image,
        ("Code", _) or (_, ".cs" or ".js" or ".ts" or ".py" or ".cpp" or ".c" or ".h" or ".rs" or ".go" or ".java"
            or ".html" or ".css" or ".php" or ".sh" or ".ps1") => Code,
        ("Video", _) or (_, ".mp4" or ".mkv" or ".avi" or ".mov" or ".webm") => Video,
        ("Audio", _) or (_, ".mp3" or ".wav" or ".flac" or ".m4a" or ".ogg" or ".aac") => Audio,
        (_, ".txt" or ".md" or ".markdown" or ".log" or ".csv" or ".tsv" or ".json" or ".yaml" or ".yml" or ".ini") => PlainText,
        _ => Document,
    };

    private static FileBadge Make(string ru, string en, string background, string border, string foreground) =>
        new(ru, en, Frozen(background), Frozen(border), Frozen(foreground));

    private static SolidColorBrush Frozen(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
