using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using OneMoreEpisode.Core;

namespace OneMoreEpisode.App;

public partial class MainWindow : Window
{
    // The variable is for trying the app out without touching real progress.
    private static readonly string DataFolder = Environment.GetEnvironmentVariable("ONEMOREEPISODE_DATA")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OneMoreEpisode");

    private readonly SavedFiles _saved = new(DataFolder);
    private readonly Covers _covers = new(Path.Combine(DataFolder, "covers"), new HttpClient { Timeout = TimeSpan.FromSeconds(20) });
    private CancellationTokenSource _coverWork = new();
    private string? _tmdbKey;
    private string? _subtitleLanguage;

    private Library _library = Library.Empty;
    private Dictionary<string, Progress> _progress = new(StringComparer.OrdinalIgnoreCase);
    private Places _places = Places.Default;
    private readonly Dictionary<string, Subtitles> _subtitles = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource _subtitleWork = new();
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
                _places = _saved.Places;
                _tmdbKey = _saved.TmdbKey;
                _subtitleLanguage = _saved.SubtitleLanguage;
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

    private void MatchTitleBar() => TitleBar.Match(this, (Theme)ThemeList.SelectedItem);

    private bool OnTv => TvTab.IsChecked == true;

    private VideoRow? Selected => (OnTv ? EpisodeList : MovieList).SelectedItem as VideoRow;

    private async Task Scan()
    {
        if (_scanning) return;
        _scanning = true;
        Refresh();
        _library = await Task.Run(() => Library.Scan(_places));
        _scanning = false;
        _subtitles.Clear(); // Someone may have added some.
        if (_library.Missing.Count > 0)
            MessageText.Text = $"Couldn't read {string.Join(" or ", _library.Missing)}. If it's on another drive, plug it in and choose Rescan.";

        ShowLibrary();
    }

    /// <summary>Fills the lists, staying on what was selected, or near it if that's gone.</summary>
    private void ShowLibrary()
    {
        var (show, showIndex) = ((ShowList.SelectedItem as ShowRow)?.Name, ShowList.SelectedIndex);
        var (movie, movieIndex) = ((MovieList.SelectedItem as VideoRow)?.Video.Path, MovieList.SelectedIndex);
        var movies = _library.Movies.Select(Row).ToList();
        MovieList.ItemsSource = movies;
        MovieList.SelectedItem = movies.Find(row => row.Video.Path == movie) ?? Near(movies, movieIndex);
        var shows = _library.Shows.Select(s => new ShowRow(s)).ToList();
        ShowList.ItemsSource = shows;
        ShowList.SelectedItem = shows.Find(row => row.Name == show) ?? Near(shows, showIndex);

        if (_library.Shows.Count == 0 && _library.Movies.Count > 0) MoviesTab.IsChecked = true;
        else if (_library.Movies.Count == 0 && _library.Shows.Count > 0) TvTab.IsChecked = true;
        Refresh();
        FocusList();
        _ = LoadCovers(movies, shows);
        _ = LoadSubtitles();

        static T? Near<T>(List<T> rows, int index) where T : class => rows.Count == 0 ? null : rows[Math.Clamp(index, 0, rows.Count - 1)];
    }

    /// <summary>Shows the covers already on this PC, then downloads the rest if there's a key.</summary>
    private async Task LoadCovers(List<VideoRow> movies, List<ShowRow> shows)
    {
        _coverWork.Cancel();
        _coverWork = new();
        var cancel = _coverWork.Token;
        var key = _tmdbKey;

        var perFolder = movies.CountBy(row => Path.GetDirectoryName(row.Video.Path)!, StringComparer.OrdinalIgnoreCase).ToDictionary(StringComparer.OrdinalIgnoreCase);
        // Big enough to stay sharp on a high-resolution screen.
        var scale = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
        var all = movies.Select(row => (Row: (CoverRow)row, Subject: CoverSubject.For((Movie)row.Video), Width: 150,
                Own: (Func<string?>)(() => OwnCovers.For((Movie)row.Video, perFolder[Path.GetDirectoryName(row.Video.Path)!] == 1))))
            .Concat(shows.Select(row => (Row: (CoverRow)row, Subject: CoverSubject.For(row.Show), Width: 46, Own: (Func<string?>)(() => OwnCovers.For(row.Show)))))
            .ToList();

        bool TryShow(CoverRow row, string? file, int width)
        {
            if (file is null || CoverRow.Load(file, (int)(width * scale)) is not { } cover) return false;
            Dispatcher.BeginInvoke(() => row.SetCover(cover));
            return true;
        }

        try
        {
            await Task.Run(async () =>
            {
                _covers.DeleteOld();
                var missing = all.Where(c => !cancel.IsCancellationRequested
                    && !TryShow(c.Row, c.Own(), c.Width) && !TryShow(c.Row, _covers.Saved(c.Subject), c.Width)).ToList();
                if (key is null) return;
                // The same film can be there twice. Ask once.
                await Parallel.ForEachAsync(missing.GroupBy(c => c.Subject), new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancel }, async (same, stop) =>
                {
                    var file = await _covers.Download(same.Key, key, stop);
                    foreach (var c in same) TryShow(c.Row, file, c.Width);
                });
            }, cancel);
        }
        catch (Exception) when (cancel.IsCancellationRequested)
        {
            // A newer scan has taken over.
        }
        catch (BadKeyException)
        {
            MessageText.Text = "TMDB didn't accept your key, so there are no new covers. Check it in Settings.";
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            MessageText.Text = "Couldn't get covers from TMDB. Check your connection, then choose Rescan.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageText.Text = $"Couldn't save covers: {e.Message}";
        }
    }

    /// <summary>Looks into each video for subtitles, marking the rows as it goes.</summary>
    private async Task LoadSubtitles()
    {
        _subtitleWork.Cancel();
        _subtitleWork = new();
        var cancel = _subtitleWork.Token;
        var videos = _library.Shows.SelectMany(s => s.Episodes).Concat<Video>(_library.Movies)
            .Select(v => v.Path).Where(path => !_subtitles.ContainsKey(path)).ToList();

        // In batches, so a big library doesn't keep the window busy.
        foreach (var batch in videos.Chunk(32))
        {
            var found = await Task.Run(() => batch.AsParallel().WithDegreeOfParallelism(4).Select(path => (Path: path, Subtitles: Subtitles.For(path))).ToList());
            if (cancel.IsCancellationRequested) return; // A newer scan has taken over.
            foreach (var (path, subtitles) in found) _subtitles[path] = subtitles;
            foreach (var row in EpisodeList.Items.OfType<VideoRow>().Concat(MovieList.Items.OfType<VideoRow>()))
                if (row.SubtitleText == "" && _subtitles.TryGetValue(row.Video.Path, out var subtitles)) row.SetSubtitles(subtitles, _subtitleLanguage);
            Refresh();
        }
    }

    private VideoRow Row(Video video)
    {
        var row = new VideoRow(video, _progress.GetValueOrDefault(video.Path));
        if (_subtitles.TryGetValue(video.Path, out var subtitles)) row.SetSubtitles(subtitles, _subtitleLanguage);
        return row;
    }

    /// <summary>Shows the current tab, and what the selected video and Play button say.</summary>
    private void Refresh()
    {
        var count = OnTv ? _library.Shows.Count : _library.Movies.Count;
        EmptyText.Text = count > 0 ? ""
            : _scanning ? (_places.AutoFind ? "Looking for videos on all your drives..." : "Looking for videos...")
            : _places.IsNowhere ? "Choose Settings to say where your movies and shows are."
            : $"No {(OnTv ? "TV episodes" : "movies")} found.";
        TvPage.Visibility = OnTv && count > 0 ? Visibility.Visible : Visibility.Collapsed;
        MovieList.Visibility = !OnTv && count > 0 ? Visibility.Visible : Visibility.Collapsed;

        SettingsButton.IsEnabled = RescanButton.IsEnabled = !_scanning;
        RescanButton.Content = _scanning ? "Scanning..." : "_Rescan";

        SelectedText.Text = _playing is not null ? $"Playing in VLC: {_playing.FullName}" : Selected?.FullName ?? "";
        SubtitleText.Text = (_playing ?? Selected)?.SubtitleText ?? "";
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
            var subtitles = _subtitleLanguage is null ? [] : VlcPlayer.SubtitleArguments(await Task.Run(() => Subtitles.For(path)), _subtitleLanguage);
            var reached = await new VlcPlayer(vlc).Play(path, row.FullName, row.Progress?.ResumeAt ?? 0, subtitles, now =>
            {
                var progress = now.After(_progress.GetValueOrDefault(path));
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
        // Someone may have downloaded subtitles while it played.
        if (!_closeAfterPlaying)
        {
            var now = _subtitles[path] = await Task.Run(() => Subtitles.For(path));
            RowFor(path)?.SetSubtitles(now, _subtitleLanguage);
        }
        _playing = null;

        if (_closeAfterPlaying)
        {
            Close();
            return;
        }

        // Ready for one more episode, if they're still on the one that just finished.
        if (OnTv && Selected?.Video.Path == path && ShowList.SelectedItem is ShowRow { Show: var show } && Selected.Progress is { IsAtEnd: true })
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
        if (ShowList.SelectedItem is not ShowRow { Show: var show })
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

    /// <summary>Offers to ignore the folder a movie, episode or show is in, or one further up.</summary>
    private void List_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var list = (ListBox)sender;
        var videos = (ItemsControl.ContainerFromElement(list, (DependencyObject)e.OriginalSource) as ListBoxItem)?.Content switch
        {
            VideoRow row => [row.Video.Path],
            ShowRow row => row.Show.Episodes.Select(episode => episode.Path),
            _ => [],
        };
        var folders = _scanning ? [] : _places.FoldersToIgnore(videos);
        if (folders.Count == 0)
        {
            e.Handled = true; // Nothing to offer, so no menu.
            return;
        }

        list.ContextMenu.Items.Clear();
        foreach (var folder in folders)
        {
            var item = new MenuItem { Header = $"Ignore media from {folder}".Replace("_", "__") }; // One underscore would be a shortcut key.
            item.Click += (_, _) => Ignore(folder);
            list.ContextMenu.Items.Add(item);
        }
    }

    private void Ignore(string folder)
    {
        _places = _places.Ignoring(folder);
        try
        {
            _saved.Places = _places;
            MessageText.Text = $"Ignoring {folder}. To change that, see Folders to skip in Settings.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageText.Text = $"Couldn't remember to ignore that folder next time: {error.Message}";
        }

        // Hand the covers on, so they don't all blink.
        var movieCovers = MovieList.Items.OfType<VideoRow>().ToDictionary(row => row.Video.Path, row => row.Cover);
        var showCovers = ShowList.Items.OfType<ShowRow>().ToDictionary(row => row.Name, row => row.Cover);
        _library = _library.Without(_places);
        ShowLibrary();
        foreach (var row in MovieList.Items.OfType<VideoRow>())
            if (movieCovers.GetValueOrDefault(row.Video.Path) is { } cover) row.SetCover(cover);
        foreach (var row in ShowList.Items.OfType<ShowRow>())
            if (showCovers.GetValueOrDefault(row.Name) is { } cover) row.SetCover(cover);
    }

    private async void Play_Click(object sender, RoutedEventArgs e) => await Play();

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) Refresh();
    }

    private async void Rescan_Click(object sender, RoutedEventArgs e)
    {
        MessageText.Text = "";
        await Scan();
    }

    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        var window = new SettingsWindow(_places, _tmdbKey, _subtitleLanguage) { Owner = this };
        window.SourceInitialized += (_, _) => TitleBar.Match(window, (Theme)ThemeList.SelectedItem);
        if (window.ShowDialog() != true) return;

        _places = window.Places;
        _tmdbKey = window.Key;
        _subtitleLanguage = window.ChosenLanguage;
        MessageText.Text = "";
        try
        {
            _saved.Places = _places;
            _saved.TmdbKey = _tmdbKey;
            _saved.SubtitleLanguage = _subtitleLanguage;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageText.Text = $"Couldn't remember your settings for next time: {error.Message}";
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
