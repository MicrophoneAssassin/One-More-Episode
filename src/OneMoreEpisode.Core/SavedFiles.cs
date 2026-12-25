using System.Text.Json;

namespace OneMoreEpisode.Core;

/// <summary>The app's own two files: the settings, and how far into each video someone got.</summary>
/// <param name="folder">Normally <c>%AppData%\OneMoreEpisode</c>.</param>
public sealed class SavedFiles(string folder)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string _progress = Path.Combine(folder, "progress.json");
    private readonly string _settings = Path.Combine(folder, "settings.json");

    private sealed record Settings(string? LibraryFolder = null, string? Theme = null, Places? Places = null, string? TmdbKey = null, string? SubtitleLanguage = null);

    private Settings Current => Read<Settings>(_settings) ?? new();

    public Places Places
    {
        // LibraryFolder is from when there could only be one, for movies and TV together.
        get => Current is { Places: { } places } ? places
            : Current.LibraryFolder is { } folder ? new([folder], [folder], [], AutoFind: false)
            : Places.Default;
        set => Write(_settings, Current with { Places = value, LibraryFolder = null });
    }

    /// <summary>Null until someone picks one.</summary>
    public string? Theme
    {
        get => Current.Theme;
        set => Write(_settings, Current with { Theme = value });
    }

    /// <summary>For downloading covers. Null if there isn't one, and then nothing is looked up.</summary>
    public string? TmdbKey
    {
        get => Current.TmdbKey;
        set => Write(_settings, Current with { TmdbKey = value });
    }

    /// <summary>A code from <see cref="Language"/>. Null to let VLC decide.</summary>
    public string? SubtitleLanguage
    {
        get => Current.SubtitleLanguage;
        set => Write(_settings, Current with { SubtitleLanguage = value });
    }

    /// <summary>Progress by the video's full path, ignoring case.</summary>
    public IReadOnlyDictionary<string, Progress> LoadProgress() => ReadProgress();

    /// <summary>Reads the file again first, so a second window's progress isn't lost.</summary>
    public void SaveProgress(string video, Progress progress)
    {
        var all = ReadProgress();
        all[video] = progress;
        Write(_progress, all);
    }

    private Dictionary<string, Progress> ReadProgress()
    {
        var all = new Dictionary<string, Progress>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, progress) in Read<Dictionary<string, Progress>>(_progress) ?? [])
            if (progress is not null) all[path] = progress;
        return all;
    }

    /// <summary>
    /// Null if there's no file. A corrupt one is copied to <c>.bad</c> and treated as missing.
    /// One that can't be read throws, since carrying on would save over a good file.
    /// </summary>
    private static T? Read<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        var text = File.ReadAllText(path);
        try
        {
            return JsonSerializer.Deserialize<T>(text);
        }
        catch (JsonException)
        {
            File.Copy(path, path + ".bad", overwrite: true);
            return null;
        }
    }

    private static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Write beside it, then swap, so a crash halfway can't leave a half-written file.
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, Json));
        File.Move(temp, path, overwrite: true);
    }
}
