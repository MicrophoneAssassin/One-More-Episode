namespace OneMoreEpisode.Core;

/// <param name="Language">A code from <see cref="Core.Language"/>, or null if it isn't labelled.</param>
/// <param name="IsPartial">Only translates signs or the odd foreign line, so it isn't much use for following along.</param>
/// <param name="Track">Its place among the subtitles inside the video, from 0. Null if it's a separate file.</param>
/// <param name="File">The full path of a separate file. Null if it's inside the video.</param>
public sealed record Subtitle(string? Language, bool IsPartial, int? Track, string? File = null);

/// <summary>The subtitles a video comes with, inside it or in files beside it. Ones that are part of the picture can't be seen.</summary>
/// <param name="IsSure">False if the video couldn't be looked into, so there may be more.</param>
public sealed record Subtitles(IReadOnlyList<Subtitle> All, bool IsSure)
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase) { ".srt", ".ass", ".ssa", ".vtt", ".sub", ".idx", ".smi" };

    private static readonly EnumerationOptions AnyFile = new() { IgnoreInaccessible = true };

    /// <summary>Reads a little of the video, and never changes it.</summary>
    public static Subtitles For(string video)
    {
        var inside = SubtitleTracks.Read(video);
        return new([.. inside ?? [], .. Beside(video)], inside is not null);
    }

    /// <summary>
    /// The best full subtitles in this language, or unlabelled ones if there are none. Null if there's neither.
    /// Separate files come before what's inside the video, since someone went and got them.
    /// With no language, the first full ones.
    /// </summary>
    public Subtitle? Best(string? language)
    {
        var full = All.Where(s => !s.IsPartial).ToList();
        return language is null ? full.FirstOrDefault()
            : full.Where(s => s.Language is null || s.Language == language).OrderBy(s => s.File is null).ThenBy(s => s.Language is null).FirstOrDefault();
    }

    public string Summary
    {
        get
        {
            var full = Names(All.Where(s => !s.IsPartial));
            if (full.Length > 0) return $"Subtitles: {full}";
            if (All.Count > 0) return $"Subtitles for foreign lines only: {Names(All)}";
            return IsSure ? "No subtitles found" : "Can't tell if this has subtitles";
        }
    }

    private static string Names(IEnumerable<Subtitle> subtitles) =>
        string.Join(", ", subtitles.Select(s => s.Language is { } code ? Core.Language.NameOf(code) : "unlabelled").Distinct());

    /// <summary>The files VLC finds by itself: named like the video, next to it or in a folder called Subs or Subtitles.</summary>
    private static IEnumerable<Subtitle> Beside(string video)
    {
        var folder = Path.GetDirectoryName(video)!;
        try
        {
            var stem = Path.GetFileNameWithoutExtension(video);
            // "Rocky 2.srt" starts with "Rocky", but belongs to "Rocky 2.mkv".
            var longer = Directory.EnumerateFiles(folder, "*", AnyFile)
                .Where(file => !Extensions.Contains(Path.GetExtension(file)))
                .Select(file => Path.GetFileNameWithoutExtension(file))
                .Where(other => other.Length > stem.Length && IsNamedAfter(other, stem)).ToList();

            return [.. ((string[])[folder, Path.Combine(folder, "Subs"), Path.Combine(folder, "Subtitles")])
                .Where(Directory.Exists)
                .SelectMany(place => Directory.EnumerateFiles(place, "*", AnyFile))
                .Where(file => Extensions.Contains(Path.GetExtension(file)))
                .OrderBy(file => file, StringComparer.OrdinalIgnoreCase) // an .idx before its .sub
                .DistinctBy(file => Path.GetExtension(file).Equals(".sub", StringComparison.OrdinalIgnoreCase) ? Path.ChangeExtension(file, ".idx") : file, StringComparer.OrdinalIgnoreCase)
                .Select(file => (Path: file, Name: Path.GetFileNameWithoutExtension(file)))
                .Where(file => IsNamedAfter(file.Name, stem) && !longer.Exists(other => IsNamedAfter(file.Name, other)))
                .Select(file => FromName(file.Name[stem.Length..], file.Path))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static bool IsNamedAfter(string name, string stem) =>
        name.StartsWith(stem, StringComparison.OrdinalIgnoreCase) && (name.Length == stem.Length || !char.IsLetterOrDigit(name[stem.Length]));

    /// <param name="rest">What follows the video's name, such as ".en.forced".</param>
    private static Subtitle FromName(string rest, string file)
    {
        var words = rest.Split(['.', ' ', '_', '(', ')', '[', ']'], StringSplitOptions.RemoveEmptyEntries);
        return new(words.Select(Core.Language.CodeFor).FirstOrDefault(code => code is not null), words.Contains("forced", StringComparer.OrdinalIgnoreCase), null, file);
    }
}
