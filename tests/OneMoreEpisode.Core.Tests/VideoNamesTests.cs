using OneMoreEpisode.Core;

namespace OneMoreEpisode.Core.Tests;

public class VideoNamesTests
{
    private static Video Read(string path, string root = @"D:\Media", bool alone = false) => VideoNames.Read(root, Path.Combine(root, path), alone);

    [Theory]
    [InlineData(@"Severance.S01E02.Half.Loop.1080p.WEB-DL.x265-GRP.mkv", "Severance", 1, 2, "Half Loop")]
    [InlineData(@"TV\Severance\Season 1\Severance - S01E02 - Half Loop.mkv", "Severance", 1, 2, "Half Loop")]
    [InlineData(@"TV\Severance\Season 01\02 - Half Loop.mkv", "Severance", 1, 2, "Half Loop")]
    [InlineData(@"TV\Severance\Season 1\Episode 2.mkv", "Severance", 1, 2, "")]
    [InlineData(@"Severance.S01.1080p.BluRay\02.mkv", "Severance", 1, 2, "")]
    [InlineData(@"Severance Season 1\E02 Half Loop.mkv", "Severance", 1, 2, "Half Loop")]
    [InlineData(@"Severance\S01E02.mkv", "Severance", 1, 2, "")]
    [InlineData(@"TV Shows\Season 1\Severance 1x02 Half Loop.avi", "Severance", 1, 2, "Half Loop")]
    [InlineData(@"severance_s01e02_half_loop_720p.mp4", "severance", 1, 2, "half loop")]
    [InlineData(@"Mr. Robot\Season 1\Mr. Robot - S01E01 - eps1.0_hellofriend.mov.mkv", "Mr. Robot", 1, 1, "eps1.0 hellofriend.mov")]
    [InlineData(@"Doctor.Who.2005.S01E01.Rose.mkv", "Doctor Who (2005)", 1, 1, "Rose")]
    [InlineData(@"Doctor Who (2005)\Season 1\S01E01 Rose.mkv", "Doctor Who (2005)", 1, 1, "Rose")]
    [InlineData(@"24\Season 1\24 - S01E03 - 2-00 A.M.-3-00 A.M..mkv", "24", 1, 3, "2-00 A.M.-3-00 A.M")]
    [InlineData(@"Sherlock\Specials\01 - Many Happy Returns.mkv", "Sherlock", 0, 1, "Many Happy Returns")]
    [InlineData(@"[Group] Show Name - S02E10 [1080p].mkv", "Show Name", 2, 10, "")]
    public void Episodes(string path, string show, int season, int number, string title)
    {
        var episode = Assert.IsType<Episode>(Read(path));
        Assert.Equal((show, season, number, title), (episode.Show, episode.Season, episode.Number, episode.Title));
        Assert.Equal(number, episode.LastNumber);
    }

    [Theory]
    [InlineData("Show S01E01E02 Pilot.mkv")]
    [InlineData("Show S01E01-E02 Pilot.mkv")]
    [InlineData("Show S01E01-02 Pilot.mkv")]
    public void TwoEpisodesInOneFile(string path)
    {
        var episode = Assert.IsType<Episode>(Read(path));
        Assert.Equal((1, 2, "Pilot"), (episode.Number, episode.LastNumber, episode.Title));
    }

    [Fact]
    public void AShowsOwnFolderCanBeTheLibrary()
    {
        Assert.Equal("Severance", Assert.IsType<Episode>(Read(@"Season 1\02.mkv", @"D:\Severance")).Show);
        Assert.Equal("Severance", Assert.IsType<Episode>(Read(@"02.mkv", @"D:\Severance Season 1")).Show);
    }

    [Theory]
    [InlineData("Inception (2010).mkv", "Inception", 2010)]
    [InlineData("Inception.2010.1080p.BluRay.x264-GRP.mkv", "Inception", 2010)]
    [InlineData("The_Matrix_1999_720p.mp4", "The Matrix", 1999)]
    [InlineData("Blade Runner 2049 (2017) [4K].mkv", "Blade Runner 2049", 2017)]
    [InlineData("Blade Runner 2049.mkv", "Blade Runner 2049", null)]
    [InlineData("2001 A Space Odyssey 1968.mkv", "2001 A Space Odyssey", 1968)]
    [InlineData("1917.mkv", "1917", null)]
    [InlineData("1917.2019.mkv", "1917", 2019)]
    [InlineData("Se7en.mkv", "Se7en", null)]
    [InlineData("Clip.1920x1080.mkv", "Clip 1920x1080", null)]
    [InlineData("Apollo 13 1080p.mkv", "Apollo 13", null)]
    [InlineData("1080p.mkv", "1080p", null)]
    [InlineData("2026-12-19 22-16-29.mp4", "2026-12-19 22-16-29", null)]
    [InlineData(@"Series 7 The Contenders (2001)\Series 7 The Contenders.mkv", "Series 7 The Contenders", null)]
    public void Movies(string path, string title, int? year)
    {
        var movie = Assert.IsType<Movie>(Read(path));
        Assert.Equal((title, year), (movie.Title, movie.Year));
    }

    [Fact]
    public void AMovieAloneInItsFolderCanUseTheFoldersName()
    {
        var movie = Assert.IsType<Movie>(Read(@"Inception (2010)\movie.mkv", alone: true));
        Assert.Equal(("Inception", 2010), (movie.Title, movie.Year));
        Assert.Equal("part 1", Read(@"Trilogy (2010)\part 1.mkv").Title);
    }
}
