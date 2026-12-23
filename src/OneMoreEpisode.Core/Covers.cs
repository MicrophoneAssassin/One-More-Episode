using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OneMoreEpisode.Core;

/// <summary>What to look for on TMDB. This is all that's ever sent there: never a file's path.</summary>
public sealed partial record CoverSubject(bool IsTv, string Title, int? Year)
{
    public static CoverSubject For(Movie movie) => new(false, movie.Title, movie.Year);

    public static CoverSubject For(Show show) => WithYear().Match(show.Name) is { Success: true } match
        ? new(true, match.Groups["title"].Value, int.Parse(match.Groups["year"].Value))
        : new(true, show.Name, null);

    /// <summary>A movie file with no year is most likely a home video, so it's left alone.</summary>
    public bool CanLookUp => IsTv ? Title != VideoNames.UnknownShow : Year is not null;

    [GeneratedRegex(@"^(?<title>.+) \((?<year>\d{4})\)$")]
    private static partial Regex WithYear();
}

/// <summary>TMDB said no to the key.</summary>
public sealed class BadKeyException : Exception;

/// <summary>Downloads covers from TMDB and keeps them in the app's own folder.</summary>
public sealed partial class Covers(string folder, HttpClient http)
{
    /// <summary>TMDB doesn't allow keeping anything longer than 6 months.</summary>
    private static readonly TimeSpan KeepFor = TimeSpan.FromDays(175);

    /// <summary>How long before asking again about something TMDB had no cover for.</summary>
    private static readonly TimeSpan AskAgainAfter = TimeSpan.FromDays(30);

    /// <summary>Deletes covers that are too old to keep. They're downloaded again when next needed.</summary>
    public void DeleteOld()
    {
        if (!Directory.Exists(folder)) return;
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
            if (DateTime.UtcNow - file.LastWriteTimeUtc > (file.Extension == ".none" ? AskAgainAfter : KeepFor))
                file.Delete();
    }

    /// <summary>The cover's file, or null if it hasn't been downloaded.</summary>
    public string? Saved(CoverSubject subject) => FileFor(subject, ".jpg") is var file && File.Exists(file) ? file : null;

    /// <summary>Finds and saves a cover.</summary>
    /// <param name="key">Either of the two TMDB gives out: the short API key or the long read access token.</param>
    /// <returns>Its file, or null if TMDB has none.</returns>
    /// <exception cref="BadKeyException" />
    /// <exception cref="HttpRequestException">TMDB couldn't be reached.</exception>
    public async Task<string?> Download(CoverSubject subject, string key, CancellationToken cancel = default)
    {
        if (!subject.CanLookUp || File.Exists(FileFor(subject, ".none"))) return null;

        var poster = await Search(subject, key, cancel);
        // Someone's folder can have a different year from TMDB's.
        if (poster is null && subject is { IsTv: true, Year: not null }) poster = await Search(subject with { Year = null }, key, cancel);

        Directory.CreateDirectory(folder);
        if (poster is null)
        {
            await File.WriteAllTextAsync(FileFor(subject, ".none"), "", cancel);
            return null;
        }

        using var response = await Get(() => new(HttpMethod.Get, "https://image.tmdb.org/t/p/w342" + poster), cancel);
        var file = FileFor(subject, ".jpg");
        // Write beside it, then swap, so a crash halfway can't leave half a picture.
        var temp = $"{file}.{Guid.NewGuid():N}.tmp";
        await File.WriteAllBytesAsync(temp, await response.Content.ReadAsByteArrayAsync(cancel), cancel);
        File.Move(temp, file, overwrite: true);
        return file;
    }

    private async Task<string?> Search(CoverSubject subject, string key, CancellationToken cancel)
    {
        var url = $"https://api.themoviedb.org/3/search/{(subject.IsTv ? "tv" : "movie")}?query={Uri.EscapeDataString(subject.Title)}";
        if (subject.Year is { } year) url += $"&{(subject.IsTv ? "first_air_date_year" : "year")}={year}";

        key = key.Trim();
        var isShortKey = ShortKey().IsMatch(key);
        if (isShortKey) url += $"&api_key={key}";
        using var response = await Get(() =>
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (!isShortKey)
            {
                // Something pasted by mistake might not even be allowed in a header.
                if (!AuthenticationHeaderValue.TryParse($"Bearer {key}", out var token)) throw new BadKeyException();
                request.Headers.Authorization = token;
            }
            return request;
        }, cancel);

        try
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
            var results = json.RootElement.GetProperty("results").EnumerateArray()
                .Select(r => (Title: Text(r, subject.IsTv ? "name" : "title"), Poster: Text(r, "poster_path")))
                .Where(r => r.Poster is not null && PosterPath().IsMatch(r.Poster))
                .ToList();
            // TMDB puts the most popular first, which isn't always the one with this exact name.
            return (results.Find(r => Letters(r.Title) == Letters(subject.Title)) is { Poster: { } exact } ? exact : null)
                ?? results.FirstOrDefault().Poster;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new HttpRequestException("TMDB sent something unexpected.", e);
        }
    }

    private async Task<HttpResponseMessage> Get(Func<HttpRequestMessage> request, CancellationToken cancel)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var message = request();
            var response = await http.SendAsync(message, cancel);
            if (response.IsSuccessStatusCode) return response;

            var (status, wait) = (response.StatusCode, response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2));
            response.Dispose();
            if (status == HttpStatusCode.Unauthorized) throw new BadKeyException();
            if (status != HttpStatusCode.TooManyRequests || attempt == 3) throw new HttpRequestException($"TMDB answered {(int)status}.");
            await Task.Delay(wait < TimeSpan.FromSeconds(30) ? wait : TimeSpan.FromSeconds(30), cancel);
        }
    }

    private string FileFor(CoverSubject subject, string extension)
    {
        var name = $"{(subject.IsTv ? "tv" : "movie")}|{subject.Title.ToLowerInvariant()}|{subject.Year}";
        return Path.Combine(folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..32] + extension);
    }

    private static string? Text(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>File names can't hold a colon or question mark, so punctuation doesn't count.</summary>
    private static string Letters(string? title) => string.Concat((title ?? "").Where(char.IsLetterOrDigit)).ToLowerInvariant();

    [GeneratedRegex("^[0-9a-fA-F]{32}$")]
    private static partial Regex ShortKey();

    [GeneratedRegex(@"^/[\w-]+\.(?:jpg|jpeg|png|webp)$")]
    private static partial Regex PosterPath();
}

/// <summary>Finds cover pictures that are already next to the videos.</summary>
public static class OwnCovers
{
    /// <param name="aloneInFolder">True if no other movie shares its folder, so a "poster.jpg" there is for this one.</param>
    public static string? For(Movie movie, bool aloneInFolder)
    {
        var folder = Path.GetDirectoryName(movie.Path)!;
        var stem = Path.GetFileNameWithoutExtension(movie.Path);
        return Find(folder, [$"{stem}-poster", stem]) ?? (aloneInFolder ? InFolder(folder) : null);
    }

    public static string? For(Show show)
    {
        foreach (var folder in show.Episodes.Select(e => Path.GetDirectoryName(e.Path)!).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            // "Show\poster.jpg" is for the whole show, so it comes before "Show\Season 1\poster.jpg".
            if (VideoNames.IsInsideShow(Path.GetFileName(folder)) && Path.GetDirectoryName(folder) is { } parent && InFolder(parent) is { } cover) return cover;
            // A folder of several shows says nothing about this one.
            if (!VideoNames.IsGeneric(Path.GetFileName(folder)) && InFolder(folder) is { } own) return own;
        }
        return null;
    }

    private static string? InFolder(string folder) => Find(folder, ["poster", "cover", "folder"]);

    private static string? Find(string folder, string[] names) =>
        names.SelectMany(name => new[] { ".jpg", ".jpeg", ".png" }.Select(extension => Path.Combine(folder, name + extension))).FirstOrDefault(File.Exists);
}
