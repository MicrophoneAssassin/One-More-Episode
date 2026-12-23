using System.Globalization;
using System.IO.Enumeration;

namespace OneMoreEpisode.Core;

/// <summary>The movies and shows found in the chosen places. Only reads names; never opens or changes a video.</summary>
public sealed record Library(IReadOnlyList<Movie> Movies, IReadOnlyList<Show> Shows)
{
    public static readonly Library Empty = new([], []);

    /// <summary>Chosen folders that weren't there or couldn't be read, such as on an unplugged drive.</summary>
    public IReadOnlyList<string> Missing { get; init; } = [];

    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mkv", ".mp4", ".avi", ".m4v", ".mov", ".wmv", ".webm", ".mpg", ".mpeg", ".ts", ".m2ts", ".flv", ".ogm", ".divx",
    };

    /// <summary>On a whole drive, anything smaller is nearly always a game's cutscene, a phone clip or not a video at all.</summary>
    private const long SmallestOnADrive = 50 * 1024 * 1024;

    private static readonly HashSet<string> NotMedia = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "Windows.old", "Program Files", "Program Files (x86)", "node_modules",
        "steamapps", "Epic Games", "EpicGames", "GOG", "GOG Games", "GOG Galaxy", "XboxGames", "Games", "romfs",
    };

    /// <summary>The drives in or plugged into this PC. Not network drives or discs.</summary>
    public static IReadOnlyList<string> LocalDrives() =>
        [.. DriveInfo.GetDrives().Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable && d.IsReady).Select(d => d.Name)];

    /// <summary>
    /// Looks through the chosen folders, and every drive too if <see cref="Places.AutoFind"/> is on. On a whole drive,
    /// Windows, programs, games, hidden folders and small clips are left out. A chosen folder has no such limits.
    /// </summary>
    /// <param name="drives">Normally <see cref="LocalDrives"/>.</param>
    public static Library Scan(Places places, IEnumerable<string>? drives = null, long smallest = SmallestOnADrive)
    {
        var skip = PathSet(places.Skip);
        var tv = PathSet(places.Tv);
        var movies = PathSet(places.Movies);
        var chosen = PathSet(tv.Concat(movies).Except(skip, StringComparer.OrdinalIgnoreCase));
        // Each chosen folder is looked through on its own, so a scan of the folder or drive around it stops there.
        var stops = PathSet(chosen.Concat(skip));

        var roots = chosen
            .Select(folder => (Path: folder, Kind: (tv.Contains(folder) ? FolderKind.Tv : 0) | (movies.Contains(folder) ? FolderKind.Movies : 0), IsDrive: false))
            .Concat((places.AutoFind ? drives ?? LocalDrives() : []).Where(drive => !stops.Contains(drive))
                .Select(drive => (Path: drive, Kind: FolderKind.Mixed, IsDrive: true)))
            .ToList();

        var results = roots.AsParallel().AsOrdered().Select(root =>
        {
            var files = new List<string>();
            var isRead = TryFindFiles(root.Path, root.IsDrive, smallest, stops, files);
            return (root, isRead, Videos: Read(root.Path, files, root.Kind));
        }).ToList();

        return Build(results.SelectMany(r => r.Videos)) with
        {
            Missing = [.. results.Where(r => !r.isRead && !r.root.IsDrive).Select(r => r.root.Path)],
        };
    }

    /// <summary>The same library without the videos in skipped folders, to save scanning again.</summary>
    public Library Without(Places places) => this with
    {
        Movies = [.. Movies.Where(m => !places.Skips(m.Path))],
        Shows = [.. Shows.Select(s => s with { Episodes = [.. s.Episodes.Where(e => !places.Skips(e.Path))] }).Where(s => s.Episodes.Count > 0)],
    };

    private static HashSet<string> PathSet(IEnumerable<string> paths) =>
        new(paths.Select(Path.TrimEndingDirectorySeparator), StringComparer.OrdinalIgnoreCase);

    /// <returns>False if the folder isn't there or couldn't be read to the end. What was found so far is kept.</returns>
    private static bool TryFindFiles(string root, bool isDrive, long smallest, HashSet<string> stops, List<string> found)
    {
        // Hidden and system folders, such as AppData and the Recycle Bin, are skipped by default.
        // The depth limit stops a folder link that points back at its own parent.
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        if (!isDrive) options.MaxRecursionDepth = 12;
        try
        {
            var files = new FileSystemEnumerable<string>(root, (ref FileSystemEntry entry) => entry.ToFullPath(), options)
            {
                ShouldIncludePredicate = (ref FileSystemEntry entry) =>
                    !entry.IsDirectory && (!isDrive || entry.Length >= smallest) && Extensions.Contains(Path.GetExtension(entry.FileName).ToString()),
                ShouldRecursePredicate = (ref FileSystemEntry entry) =>
                    !stops.Contains(entry.ToFullPath())
                    && (!isDrive || (!entry.FileName.StartsWith('.') && !NotMedia.Contains(entry.FileName.ToString()) && !IsLink(ref entry))),
            };
            foreach (var file in files) found.Add(file);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>A link to another folder would list its videos twice. OneDrive's folders look similar but aren't links.</summary>
    private static bool IsLink(ref FileSystemEntry entry) =>
        entry.Attributes.HasFlag(FileAttributes.ReparsePoint) && entry.ToFileSystemInfo().LinkTarget is not null;

    public static Library FromFiles(string folder, IEnumerable<string> files, FolderKind kind = FolderKind.Mixed) => Build(Read(folder, files, kind));

    private static List<Video> Read(string folder, IEnumerable<string> files, FolderKind kind) =>
        [.. files
            .Where(file => Extensions.Contains(Path.GetExtension(file)) && !IsSample(file))
            .GroupBy(file => Path.GetDirectoryName(file), StringComparer.OrdinalIgnoreCase)
            .SelectMany(group => group.Select(file => VideoNames.Read(folder, file, aloneInFolder: group.Count() == 1, kind)))];

    private static Library Build(IEnumerable<Video> found)
    {
        var videos = found.ToList();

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
