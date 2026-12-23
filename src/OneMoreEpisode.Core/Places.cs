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
}

/// <summary>What a folder was chosen for.</summary>
[Flags]
public enum FolderKind { Tv = 1, Movies = 2, Mixed = Tv | Movies }
