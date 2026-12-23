namespace OneMoreEpisode.Core;

/// <summary>A video file and the name to show for it. The file itself is never renamed.</summary>
public abstract record Video(string Path, string Title);

public sealed record Movie(string Path, string Title, int? Year) : Video(Path, Title);

/// <param name="LastNumber">The last episode in a file that holds more than one, otherwise the same as <paramref name="Number"/>.</param>
public sealed record Episode(string Path, string Title, string Show, int Season, int Number, int LastNumber) : Video(Path, Title);
