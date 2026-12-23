using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;
using OneMoreEpisode.Core;

namespace OneMoreEpisode.App;

public partial class MainWindow : Window
{
    // The variable is for trying the app out without touching real progress.
    private readonly SavedFiles _saved = new(Environment.GetEnvironmentVariable("ONEMOREEPISODE_DATA")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OneMoreEpisode"));

    private Library _library = Library.Empty;
    private Dictionary<string, Progress> _progress = new(StringComparer.OrdinalIgnoreCase);
    private string? _folder; // null means every drive
    private string? _problem;
    private bool _scanning;
    private VideoRow? _playing;
    private bool _closeAfterPlaying;

    public MainWindow()
    {
        InitializeComponent();
        ThemeList.ItemsSource = Theme.All;
        ThemeList.SelectedItem = SavedTheme();
        Loaded += async (_, _) =>
        {
            try
            {
                _folder = _saved.LibraryFolder;
                _progress = new(_saved.LoadProgress(), StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                MessageText.Text = $"Couldn't read your saved progress: {e.Message}";
            }
            await Scan();
        };
    }

    /// <summary>The saved theme, in place before the window appears.</summary>
    private Theme SavedTheme()
    {
        try
        {
            return Theme.Named(_saved.Theme);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Theme.Named(null); // Loading the progress will say what's wrong.
        }
    }

    private void ThemeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeList.SelectedItem is not Theme theme) return;
        theme.Apply();
        MatchTitleBar();
        if (!IsLoaded) return;
        try
        {
            _saved.Theme = theme.Name;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageText.Text = $"Couldn't remember that theme for next time: {error.Message}";
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        MatchTitleBar();
    }

    /// <summary>A light or dark title bar to suit the theme, whatever Windows is set to. Older versions of Windows ignore it.</summary>
    private void MatchTitleBar()
    {
        var window = new WindowInteropHelper(this).Handle;
        if (window == IntPtr.Zero) return;
        var dark = ThemeList.SelectedItem is Theme { IsLight: true } ? 0 : 1;
        _ = DwmSetWindowAttribute(window, UseImmersiveDarkMode, ref dark, sizeof(int));
    }

    private const int UseImmersiveDarkMode = 20;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private bool OnTv => TvTab.IsChecked == true;

    private VideoRow? Selected => (OnTv ? EpisodeList : MovieList).SelectedItem as VideoRow;

    private async Task Scan()
    {
        if (_scanning) return;
        _scanning = true;
        _problem = null;
        Refresh();
        try
        {
            _library = await Task.Run(() => _folder is { } folder ? Library.Scan(folder) : Library.ScanDrives(Library.LocalDrives()));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _library = Library.Empty;
            _problem = e is DirectoryNotFoundException
                ? $"Can't find {_folder}.\nIf it's on another drive, plug it in and choose Rescan."
                : $"Couldn't read {_folder}.\n{e.Message}";
        }
        _scanning = false;

        var show = (ShowList.SelectedItem as Show)?.Name;
        var movie = (MovieList.SelectedItem as VideoRow)?.Video.Path;
        var movies = _library.Movies.Select(Row).ToList();
        MovieList.ItemsSource = movies;
        MovieList.SelectedItem = movies.Find(row => row.Video.Path == movie) ?? movies.FirstOrDefault();
        ShowList.ItemsSource = _library.Shows;
        ShowList.SelectedItem = _library.Shows.FirstOrDefault(s => s.Name == show) ?? _library.Shows.FirstOrDefault();

        if (_library.Shows.Count == 0 && _library.Movies.Count > 0) MoviesTab.IsChecked = true;
        else if (_library.Movies.Count == 0 && _library.Shows.Count > 0) TvTab.IsChecked = true;
        Refresh();
        FocusList();
    }

    private VideoRow Row(Video video) => new(video, _progress.GetValueOrDefault(video.Path));

    /// <summary>Shows the current tab, and what the selected video and Play button say.</summary>
    private void Refresh()
    {
        var count = OnTv ? _library.Shows.Count : _library.Movies.Count;
        EmptyText.Text = _scanning && count == 0 ? (_folder is null ? "Looking for videos on all your drives..." : "Looking for videos...")
            : _problem ?? (count > 0 ? "" : $"No {(OnTv ? "TV episodes" : "movies")} found {(_folder is null ? "on your drives" : "in this folder")}.");
        TvPage.Visibility = OnTv && count > 0 ? Visibility.Visible : Visibility.Collapsed;
        MovieList.Visibility = !OnTv && count > 0 ? Visibility.Visible : Visibility.Collapsed;

        FolderButton.IsEnabled = DrivesButton.IsEnabled = RescanButton.IsEnabled = !_scanning;
        RescanButton.Content = _scanning ? "Scanning..." : "_Rescan";
        DrivesButton.Visibility = _folder is null ? Visibility.Collapsed : Visibility.Visible;
        FolderButton.ToolTip = _folder;

        SelectedText.Text = _playing is not null ? $"Playing in VLC: {_playing.FullName}" : Selected?.FullName ?? "";
        PlayButton.Content = _playing is not null ? "Playing" : Selected?.PlayText ?? "Play";
        PlayButton.IsEnabled = _playing is null && Selected is not null;
    }

    private async Task Play()
    {
        if (_playing is not null || Selected is not { } row) return;
        MessageText.Text = "";
        if (VlcLocation.Find() is not { } vlc)
        {
            MessageText.Text = "VLC isn't installed. Get it from videolan.org, then try again.";
            return;
        }
        if (!File.Exists(row.Video.Path))
        {
            MessageText.Text = "That file isn't there any more. Choose Rescan to update the list.";
            return;
        }

        _playing = row;
        Refresh();
        var path = row.Video.Path;
        try
        {
            var reached = await new VlcPlayer(vlc).Play(path, row.Progress?.ResumeAt ?? 0, progress =>
            {
                _progress[path] = progress;
                RowFor(path)?.Update(progress);
                try
                {
                    _saved.SaveProgress(path, progress);
                    MessageText.Text = "";
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    MessageText.Text = $"Couldn't save your place: {e.Message}";
                }
            });
            if (reached is null) MessageText.Text = "VLC closed before the video played, so your place didn't change.";
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            MessageText.Text = $"Couldn't start VLC: {e.Message}";
        }
        _playing = null;

        if (_closeAfterPlaying)
        {
            Close();
            return;
        }

        // Ready for one more episode, if they're still on the one that just finished.
        if (OnTv && Selected?.Video.Path == path && ShowList.SelectedItem is Show show && Selected.Progress is { IsWatched: true })
            SelectEpisode(show.Episodes[Math.Min(show.Episodes.ToList().FindIndex(e => e.Path == path) + 1, show.Episodes.Count - 1)]);
        Refresh();
        FocusList();
    }

    private VideoRow? RowFor(string path) =>
        EpisodeList.Items.OfType<VideoRow>().Concat(MovieList.Items.OfType<VideoRow>()).FirstOrDefault(row => row.Video.Path == path);

    private void SelectEpisode(Episode episode)
    {
        EpisodeList.SelectedItem = EpisodeList.Items.OfType<VideoRow>().FirstOrDefault(row => row.Video.Path == episode.Path);
        if (EpisodeList.SelectedItem is { } item) EpisodeList.ScrollIntoView(item);
    }

    /// <summary>Puts the keyboard on the selected row, so arrows and Enter work straight away.</summary>
    private void FocusList() => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
    {
        var list = OnTv ? EpisodeList : MovieList;
        if (list.SelectedItem is not { } item) return;
        list.ScrollIntoView(item);
        list.UpdateLayout();
        (list.ItemContainerGenerator.ContainerFromItem(item) as ListBoxItem)?.Focus();
    });

    private void ShowList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ShowList.SelectedItem is not Show show)
        {
            EpisodeList.ItemsSource = null;
            return;
        }
        var rows = new ListCollectionView(show.Episodes.Select(Row).ToList());
        rows.GroupDescriptions.Add(new PropertyGroupDescription(nameof(VideoRow.Season)));
        EpisodeList.ItemsSource = rows;
        SelectEpisode(show.UpNext(_progress));
    }

    private void ShowList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Enter) return;
        e.Handled = true;
        FocusList();
    }

    private void Video_SelectionChanged(object sender, SelectionChangedEventArgs e) => Refresh();

    private async void Video_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Enter) return;
        e.Handled = true;
        await Play();
    }

    private async void Video_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Only on a row: not the scroll bar or a season's heading.
        if (ItemsControl.ContainerFromElement((ListBox)sender, (DependencyObject)e.OriginalSource) is ListBoxItem) await Play();
    }

    private async void Play_Click(object sender, RoutedEventArgs e) => await Play();

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) Refresh();
    }

    private async void Rescan_Click(object sender, RoutedEventArgs e) => await Scan();

    private async void ChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose the folder your movies and shows are in" };
        if (Directory.Exists(_folder)) dialog.InitialDirectory = _folder;
        if (dialog.ShowDialog(this) != true) return;

        await ScanIn(dialog.FolderName);
    }

    private async void AllDrives_Click(object sender, RoutedEventArgs e) => await ScanIn(null);

    /// <param name="folder">Null for every drive.</param>
    private async Task ScanIn(string? folder)
    {
        _folder = folder;
        try
        {
            _saved.LibraryFolder = folder;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageText.Text = $"Couldn't remember where to look for next time: {error.Message}";
        }
        await Scan();
    }

    /// <summary>Closing the window mid-video hides it instead, so the place is still saved. The app ends when VLC closes.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_playing is null) return;
        e.Cancel = true;
        _closeAfterPlaying = true;
        Hide();
    }
}
