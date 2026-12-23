using System.Globalization;

namespace OneMoreEpisode.Core;

/// <summary>The movies and shows found in a folder. Only reads names; never opens or changes a video.</summary>
public sealed record Library(IReadOnlyList<Movie> Movies, IReadOnlyList<Show> Shows)
{
    public static readonly Library Empty = new([], []);

    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mkv", ".mp4", ".avi", ".m4v", ".mov", ".wmv", ".webm", ".mpg", ".mpeg", ".ts", ".m2ts", ".flv", ".ogm", ".divx",
    };

    /// <summary>
    /// Looks through a folder and everything under it. Folders Windows won't let us read are skipped.
    /// Throws <see cref="DirectoryNotFoundException"/> if the folder isn't there, such as an unplugged drive.
    /// </summary>
    public static Library Scan(string folder)
    {
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException(folder);

        // The depth limit stops a folder link that points back at its own parent.
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 12 };
        return FromFiles(folder, Directory.EnumerateFiles(folder, "*", options));
    }

    public static Library FromFiles(string folder, IEnumerable<string> files)
    {
        var videos = files
            .Where(file => Extensions.Contains(Path.GetExtension(file)) && !IsSample(file))
            .GroupBy(file => Path.GetDirectoryName(file), StringComparer.OrdinalIgnoreCase)
            .SelectMany(group => group.Select(file => VideoNames.Read(folder, file, aloneInFolder: group.Count() == 1)))
            .ToList();

        // Numbers in order, so "Rocky 2" comes before "Rocky 10".
        var byName = StringComparer.Create(CultureInfo.CurrentCulture, CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);
        return new Library(
            [.. videos.OfType<Movie>().OrderBy(m => m.Title, byName).ThenBy(m => m.Year).ThenBy(m => m.Path, byName)],
            [.. videos.OfType<Episode>()
                .GroupBy(e => e.Show, StringComparer.OrdinalIgnoreCase)
                .Select(g => new Show(g.Key, [.. g.OrderBy(e => e.Season == 0).ThenBy(e => e.Season).ThenBy(e => e.Number).ThenBy(e => e.Path, byName)]))
                .OrderBy(s => s.Name, byName)]);
    }

    private static bool IsSample(string file)
    {
        var stem = Path.GetFileNameWithoutExtension(file);
        return stem.Equals("sample", StringComparison.OrdinalIgnoreCase) || stem.EndsWith("-sample", StringComparison.OrdinalIgnoreCase);
    }
}

/// <param name="Episodes">In watching order, with specials last.</param>
public sealed record Show(string Name, IReadOnlyList<Episode> Episodes)
{
    /// <summary>The episode to watch next: the furthest one started, or the one after it if that's been watched.</summary>
    public Episode UpNext(IReadOnlyDictionary<string, Progress> progress)
    {
        for (var i = Episodes.Count - 1; i >= 0; i--)
            if (progress.TryGetValue(Episodes[i].Path, out var reached))
                return Episodes[reached.IsWatched ? Math.Min(i + 1, Episodes.Count - 1) : i];
        return Episodes[0];
    }
}
