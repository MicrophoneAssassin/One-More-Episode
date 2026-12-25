using OneMoreEpisode.Core;

namespace OneMoreEpisode.App;

/// <summary>A movie or episode as the lists show it.</summary>
public sealed class VideoRow(Video video, Progress? progress) : CoverRow
{
    public Video Video { get; } = video;

    public Progress? Progress { get; private set; } = progress;

    public string Name => Video switch
    {
        Episode { Title: "" } e => $"Episode {Numbers(e)}",
        Episode { Season: 0, Number: 0 } => Video.Title, // an extra with no number
        Episode e => $"{Numbers(e)}. {e.Title}",
        _ => Video.Title,
    };

    public string Detail => Video is Movie { Year: { } year } ? year.ToString() : "";

    public string Season => Video is not Episode e ? "" : e.Season == 0 ? "Specials" : $"Season {e.Season}";

    /// <summary>What's playing, for the bar at the bottom and for VLC.</summary>
    public string FullName => Video switch
    {
        Episode e => $"{e.Show} · {Season} · {Name}",
        Movie { Year: { } year } => $"{Video.Title} ({year})",
        _ => Video.Title,
    };

    public string Status => Progress switch
    {
        null => "",
        { IsWatched: true } => "Watched",
        var p => $"{Progress.Clock(p.Length - p.Position)} left",
    };

    /// <summary>What subtitles it has, in words. Empty until it's been looked into.</summary>
    public string SubtitleText { get; private set; } = "";

    /// <summary>Whether it has full subtitles in the chosen language, or ones that don't say what language they're in.</summary>
    public bool HasSubtitles { get; private set; }

    public void SetSubtitles(Subtitles subtitles, string? language)
    {
        SubtitleText = subtitles.Summary;
        HasSubtitles = subtitles.Best(language) is not null;
        Changed();
    }

    public double Fraction => Progress?.Fraction ?? 0;

    public bool IsStarted => Progress is { IsWatched: false };

    public string PlayText => Progress is { ResumeAt: > 0 } p ? $"Resume at {Progress.Clock(p.ResumeAt)}" : "Play";

    public void Update(Progress progress)
    {
        Progress = progress;
        Changed();
    }

    /// <summary>What a screen reader says.</summary>
    public override string ToString() => string.Join(", ", new[] { Name, Detail, HasSubtitles ? "Subtitles" : "", Status }.Where(s => s.Length > 0));

    private static string Numbers(Episode e) => e.LastNumber > e.Number ? $"{e.Number}-{e.LastNumber}" : $"{e.Number}";
}
