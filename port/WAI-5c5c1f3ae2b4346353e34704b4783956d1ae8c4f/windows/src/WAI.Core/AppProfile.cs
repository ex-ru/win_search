using System.Text.Json;

namespace WAI.Core;

/// <summary>
/// The part of the app's settings that other programs need to serve the same index:
/// the active model and the chosen folders. Read only; the app owns the file.
/// </summary>
public sealed record AppProfile(string Model, IReadOnlyList<string>? Folders)
{
    /// <summary>Defaults when the file is missing, damaged or names an unknown model.</summary>
    public static AppProfile Read(string settingsPath)
    {
        string model = ModelCatalog.DefaultModelId;
        IReadOnlyList<string>? folders = null;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(settingsPath));
            var root = document.RootElement;
            if (root.TryGetProperty("EmbeddingModel", out var m) && m.ValueKind == JsonValueKind.String)
                model = ModelCatalog.Get(m.GetString()!).Id;
            if (root.TryGetProperty("Folders", out var f) && f.ValueKind == JsonValueKind.Array)
            {
                var chosen = f.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String)
                    .Select(e => e.GetString()!).Where(p => p.Length > 0).ToArray();
                if (chosen.Length > 0) folders = chosen;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // No settings: the index itself still limits what can be read.
        }

        return new(model, folders);
    }
}
