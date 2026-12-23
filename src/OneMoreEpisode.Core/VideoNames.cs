using System.Text.RegularExpressions;

namespace OneMoreEpisode.Core;

/// <summary>Works out a movie or episode from its folder and file names.</summary>
public static partial class VideoNames
{
    public const string UnknownShow = "Unknown show";

    private static readonly char[] Edges = [' ', '-', '.', '_', ','];

    /// <param name="root">The library folder.</param>
    /// <param name="path">A video somewhere under it.</param>
    /// <param name="aloneInFolder">True if no other video shares its folder, so the folder's name is about this file.</param>
    /// <param name="kind">What the library folder is for. Its videos are all taken as that, whatever they're called.</param>
    public static Video Read(string root, string path, bool aloneInFolder = false, FolderKind kind = FolderKind.Mixed)
    {
        // The library folder comes first, for when someone picks a single show's folder.
        var folders = new List<string> { Path.GetFileName(Path.TrimEndingDirectorySeparator(root)) };
        var relative = Path.GetDirectoryName(Path.GetRelativePath(root, path)) ?? "";
        folders.AddRange(relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries));

        var stem = Path.GetFileNameWithoutExtension(path).Replace('_', ' ');
        return kind switch
        {
            FolderKind.Tv => ReadEpisode(path, stem, folders) ?? ReadExtra(path, stem, folders),
            FolderKind.Movies => ReadMovie(path, stem, folders, aloneInFolder),
            _ => ReadEpisode(path, stem, folders) ?? (Video)ReadMovie(path, stem, folders, aloneInFolder),
        };
    }

    /// <summary>Something in a TV folder with no episode number goes with its show's specials, as number 0.</summary>
    private static Episode ReadExtra(string path, string stem, List<string> folders)
    {
        // "TV\Show\Extras\Bloopers.mkv", or "Show\Extras\Bloopers.mkv" when the library folder is the show's own.
        var folder = folders[0];
        if (folders.Count > 1 && !ExtrasFolder().IsMatch(folders[1]))
        {
            var season = SeasonFolder().Match(folders[1].Replace('_', ' '));
            if (!season.Success) folder = folders[1];
            else if (Clean(season.Groups["show"].Value) is { Length: > 0 } named) folder = named;
        }
        var show = IsGeneric(folder) ? "" : Clean(folder);
        var title = Clean(stem);
        return new Episode(path, title.Length > 0 ? title : stem, show.Length > 0 ? WithYear(show) : UnknownShow, 0, 0, 0);
    }

    private static Episode? ReadEpisode(string path, string stem, List<string> folders)
    {
        var parent = SeasonFolder().Match(folders[^1].Replace('_', ' '));
        var isSpecials = folders[^1].Equals("Specials", StringComparison.OrdinalIgnoreCase);
        var inSeason = parent.Success || isSpecials;

        var match = SeasonAndEpisode().Match(stem);
        if (!match.Success) match = SeasonByEpisode().Match(stem);

        int season;
        if (match.Success)
        {
            season = int.Parse(match.Groups["season"].Value);
        }
        else
        {
            // "Season 1\02 - Name.mkv": the season is only in the folder.
            if (!inSeason) return null;
            match = LeadingNumber().Match(stem);
            if (!match.Success) return null;
            season = isSpecials ? 0 : int.Parse(parent.Groups["season"].Value);
        }

        var number = int.Parse(match.Groups["episode"].Value);
        var last = match.Groups["last"] is { Success: true } group ? int.Parse(group.Value) : number;

        // A show's folder is the same for all its episodes, so it's a better name than each file's own.
        var inFolder = !inSeason ? ""
            : parent.Success && Clean(parent.Groups["show"].Value) is { Length: > 0 } named ? named
            : folders.Count > 1 && !IsGeneric(folders[^2]) ? Clean(folders[^2])
            : "";
        var inFile = Clean(stem[..match.Index], stem);
        var show = inFolder.Length > 0 ? inFolder
            : inFile.Length > 0 ? inFile
            : !inSeason && !IsGeneric(folders[^1]) ? Clean(folders[^1])
            : "";

        var title = Clean(stem[(match.Index + match.Length)..], stem);
        return new Episode(path, title, show.Length > 0 ? WithYear(show) : UnknownShow, season, number, Math.Max(number, last));
    }

    private static Movie ReadMovie(string path, string stem, List<string> folders, bool aloneInFolder)
    {
        var (title, year) = TitleAndYear(stem);

        // "Inception (2010)\movie.mkv": the folder knows more than the file.
        if (year is null && aloneInFolder && folders.Count > 1)
        {
            var folder = TitleAndYear(folders[^1].Replace('_', ' '));
            if (folder.Year is not null) (title, year) = folder;
        }
        return new Movie(path, title, year);
    }

    private static (string Title, int? Year) TitleAndYear(string text)
    {
        // The last year is the release: "Blade Runner 2049 (2017)", "2001 A Space Odyssey 1968".
        var year = Year().Matches(text).LastOrDefault(m =>
            int.Parse(m.Groups["year"].Value) <= DateTime.Today.Year + 1 && Clean(text[..m.Index], text).Length > 0);
        var title = Clean(year is null ? text : text[..year.Index], text);
        return (title.Length > 0 ? title : text, year is null ? null : int.Parse(year.Groups["year"].Value));
    }

    /// <summary>"Doctor Who 2005" and "Doctor Who (2005)" are the same show.</summary>
    private static string WithYear(string show)
    {
        var (title, year) = TitleAndYear(show);
        return year is null ? show : $"{title} ({year})";
    }

    /// <summary>Drops [tags], everything from the first release tag such as 1080p, and dots used as spaces.</summary>
    /// <param name="whole">The full name <paramref name="text"/> was cut from. If it has real spaces, its dots are real too ("Mr. Robot").</param>
    private static string Clean(string text, string? whole = null)
    {
        text = text.Replace('_', ' ');
        if (!(whole ?? text).Contains(' ')) text = text.Replace('.', ' ');
        text = Brackets().Replace(text, " ");
        var tag = ReleaseTag().Match(text);
        if (tag.Success) text = text[..tag.Index];
        return Spaces().Replace(text, " ").Trim(Edges).TrimEnd('(', ' ', '-');
    }

    /// <summary>True for a name such as "TV" or "Downloads", which says nothing about what's in it.</summary>
    internal static bool IsGeneric(string folder) => GenericFolder().IsMatch(folder);

    /// <summary>True for "Season 1" or "Extras", but not "Show Name Season 1".</summary>
    internal static bool IsInsideShow(string folder) => ExtrasFolder().IsMatch(folder)
        || (SeasonFolder().Match(folder.Replace('_', ' ')) is { Success: true } match && Clean(match.Groups["show"].Value).Length == 0);

    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // S01E02, s1.e2, S01E02E03, S01E02-E03, S01E02-03
    [GeneratedRegex(@"(?<![a-z0-9])s(?<season>\d{1,2})[ .-]*e(?<episode>\d{1,3})(?:(?:-?e|-)(?<last>\d{2,3})(?![\dpi]))?(?!\d)", Options)]
    private static partial Regex SeasonAndEpisode();

    // 1x02, but not 1920x1080
    [GeneratedRegex(@"(?<![a-z0-9])(?<season>\d{1,2})x(?<episode>\d{2,3})(?![a-z0-9])", Options)]
    private static partial Regex SeasonByEpisode();

    // 02 - Name, E02, Episode 2
    [GeneratedRegex(@"^(?:episode|ep|e)?[ .-]*(?<episode>\d{1,3})(?=$|[ .-])", Options)]
    private static partial Regex LeadingNumber();

    // Season 1, S01, Show Name Season 1, Show.Name.S01.1080p
    [GeneratedRegex(@"^(?<show>.*?)[ .-]*(?<![a-z0-9])(?:season|series|s)[ .-]*(?<season>\d{1,2})(?![a-z0-9])", Options)]
    private static partial Regex SeasonFolder();

    [GeneratedRegex(@"(?<!\d)[(\[]?(?<year>(?:19|20)\d{2})[)\]]?(?![\dpix])", Options)]
    private static partial Regex Year();

    [GeneratedRegex(@"(?<![a-z0-9])(?:2160p|1080[pi]|720p|576p|480p|4k|uhd|blu-?ray|b[rd]rip|dvd-?rip|web-?rip|web-?dl|hdtv|hdr10|remux|[xh][ .]?26[45]|hevc|xvid|divx)(?![a-z0-9])", Options)]
    private static partial Regex ReleaseTag();

    [GeneratedRegex(@"\[[^\]]*\]")]
    private static partial Regex Brackets();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^(?:specials?|extras?|bonus|featurettes|deleted scenes|behind the scenes)$", Options)]
    private static partial Regex ExtrasFolder();

    [GeneratedRegex(@"^(?:tv|tv[ ._-]?(?:shows?|series)|shows|series|videos?|media|downloads?)$", Options)]
    private static partial Regex GenericFolder();
}
