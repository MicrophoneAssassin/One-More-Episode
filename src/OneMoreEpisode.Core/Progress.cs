using System.Text.Json.Serialization;

namespace OneMoreEpisode.Core;

/// <summary>How far into a video someone got, in seconds.</summary>
/// <param name="WatchedBefore">True if it was watched to the end some earlier time.</param>
public sealed record Progress(int Position, int Length, bool WatchedBefore = false)
{
    /// <summary>Past this fraction only the credits are left.</summary>
    private const double WatchedAt = 0.95;

    [JsonIgnore]
    public bool IsAtEnd => Position >= Length * WatchedAt;

    /// <summary>Watched to the end, this time or before. Playing it again doesn't undo that.</summary>
    [JsonIgnore]
    public bool IsWatched => WatchedBefore || IsAtEnd;

    /// <summary>Where to start next time: the beginning again once it's reached the end.</summary>
    [JsonIgnore]
    public int ResumeAt => IsAtEnd ? 0 : Position;

    [JsonIgnore]
    public double Fraction => IsWatched ? 1 : Length > 0 ? (double)Position / Length : 0;

    /// <summary>This position, still counted as watched if <paramref name="earlier"/> was.</summary>
    public Progress After(Progress? earlier) => this with { WatchedBefore = WatchedBefore || earlier is { IsWatched: true } };

    public static string Clock(int seconds) => TimeSpan.FromSeconds(seconds).ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss");
}
