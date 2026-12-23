using System.IO;
using Microsoft.Win32;

namespace OneMoreEpisode.App;

public static class VlcLocation
{
    /// <summary>The full path of vlc.exe, or null if VLC isn't installed.</summary>
    public static string? Find()
    {
        string?[] folders =
        [
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\VideoLAN\VLC", "InstallDir", null) as string,
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\VideoLAN\VLC", "InstallDir", null) as string,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VideoLAN", "VLC"),
        ];
        return folders.OfType<string>().Select(folder => Path.Combine(folder, "vlc.exe")).FirstOrDefault(File.Exists);
    }
}
