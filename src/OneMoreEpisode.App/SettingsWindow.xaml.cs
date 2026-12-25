using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using Microsoft.Win32;
using OneMoreEpisode.Core;

namespace OneMoreEpisode.App;

/// <summary>Where to look for videos, the subtitle language, and the key for downloading covers. Nothing changes unless it's saved.</summary>
public partial class SettingsWindow : Window
{
    private readonly ObservableCollection<string> _tv;
    private readonly ObservableCollection<string> _movies;
    private readonly ObservableCollection<string> _skip;

    public SettingsWindow(Places places, string? tmdbKey, string? subtitleLanguage)
    {
        InitializeComponent();
        TmdbKey.Password = tmdbKey ?? "";
        List<Language> languages = [new("", "Let VLC decide"), .. Core.Language.Common];
        SubtitleLanguage.ItemsSource = languages;
        SubtitleLanguage.SelectedItem = languages.Find(l => l.Code == subtitleLanguage) ?? languages[0];
        AutoFind.IsChecked = places.AutoFind;
        TvFolders.ItemsSource = _tv = [.. places.Tv];
        MovieFolders.ItemsSource = _movies = [.. places.Movies];
        SkipFolders.ItemsSource = _skip = [.. places.Skip];
    }

    public Places Places => new([.. _tv], [.. _movies], [.. _skip], AutoFind.IsChecked == true);

    /// <summary>Null if the box is empty.</summary>
    public string? Key => TmdbKey.Password.Trim() is { Length: > 0 } key ? key : null;

    /// <summary>Null to let VLC decide.</summary>
    public string? ChosenLanguage => SubtitleLanguage.SelectedItem is Language { Code: { Length: > 0 } code } ? code : null;

    private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e) =>
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var (list, title) = sender == AddTv ? (_tv, "Choose TV folders")
            : sender == AddMovies ? (_movies, "Choose movie folders")
            : (_skip, "Choose folders to skip");
        var dialog = new OpenFolderDialog { Title = title, Multiselect = true };
        if (dialog.ShowDialog(this) != true) return;

        foreach (var folder in dialog.FolderNames)
        {
            // Skipping a folder and choosing it can't both be meant, so the newest wins.
            foreach (var other in list == _skip ? new[] { _tv, _movies } : [_skip]) Remove(other, folder);
            Remove(list, folder);
            list.Add(folder);
        }
    }

    private static void Remove(ObservableCollection<string> list, string folder)
    {
        if (list.FirstOrDefault(f => f.Equals(folder, StringComparison.OrdinalIgnoreCase)) is { } found) list.Remove(found);
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        if (ItemsControl.ItemsControlFromItemContainer(button.TemplatedParent as DependencyObject)?.ItemsSource is ObservableCollection<string> list)
            list.Remove((string)button.DataContext);
    }

    private void Save_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
