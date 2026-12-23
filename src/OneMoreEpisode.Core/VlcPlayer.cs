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
    /// <param name="startAt">Seconds to start from.</param>
    /// <param name="report">Called about once a second while the video plays, whenever the position changes.</param>
    /// <returns>The last position, or null if the video never played.</returns>
    public async Task<Progress?> Play(string video, int startAt, Action<Progress> report)
    {
        var port = FreePort();
        var password = RandomNumberGenerator.GetHexString(32);

        var start = new ProcessStartInfo(vlc) { UseShellExecute = false };
        foreach (var argument in (string[])[
            "--no-one-instance", // always our own VLC, not one that's already open
            "--extraintf=http", "--http-host=127.0.0.1", $"--http-port={port}", $"--http-password={password}",
            "--qt-continue=0", // this app does the resuming, so VLC shouldn't ask
            "--fullscreen", "--play-and-exit",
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

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
