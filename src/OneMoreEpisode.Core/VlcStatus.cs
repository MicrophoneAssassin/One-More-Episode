using System.Text.Json;

namespace OneMoreEpisode.Core;

/// <summary>Reads the answer from VLC's own web interface.</summary>
public static class VlcStatus
{
    /// <summary>How far VLC is into the video, or null if it isn't playing or paused on that file.</summary>
    public static Progress? Read(string json, string fileName)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (Child(root, "state") is not { ValueKind: JsonValueKind.String } state || state.GetString() is not ("playing" or "paused")) return null;

            // Someone can open another file in the same VLC window. That isn't this video's progress.
            var name = Child(Child(Child(Child(root, "information"), "category"), "meta"), "filename");
            if (name is { ValueKind: JsonValueKind.String } playing && playing.GetString() != fileName) return null;

            var position = Number(root, "time");
            var length = Number(root, "length");
            return position > 0 && length > 0 ? new Progress(position, length) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement? Child(JsonElement? parent, string name) =>
        parent is { ValueKind: JsonValueKind.Object } element && element.TryGetProperty(name, out var child) ? child : null;

    private static int Number(JsonElement root, string name) =>
        Child(root, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number) ? number : 0;
}
