using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OneMoreEpisode.Core;

namespace OneMoreEpisode.App;

/// <summary>Anything in a list that can have a cover.</summary>
public abstract class CoverRow : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Null until it's loaded, or if there isn't one.</summary>
    public ImageSource? Cover { get; private set; }

    public void SetCover(ImageSource cover)
    {
        Cover = cover;
        Changed();
    }

    protected void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));

    /// <summary>Reads a picture at about the size it's shown, to save memory. Null if it isn't a picture.</summary>
    public static ImageSource? Load(string file, int width)
    {
        try
        {
            using var stream = File.OpenRead(file);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = width;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException
            or ArgumentException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}

public sealed class ShowRow(Show show) : CoverRow
{
    public Show Show { get; } = show;

    public string Name => Show.Name;

    /// <summary>What a screen reader says.</summary>
    public override string ToString() => Name;
}
