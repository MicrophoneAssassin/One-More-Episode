using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace OneMoreEpisode.App;

public static class TitleBar
{
    private const int UseImmersiveDarkMode = 20;

    /// <summary>A light or dark title bar to suit the theme, whatever Windows is set to. Older versions of Windows ignore it.</summary>
    public static void Match(Window window, Theme theme)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var dark = theme.IsLight ? 0 : 1;
        _ = DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref dark, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
