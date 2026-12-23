using OneMoreEpisode.Core;

namespace OneMoreEpisode.Core.Tests;

public class LibraryTests
{
    private static Library From(params string[] files) => Library.FromFiles(@"D:\Media", files.Select(f => Path.Combine(@"D:\Media", f)));

    [Fact]
    public void SortsMoviesWithNumbersInOrder() =>
        Assert.Equal(["alien", "Rocky 2", "Rocky 10"], From("Rocky 10.mkv", "Rocky 2.mkv", "alien.mkv").Movies.Select(m => m.Title));

    [Fact]
    public void GroupsEpisodesInWatchingOrderWithSpecialsLast()
    {
        var show = Assert.Single(From("Show S00E01.mkv", "Show S02E01.mkv", "show S01E10.mkv", "Show S01E02.mkv").Shows);
        Assert.Equal([(1, 2), (1, 10), (2, 1), (0, 1)], show.Episodes.Select(e => (e.Season, e.Number)));
    }

    [Fact]
    public void IgnoresOtherFilesAndSamples()
    {
        var library = From("Film.mkv", "Film.srt", "cover.jpg", "Sample.mkv", "film-sample.mkv", "Free Sample.mkv");
        Assert.Equal(["Film", "Free Sample"], library.Movies.Select(m => m.Title));
    }

    [Fact]
    public void UpNextFollowsTheFurthestEpisodeStarted()
    {
        var show = Assert.Single(From("Show S01E01.mkv", "Show S01E02.mkv", "Show S01E03.mkv").Shows);
        int Next(params (int Index, int Position)[] seen) =>
            show.UpNext(seen.ToDictionary(s => show.Episodes[s.Index].Path, s => new Progress(s.Position, 100))).Number;

        Assert.Equal(1, Next());
        Assert.Equal(1, Next((0, 50)));
        Assert.Equal(2, Next((0, 99)));
        Assert.Equal(3, Next((0, 10), (1, 99)));
        Assert.Equal(3, Next((2, 99)));
    }

    [Fact]
    public void ScansSubfoldersOnDisk()
    {
        using var temp = new TempFolder();
        var season = Directory.CreateDirectory(Path.Combine(temp.Path, "Show", "Season 1")).FullName;
        File.WriteAllText(Path.Combine(season, "01.mkv"), "");
        File.WriteAllText(Path.Combine(temp.Path, "Film (1999).MP4"), "");
        var library = Library.Scan(temp.Path);
        Assert.Equal("Film", Assert.Single(library.Movies).Title);
        Assert.Equal("Show", Assert.Single(library.Shows).Name);
    }

    [Fact]
    public void AMissingFolderIsAnErrorNotAnEmptyLibrary() =>
        Assert.Throws<DirectoryNotFoundException>(() => Library.Scan(@"C:\no\such\folder"));
}
