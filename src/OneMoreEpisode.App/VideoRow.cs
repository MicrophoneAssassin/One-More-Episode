using System.ComponentModel;
using OneMoreEpisode.Core;

namespace OneMoreEpisode.App;

/// <summary>A movie or episode as the lists show it.</summary>
public sealed class VideoRow(Video video, Progress? progress) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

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

    /// <summary>What's playing, for the bar at the bottom.</summary>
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

    public double Fraction => Progress?.Fraction ?? 0;

    public bool IsStarted => Progress is { IsWatched: false };

    public string PlayText => Progress is { ResumeAt: > 0 } p ? $"Resume at {Progress.Clock(p.ResumeAt)}" : "Play";

    public void Update(Progress progress)
    {
        Progress = progress;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    /// <summary>What a screen reader says.</summary>
    public override string ToString() => string.Join(", ", new[] { Name, Detail, Status }.Where(s => s.Length > 0));

    private static string Numbers(Episode e) => e.LastNumber > e.Number ? $"{e.Number}-{e.LastNumber}" : $"{e.Number}";
}
