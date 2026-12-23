# One More Episode

A sleek, lightweight media center for movie and TV files on your own PC. It tracks what you've watched and where you left off; VLC does the playing.

**Status:** the first version works: it finds the videos on your drives (or in one folder you choose). See your movies and TV episodes, play one in VLC and resume where you left off.

## Run
Needs Windows, [VLC](https://www.videolan.org/vlc/) and a .NET SDK, version 10 or later.

```powershell
dotnet run --project src/OneMoreEpisode.App
dotnet test
```

Arrow keys and Enter, or the mouse. Your videos are never changed: names are cleaned up on screen only. Your folder, theme and progress are saved in `%AppData%\OneMoreEpisode`.

By default it looks through every drive in or plugged into the PC, but not network drives. It leaves out Windows, programs, games, hidden folders and anything under 50 MB. **Choose folder** looks in just one folder, with no size limit.

The round buttons at the top right change the theme: Arcade, Paper Cup, Video Store, Slime or Lights Out.

## Layout
- `src/OneMoreEpisode.Core` - names, scanning, saved progress, talking to VLC (no UI, tested)
- `src/OneMoreEpisode.App` - WPF window
- `tests/OneMoreEpisode.Core.Tests` - xUnit tests
- `quick-test` - the Python script that proved the VLC part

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
