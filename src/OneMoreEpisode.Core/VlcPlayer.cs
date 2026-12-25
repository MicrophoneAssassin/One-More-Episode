using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace OneMoreEpisode.Core;

/// <summary>Plays a video in a VLC window of its own and reports how far it gets.</summary>
/// <param name="vlc">Full path of vlc.exe.</param>
public sealed class VlcPlayer(string vlc)
{
    /// <summary>
    /// Starts VLC and waits until it closes. VLC reports its position through its web interface,
    /// which only this PC can reach, on a new port and password each time.
    /// </summary>
    /// <param name="title">The name VLC shows, instead of the file's own.</param>
    /// <param name="startAt">Seconds to start from.</param>
    /// <param name="subtitles">From <see cref="SubtitleArguments"/>.</param>
    /// <param name="report">Called about once a second while the video plays, whenever the position changes.</param>
    /// <returns>The last position, or null if the video never played.</returns>
    public async Task<Progress?> Play(string video, string title, int startAt, IEnumerable<string> subtitles, Action<Progress> report)
    {
        var port = FreePort();
        var password = RandomNumberGenerator.GetHexString(32);

        var start = new ProcessStartInfo(vlc) { UseShellExecute = false };
        foreach (var argument in (string[])[
            "--no-one-instance", // always our own VLC, not one that's already open
            "--extraintf=http", "--http-host=127.0.0.1", $"--http-port={port}", $"--http-password={password}",
            "--qt-continue=0", // this app does the resuming, so VLC shouldn't ask
            "--fullscreen", "--play-and-exit",
            .. TitleArguments(title), .. subtitles,
            video, $":start-time={startAt}"])
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("VLC didn't start.");
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(":" + password)));

        Progress? last = null;
        var closed = process.WaitForExitAsync();
        while (!closed.IsCompleted)
        {
            try
            {
                var json = await client.GetStringAsync($"http://127.0.0.1:{port}/requests/status.json");
                if (VlcStatus.Read(json, Path.GetFileName(video)) is { } now && now != last) report(last = now);
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                // Still starting up, or just closed.
            }
            await Task.WhenAny(closed, Task.Delay(1000));
        }
        return last;
    }

    /// <summary>
    /// Shows the title in the window's title bar, and over the video for the first few seconds.
    /// VLC's own title is turned off because it prefers the one saved inside the file, which is often junk.
    /// </summary>
    public static string[] TitleArguments(string title) =>
    [
        // VLC fills in codes in both: $ ones in the title bar, % ones over the video. Doubled means the character itself.
        $"--input-title-format={title.Replace("$", "$$")}",
        "--no-video-title-show",
        "--sub-source=marq", $"--marq-marquee={title.Replace("%", "%%")}",
        "--marq-timeout=5000", "--marq-position=4", "--marq-y=16", // 5 seconds, top centre, clear of subtitles
    ];

    /// <summary>Turns on subtitles in this language, if the video has them. With no language, VLC decides.</summary>
    public static string[] SubtitleArguments(Subtitles subtitles, string? language)
    {
        if (language is null) return [];
        // Left to itself, VLC takes the first track in the language, even one that's only for foreign lines, and ignores unlabelled ones.
        // It also takes one inside the video over a separate file.
        return subtitles.Best(language) switch
        {
            { Track: { } track } => [$"--sub-language={language}", $"--sub-track={track}"],
            // On its own, so its place is known: straight after the ones inside.
            { File: { } file } => [$"--sub-language={language}", "--no-sub-autodetect-file", $"--sub-file={file}",
                .. subtitles.IsSure ? [$"--sub-track={subtitles.All.Count(s => s.Track is not null)}"] : Array.Empty<string>()],
            _ => [$"--sub-language={language}"],
        };
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
