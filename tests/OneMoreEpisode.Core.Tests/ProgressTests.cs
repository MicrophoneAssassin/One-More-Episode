using OneMoreEpisode.Core;

namespace OneMoreEpisode.Core.Tests;

public sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("OneMoreEpisodeTests").FullName;
    public void Dispose() => Directory.Delete(Path, recursive: true);
}

public class ProgressTests
{
    [Theory]
    [InlineData(600, false, 600)]
    [InlineData(949, false, 949)]
    [InlineData(950, true, 0)]
    public void StartsOverOnceWatched(int position, bool watched, int resumeAt)
    {
        var progress = new Progress(position, 1000);
        Assert.Equal((watched, resumeAt), (progress.IsWatched, progress.ResumeAt));
    }

    [Fact]
    public void PlayingAgainKeepsItWatched()
    {
        var again = new Progress(5, 1000).After(new Progress(950, 1000));
        Assert.Equal((true, false, 5), (again.IsWatched, again.IsAtEnd, again.ResumeAt));
        Assert.True(new Progress(6, 1000).After(again).IsWatched);

        Assert.False(new Progress(5, 1000).After(new Progress(949, 1000)).IsWatched);
        Assert.False(new Progress(5, 1000).After(null).IsWatched);
    }

    [Fact]
    public void WatchedComesBackAfterSaving()
    {
        using var temp = new TempFolder();
        // From before replays were remembered.
        File.WriteAllText(Path.Combine(temp.Path, "progress.json"), """{ "D:\\A.mkv": { "Position": 96, "Length": 100 } }""");
        var saved = new SavedFiles(temp.Path);
        var old = saved.LoadProgress()[@"D:\A.mkv"];
        Assert.True(old.IsWatched);

        saved.SaveProgress(@"D:\A.mkv", new Progress(5, 100).After(old));
        Assert.True(saved.LoadProgress()[@"D:\A.mkv"].IsWatched);
    }

    [Theory]
    [InlineData(12, "0:12")]
    [InlineData(3599, "59:59")]
    [InlineData(3725, "1:02:05")]
    public void Clock(int seconds, string expected) => Assert.Equal(expected, Progress.Clock(seconds));

    [Fact]
    public void ComesBackAfterSaving()
    {
        using var temp = new TempFolder();
        var folder = Path.Combine(temp.Path, "new");
        var saved = new SavedFiles(folder);
        Assert.Equal(Places.Default, saved.Places);
        Assert.Empty(saved.LoadProgress());

        saved.Places = new([@"D:\Médía", @"E:\TV"], [@"D:\Films"], [@"D:\Camping"], AutoFind: true);
        saved.SaveProgress(@"D:\A.mkv", new Progress(5, 100));
        new SavedFiles(folder).SaveProgress(@"D:\B.mkv", new Progress(6, 100)); // a second window
        saved.SaveProgress(@"d:\a.mkv", new Progress(7, 100));

        var again = new SavedFiles(folder);
        Assert.Equal([@"D:\Médía", @"E:\TV"], again.Places.Tv);
        Assert.Equal([@"D:\Films"], again.Places.Movies);
        Assert.Equal([@"D:\Camping"], again.Places.Skip);
        Assert.True(again.Places.AutoFind);
        Assert.Equal(2, again.LoadProgress().Count);
        Assert.Equal(new Progress(7, 100), again.LoadProgress()[@"D:\A.mkv"]);
        Assert.Equal(new Progress(6, 100), again.LoadProgress()[@"D:\B.mkv"]);
    }

    [Fact]
    public void ChangingOneSettingKeepsTheOther()
    {
        using var temp = new TempFolder();
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), """{ "LibraryFolder": "D:\\TV" }"""); // from before themes
        var saved = new SavedFiles(temp.Path);
        Assert.Null(saved.Theme);

        saved.Theme = "Arcade";
        // One folder held both kinds then, and it still does.
        Assert.Equal([@"D:\TV"], saved.Places.Tv);
        Assert.Equal([@"D:\TV"], saved.Places.Movies);
        Assert.False(saved.Places.AutoFind);

        saved.Places = Places.Default;
        Assert.Equal("Arcade", saved.Theme);
        Assert.True(saved.Places.AutoFind);
        Assert.Empty(saved.Places.Tv);
    }

    [Fact]
    public void KeepsACopyOfACorruptFile()
    {
        using var temp = new TempFolder();
        var file = Path.Combine(temp.Path, "progress.json");
        File.WriteAllText(file, "{ nope");
        Assert.Empty(new SavedFiles(temp.Path).LoadProgress());
        Assert.Equal("{ nope", File.ReadAllText(file + ".bad"));
    }
}

public class VlcPlayerTests
{
    [Fact]
    public void TitleIsShownAsWritten()
    {
        var arguments = VlcPlayer.TitleArguments("100% $t");
        Assert.Contains("--input-title-format=100% $$t", arguments);
        Assert.Contains("--marq-marquee=100%% $t", arguments);
    }
}

public class VlcStatusTests
{
    private static string Json(string state = "playing", string file = "a.mkv", int time = 12) =>
        $$"""{"state":"{{state}}","time":{{time}},"length":120,"information":{"category":{"meta":{"filename":"{{file}}"} } } }""";

    [Fact]
    public void ReadsPlayingAndPaused()
    {
        Assert.Equal(new Progress(12, 120), VlcStatus.Read(Json(), "a.mkv"));
        Assert.Equal(new Progress(12, 120), VlcStatus.Read(Json("paused"), "a.mkv"));
    }

    [Fact]
    public void IgnoresAnythingElse()
    {
        Assert.Null(VlcStatus.Read(Json("stopped"), "a.mkv"));
        Assert.Null(VlcStatus.Read(Json(file: "other.mkv"), "a.mkv"));
        Assert.Null(VlcStatus.Read(Json(time: 0), "a.mkv"));
        Assert.Null(VlcStatus.Read("""{"state":"playing","time":-1,"length":-1,"information":[]}""", "a.mkv"));
        Assert.Null(VlcStatus.Read("<html>", "a.mkv"));
        Assert.Null(VlcStatus.Read("[]", "a.mkv"));
    }
}
