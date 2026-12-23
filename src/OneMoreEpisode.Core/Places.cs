using System.Text.Json.Serialization;

namespace OneMoreEpisode.Core;

/// <summary>Where to look for videos.</summary>
/// <param name="Tv">Folders of shows. One that's also in <paramref name="Movies"/> holds both, told apart by their names.</param>
/// <param name="Movies">Folders of movies.</param>
/// <param name="Skip">Folders to leave out. A chosen folder inside one of these is still used.</param>
/// <param name="AutoFind">Look through every local drive as well.</param>
public sealed record Places(IReadOnlyList<string> Tv, IReadOnlyList<string> Movies, IReadOnlyList<string> Skip, bool AutoFind)
{
    /// <summary>What you get until you choose: everything on every drive.</summary>
    public static readonly Places Default = new([], [], [], AutoFind: true);

    [JsonIgnore]
    public bool IsNowhere => !AutoFind && Tv.Count == 0 && Movies.Count == 0;

    /// <summary>These places with one more folder to skip. If it was a chosen folder, it no longer is.</summary>
    public Places Ignoring(string folder) => this with
    {
        Tv = [.. Tv.Where(f => !IsSame(f, folder))],
        Movies = [.. Movies.Where(f => !IsSame(f, folder))],
        Skip = [.. Skip.Where(f => !IsSame(f, folder)), folder],
    };

    /// <summary>
    /// The folders that could be ignored to be rid of these videos, nearest first. Ones that hold all of them if there are any,
    /// otherwise the folder each is in. Stops at a chosen folder, since ignoring anything around it wouldn't hide what's inside.
    /// </summary>
    public IReadOnlyList<string> FoldersToIgnore(IEnumerable<string> videos)
    {
        var around = videos.Select(FoldersAround).ToList();
        if (around.Count == 0) return [];
        var shared = around.Skip(1).Aggregate(around[0], (all, next) => [.. all.Intersect(next, StringComparer.OrdinalIgnoreCase)]);
        return shared.Count > 0 ? shared : [.. around.Select(folders => folders[0]).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private List<string> FoldersAround(string video)
    {
        var folder = Path.GetDirectoryName(video)!;
        List<string> found = [folder];
        // A whole drive is only offered for a video that isn't in any folder.
        while (!IsChosen(folder) && Path.GetDirectoryName(folder) is { } parent && Path.GetDirectoryName(parent) is not null)
            found.Add(folder = parent);
        return found;
    }

    /// <summary>True if a scan would leave this video out because of <see cref="Skip"/>. The nearest listed folder decides.</summary>
    public bool Skips(string video)
    {
        for (var folder = Path.GetDirectoryName(video); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (Skip.Any(f => IsSame(f, folder))) return true;
            if (IsChosen(folder)) return false;
        }
        return false;
    }

    private bool IsChosen(string folder) => Tv.Concat(Movies).Any(f => IsSame(f, folder));

    private static bool IsSame(string one, string other) =>
        Path.TrimEndingDirectorySeparator(one).Equals(Path.TrimEndingDirectorySeparator(other), StringComparison.OrdinalIgnoreCase);
}

/// <summary>What a folder was chosen for.</summary>
[Flags]
public enum FolderKind { Tv = 1, Movies = 2, Mixed = Tv | Movies }
