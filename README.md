# One More Episode

A sleek, lightweight media center for movie and TV files on your own PC. It tracks what you've watched and where you left off; VLC does the playing.

**Status:** the first version works: it finds the videos on your drives (or in folders you choose). See your movies and TV episodes, play one in VLC and resume where you left off.

## Gallery
<p align="center">
  <img src="docs/screenshots/movies.png" alt="The Movies page: a grid of covers, one part-watched and one watched" width="640">
</p>

<p align="center">
  <a href="GALLERY.md">See TV, settings and all five themes in the gallery</a>
</p>

## Run
Needs Windows, [VLC](https://www.videolan.org/vlc/) and a .NET SDK, version 10 or later.

```powershell
dotnet run --project src/OneMoreEpisode.App
dotnet test
```

Arrow keys and Enter, or the mouse. Your videos are never changed: names are cleaned up on screen only, here and in VLC. Your folders, theme and progress are saved in `%AppData%\OneMoreEpisode`.

By default it looks through every drive in or plugged into the PC, but not network drives. It leaves out Windows, programs, games, hidden folders and anything under 50 MB.

**Settings** is where you change that:
- Add TV folders and movie folders. Everything in them is listed as that kind, with no size limit. Add a folder to both if it holds both.
- Add folders to skip. You can also right-click a movie, show or episode and choose **Ignore media from** its folder, or one further up.
- Turn off finding videos on all drives, to use only the folders you added.

### Subtitles
Choose a language in **Settings** and VLC turns those subtitles on by itself. If a video's subtitles don't say what language they're in, it uses them anyway. A separate subtitle file, such as one downloaded with VLsub, is used before the ones inside the video.

**CC** marks the videos that have them. Select a video to see which languages it has. That covers subtitles stored inside MKV, WebM, MP4, M4V and MOV files, and separate files such as `Film.en.srt` next to the video or in a `Subs` folder. It can't see subtitles that are part of the picture, or look inside other kinds of file, such as AVI.

### Cover art
A `poster.jpg` next to a video is used if there is one. To download the rest from [TMDB](https://www.themoviedb.org), get a free key from your [TMDB account settings](https://www.themoviedb.org/settings/api) and paste it into **Settings**. Either the API key or the read access token works. It's saved in `settings.json` in the folder above, not encrypted.

Only show names, and the names and years of movies that have a year, are sent to TMDB. Covers are kept in that same folder for up to 6 months, then downloaded again, because TMDB doesn't allow keeping them longer.

This application uses TMDB and the TMDB APIs but is not endorsed, certified, or otherwise approved by TMDB.

The round buttons at the top right change the theme: Arcade, Paper Cup, Video Store, Slime or Lights Out.

## Layout
- `src/OneMoreEpisode.Core` - names, scanning, saved progress, talking to VLC (no UI, tested)
- `src/OneMoreEpisode.App` - WPF window
- `tests/OneMoreEpisode.Core.Tests` - xUnit tests
- `quick-test` - the Python script that proved the VLC part
- `tools/make-icon.ps1` - draws the app icon

## The problem
Plex and Kodi are way too overcomplicated for playing local movie and TV files.

## The goal
Do the simple stuff right.

Nice to have:
- Looks good on a TV (run from a PC)
- Shows cover art for movies and shows
- Cleans up season and episode names, worked out from folder and file names

## First milestone (built)
Point it at a folder, list movies and TV episodes, play one in VLC, and resume where you left off.

Plan and open questions: [docs/PLAN.md](docs/PLAN.md).

## Trello
Idea card: https://trello.com/c/CDp1Ub7m (AI Cookery board)
