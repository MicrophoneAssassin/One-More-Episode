using System.Text.Json.Serialization;

namespace OneMoreEpisode.Core;

/// <summary>How far into a video someone got, in seconds.</summary>
public sealed record Progress(int Position, int Length)
{
    /// <summary>Past this fraction only the credits are left.</summary>
    private const double WatchedAt = 0.95;

    [JsonIgnore]
    public bool IsWatched => Position >= Length * WatchedAt;

    /// <summary>Where to start next time: the beginning again once it's been watched.</summary>
    [JsonIgnore]
    public int ResumeAt => IsWatched ? 0 : Position;

    [JsonIgnore]
    public double Fraction => IsWatched ? 1 : Length > 0 ? (double)Position / Length : 0;

    public static string Clock(int seconds) => TimeSpan.FromSeconds(seconds).ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss");
}
