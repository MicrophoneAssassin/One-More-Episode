using System.Globalization;
using System.IO.Enumeration;

namespace OneMoreEpisode.Core;

/// <summary>The movies and shows found in a folder or on every drive. Only reads names; never opens or changes a video.</summary>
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
    /// Looks through whole drives, leaving out Windows, programs, games, hidden folders and small clips.
    /// A drive that's unplugged partway keeps what was found on it so far.
    /// </summary>
    public static Library ScanDrives(IEnumerable<string> drives, long smallest = SmallestOnADrive) =>
        Build(drives.AsParallel().AsOrdered().SelectMany(drive => Read(drive, FilesOnDrive(drive, smallest))));

    private static List<string> FilesOnDrive(string drive, long smallest)
    {
        // Hidden and system folders, such as AppData and the Recycle Bin, are skipped by default.
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        var found = new List<string>();
        try
        {
            var files = new FileSystemEnumerable<string>(drive, (ref FileSystemEntry entry) => entry.ToFullPath(), options)
            {
                ShouldIncludePredicate = (ref FileSystemEntry entry) =>
                    !entry.IsDirectory && entry.Length >= smallest && Extensions.Contains(Path.GetExtension(entry.FileName).ToString()),
                ShouldRecursePredicate = (ref FileSystemEntry entry) =>
                    !entry.FileName.StartsWith('.') && !NotMedia.Contains(entry.FileName.ToString()) && !IsLink(ref entry),
            };
            foreach (var file in files) found.Add(file);
        }
        catch (IOException)
        {
            // Unplugged, or a bad disk. The other drives still count.
        }
        return found;
    }

    /// <summary>A link to another folder would list its videos twice. OneDrive's folders look similar but aren't links.</summary>
    private static bool IsLink(ref FileSystemEntry entry) =>
        entry.Attributes.HasFlag(FileAttributes.ReparsePoint) && entry.ToFileSystemInfo().LinkTarget is not null;

    public static Library FromFiles(string folder, IEnumerable<string> files) => Build(Read(folder, files));

    private static List<Video> Read(string folder, IEnumerable<string> files) =>
        [.. files
            .Where(file => Extensions.Contains(Path.GetExtension(file)) && !IsSample(file))
            .GroupBy(file => Path.GetDirectoryName(file), StringComparer.OrdinalIgnoreCase)
            .SelectMany(group => group.Select(file => VideoNames.Read(folder, file, aloneInFolder: group.Count() == 1)))];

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
