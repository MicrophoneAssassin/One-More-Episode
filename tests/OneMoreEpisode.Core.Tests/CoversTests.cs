using System.Net;
using OneMoreEpisode.Core;

namespace OneMoreEpisode.Core.Tests;

public class CoversTests
{
    private const string Token = "long.read-access_token";
    private static readonly CoverSubject Film = new(false, "Film: Two", 1999);

    /// <summary>Stands in for TMDB, so the tests never go online.</summary>
    private sealed class FakeTmdb(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Requests.Add(request);
            return Task.FromResult(answer(request));
        }
    }

    private static HttpResponseMessage Ok(string content) => new(HttpStatusCode.OK) { Content = new StringContent(content) };

    private static FakeTmdb Tmdb(string results) =>
        new(request => Ok(request.RequestUri!.Host == "image.tmdb.org" ? "picture of " + request.RequestUri.AbsolutePath : $$"""{"results":[{{results}}]}"""));

    [Fact]
    public async Task SavesTheCoverWithTheExactName()
    {
        using var temp = new TempFolder();
        var tmdb = Tmdb("""{"title":"Film Two Hundred","poster_path":"/a.jpg"},{"title":"No Poster","poster_path":null},{"title":"Film - Two","poster_path":"/b.jpg"}""");
        var covers = new Covers(temp.Path, new HttpClient(tmdb));
        Assert.Null(covers.Saved(Film));

        var file = await covers.Download(Film, $" {Token}\n");
        Assert.Equal("picture of /t/p/w342/b.jpg", File.ReadAllText(file!));
        Assert.Equal(file, covers.Saved(Film));
        Assert.Equal("https://api.themoviedb.org/3/search/movie?query=Film%3A%20Two&year=1999", tmdb.Requests[0].RequestUri!.AbsoluteUri);
        Assert.Equal($"Bearer {Token}", tmdb.Requests[0].Headers.Authorization!.ToString());
        Assert.Null(tmdb.Requests[1].Headers.Authorization); // the picture needs no key
    }

    [Fact]
    public async Task TakesTheShortKeyToo()
    {
        using var temp = new TempFolder();
        var tmdb = Tmdb("");
        await new Covers(temp.Path, new HttpClient(tmdb)).Download(Film, new string('a', 32));
        Assert.EndsWith("&api_key=" + new string('a', 32), tmdb.Requests[0].RequestUri!.Query);
        Assert.Null(tmdb.Requests[0].Headers.Authorization);
    }

    [Fact]
    public async Task AsksAgainOnlyAfterAWhileWhenThereIsNoCover()
    {
        using var temp = new TempFolder();
        var tmdb = Tmdb("");
        var covers = new Covers(temp.Path, new HttpClient(tmdb));
        Assert.Null(await covers.Download(Film, Token));
        Assert.Null(await covers.Download(Film, Token));
        Assert.Single(tmdb.Requests);

        File.SetLastWriteTimeUtc(Assert.Single(Directory.GetFiles(temp.Path)), DateTime.UtcNow.AddDays(-31));
        covers.DeleteOld();
        await covers.Download(Film, Token);
        Assert.Equal(2, tmdb.Requests.Count);
    }

    [Fact]
    public async Task DeletesCoversBeforeTheyAreSixMonthsOld()
    {
        using var temp = new TempFolder();
        var covers = new Covers(temp.Path, new HttpClient(Tmdb("""{"title":"x","poster_path":"/a.jpg"}""")));
        var file = await covers.Download(Film, Token);
        File.SetLastWriteTimeUtc(file!, DateTime.UtcNow.AddDays(-170));
        covers.DeleteOld();
        Assert.NotNull(covers.Saved(Film));
        File.SetLastWriteTimeUtc(file!, DateTime.UtcNow.AddDays(-180));
        covers.DeleteOld();
        Assert.Null(covers.Saved(Film));
    }

    [Fact]
    public async Task ReportsABadKeyAndRemembersNothing()
    {
        using var temp = new TempFolder();
        var covers = new Covers(temp.Path, new HttpClient(new FakeTmdb(_ => new(HttpStatusCode.Unauthorized))));
        await Assert.ThrowsAsync<BadKeyException>(() => covers.Download(Film, Token));
        await Assert.ThrowsAsync<BadKeyException>(() => covers.Download(Film, "two\nlines"));
        Assert.Empty(Directory.GetFiles(temp.Path));
    }

    [Fact]
    public async Task WaitsWhenToldToSlowDown()
    {
        using var temp = new TempFolder();
        var asked = 0;
        var tmdb = new FakeTmdb(_ =>
        {
            if (asked++ > 0) return Ok("""{"results":[]}""");
            var busy = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            busy.Headers.RetryAfter = new(TimeSpan.Zero);
            return busy;
        });
        Assert.Null(await new Covers(temp.Path, new HttpClient(tmdb)).Download(Film, Token));
        Assert.Equal(2, asked);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("""{"results":{}}""")]
    [InlineData("[]")]
    public async Task AStrangeAnswerIsAnErrorNotACrash(string answer)
    {
        using var temp = new TempFolder();
        await Assert.ThrowsAsync<HttpRequestException>(() => new Covers(temp.Path, new HttpClient(new FakeTmdb(_ => Ok(answer)))).Download(Film, Token));
    }

    [Fact]
    public async Task LooksUpAShowWithoutItsYearIfNeeded()
    {
        using var temp = new TempFolder();
        var tmdb = Tmdb("");
        var show = Assert.Single(Library.FromFiles(@"D:\TV", [@"D:\TV\Doctor Who (2005)\Season 1\01.mkv"]).Shows);
        await new Covers(temp.Path, new HttpClient(tmdb)).Download(CoverSubject.For(show), Token);
        Assert.Equal(["?query=Doctor%20Who&first_air_date_year=2005", "?query=Doctor%20Who"], tmdb.Requests.Select(r => r.RequestUri!.Query));
    }

    [Fact]
    public async Task NeverSendsAMovieWithNoYear()
    {
        using var temp = new TempFolder();
        var tmdb = Tmdb("");
        Assert.Null(await new Covers(temp.Path, new HttpClient(tmdb)).Download(new(false, "Birthday party", null), Token));
        Assert.Empty(tmdb.Requests);
    }

    [Fact]
    public void FindsPicturesNextToTheVideos()
    {
        using var temp = new TempFolder();
        string At(string file)
        {
            var path = Path.Combine(temp.Path, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "");
            return path;
        }
        var shared = new Movie(At(@"Films\A.mkv"), "A", 1999);
        var folderPoster = At(@"Films\poster.jpg");
        Assert.Null(OwnCovers.For(shared, aloneInFolder: false));
        Assert.Equal(folderPoster, OwnCovers.For(shared, aloneInFolder: true));
        var own = At(@"Films\A-poster.png");
        Assert.Equal(own, OwnCovers.For(shared, aloneInFolder: false));

        var show = Assert.Single(Library.FromFiles(temp.Path, [At(@"Night Shift\Season 1\01.mkv")]).Shows);
        Assert.Null(OwnCovers.For(show));
        var season = At(@"Night Shift\Season 1\folder.jpg");
        Assert.Equal(season, OwnCovers.For(show));
        var whole = At(@"Night Shift\poster.jpg");
        Assert.Equal(whole, OwnCovers.For(show));
    }
}
