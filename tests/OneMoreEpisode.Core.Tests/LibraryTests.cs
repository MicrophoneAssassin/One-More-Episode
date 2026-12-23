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
        var library = Library.Scan(Folders(both: [temp.Path]));
        Assert.Equal("Film", Assert.Single(library.Movies).Title);
        Assert.Equal("Show", Assert.Single(library.Shows).Name);
    }

    private static Places Folders(string[]? tv = null, string[]? movies = null, string[]? both = null, string[]? skip = null, bool autoFind = false) =>
        new([.. tv ?? [], .. both ?? []], [.. movies ?? [], .. both ?? []], skip ?? [], autoFind);

    private static void Add(TempFolder temp, params string[] files)
    {
        foreach (var file in files)
        {
            var path = Path.Combine(temp.Path, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "");
        }
    }

    [Fact]
    public void AMissingFolderIsReportedAndTheRestStillShow()
    {
        using var temp = new TempFolder();
        Add(temp, "Film.mkv");
        var library = Library.Scan(Folders(movies: [@"C:\no\such\folder", temp.Path]));
        Assert.Equal("Film", Assert.Single(library.Movies).Title);
        Assert.Equal([@"C:\no\such\folder"], library.Missing);
    }

    [Fact]
    public void AFolderDecidesWhetherItsVideosAreTvOrMovies()
    {
        using var temp = new TempFolder();
        Add(temp, @"A\Night Shift\Bloopers.mkv", @"A\Night Shift\S01E01.mkv", @"B\Odd Film 1x02.mkv");
        var library = Library.Scan(Folders(tv: [Path.Combine(temp.Path, "A")], movies: [Path.Combine(temp.Path, "B")]));
        Assert.Equal("Odd Film 1x02", Assert.Single(library.Movies).Title);
        var show = Assert.Single(library.Shows);
        Assert.Equal("Night Shift", show.Name);
        Assert.Equal(["", "Bloopers"], show.Episodes.Select(e => e.Title));
    }

    [Fact]
    public void AChosenFolderInsideAnotherIsListedOnceAndDecides()
    {
        using var temp = new TempFolder();
        Add(temp, @"Films\Show S01E01.mkv", "Show S01E02.mkv");
        var library = Library.Scan(Folders(tv: [temp.Path], movies: [Path.Combine(temp.Path, "films") + @"\"]));
        Assert.Single(library.Movies);
        Assert.Equal(2, Assert.Single(Assert.Single(library.Shows).Episodes).Number);
    }

    [Fact]
    public void SkipsFoldersButNotAChosenOneInside()
    {
        using var temp = new TempFolder();
        Add(temp, "Film.mkv", @"Camping\clip.mkv", @"Camping\Good\Trip.mkv", @"Camping2\Other.mkv");
        var camping = Path.Combine(temp.Path, "Camping");
        string[] Titles(Places places) => [.. Library.Scan(places, [temp.Path], smallest: 0).Movies.Select(m => m.Title)];

        Assert.Equal(["Film", "Other"], Titles(Folders(skip: [camping], autoFind: true)));
        Assert.Equal(["Film", "Other", "Trip"], Titles(Folders(movies: [Path.Combine(camping, "Good")], skip: [camping], autoFind: true)));
        Assert.Equal(["Film", "Other"], Titles(Folders(movies: [temp.Path], skip: [camping])));
        Assert.Empty(Titles(Folders(movies: [camping], skip: [camping])));
    }

    [Fact]
    public void IgnoringAFolderMatchesScanningAgain()
    {
        using var temp = new TempFolder();
        Add(temp, "Film.mkv", @"Junk\clip.mkv", @"Junk\Deep\Show S01E01.mkv", @"Junk\Good\Trip.mkv", @"Junk2\Show S01E02.mkv", @"Junk2\Gone S01E01.mkv");
        string In(string folder) => Path.Combine(temp.Path, folder);
        static string[] Paths(Library library) => [.. library.Movies.Select(m => m.Path), .. library.Shows.SelectMany(s => s.Episodes).Select(e => e.Path)];

        var before = Folders(movies: [In(@"Junk\Good")], autoFind: true);
        var library = Library.Scan(before, [temp.Path], smallest: 0);
        foreach (var (folder, left) in new[] { ("Junk", 4), (@"junk\good", 5), ("Junk2", 4) })
        {
            var after = before.Ignoring(In(folder));
            Assert.Equal(left, Paths(library.Without(after)).Length);
            Assert.Equal(Paths(Library.Scan(after, [temp.Path], smallest: 0)), Paths(library.Without(after)));
        }
    }

    [Fact]
    public void IgnoringAChosenFolderStopsChoosingIt()
    {
        var places = Folders(both: [@"D:\Media\", @"D:\Other"], skip: [@"D:\Old"]).Ignoring(@"d:\media");
        Assert.Equal([@"D:\Other"], places.Tv);
        Assert.Equal([@"D:\Other"], places.Movies);
        Assert.Equal([@"D:\Old", @"d:\media"], places.Skip);
    }

    [Fact]
    public void OffersFoldersToIgnoreNearestFirst()
    {
        var places = Folders(tv: [@"D:\Media\TV"], autoFind: true);
        Assert.Equal([@"C:\Users\me\Clips", @"C:\Users\me", @"C:\Users"], places.FoldersToIgnore([@"C:\Users\me\Clips\a.mkv"]));
        Assert.Equal([@"C:\"], places.FoldersToIgnore([@"C:\a.mkv"])); // not in a folder
        Assert.Equal([@"D:\Media\TV\Show", @"D:\Media\TV"], places.FoldersToIgnore([@"D:\Media\TV\Show\S1\1.mkv", @"D:\Media\tv\show\S2\1.mkv"]));
        Assert.Equal([@"C:\Show", @"E:\Show"], places.FoldersToIgnore([@"C:\Show\1.mkv", @"C:\Show\2.mkv", @"E:\Show\3.mkv"]));
        Assert.Empty(places.FoldersToIgnore([]));
    }

    [Fact]
    public void AutoFindOffLeavesDrivesAlone()
    {
        using var temp = new TempFolder();
        Add(temp, "Film.mkv");
        Assert.Empty(Library.Scan(Folders(), [temp.Path], smallest: 0).Movies);
    }

    [Fact]
    public void ScansDrivesTogetherWithoutProgramsGamesOrSmallClips()
    {
        using var one = new TempFolder();
        using var two = new TempFolder();
        void Add(TempFolder drive, string file, int size = 100)
        {
            var path = Path.Combine(drive.Path, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, new byte[size]);
        }
        Add(one, @"TV\Show\Season 1\01.mkv");
        Add(two, @"More\Show\Season 2\01.mkv");
        Add(two, @"Users\me\Film (1999).mp4");
        Add(two, @"Users\me\clip.mp4", size: 99);
        Add(two, @"Users\me\notes.txt");
        Add(one, @"Program Files\App\intro.mp4");
        Add(one, @"SteamLibrary\steamapps\common\Game\cutscene.mp4");
        Add(one, @".cache\thing.mp4");
        Add(one, @"Hidden\thing.mp4");
        File.SetAttributes(Path.Combine(one.Path, "Hidden"), FileAttributes.Hidden);

        var library = Library.Scan(Places.Default, [one.Path, @"C:\no\such\drive", two.Path], smallest: 100);
        Assert.Empty(library.Missing);
        Assert.Equal("Film", Assert.Single(library.Movies).Title);
        Assert.Equal([1, 2], Assert.Single(library.Shows).Episodes.Select(e => e.Season));
    }
}
