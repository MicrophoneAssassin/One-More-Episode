# Plan

## 1. Quick test (works, 2026-12-22)
A small script that starts VLC on a file, reads the playback position while it plays, saves it, and resumes from there.

Done when: close VLC partway through a video, run the script again, and it picks up within a few seconds of where it stopped.

Result: works with VLC on Windows, tested on a generated 2-minute video. It resumed at the saved second both after closing VLC and after killing it. Script: `quick-test/play.py`.

How: VLC's built-in web interface, on this PC only with a random port and password per run, reports the position once a second. `:start-time` resumes. Past 95% counts as finished and starts over next time.

## 2. First milestone (built, 2026-12-22)
Point it at a folder, list movies and TV episodes, play one in VLC, and resume where you left off.

Tested with a made-up library. Still to do: try it on a real one, and add any names it gets wrong to `VideoNamesTests`.

## 3. All drives and themes (built, 2026-12-22)
Scans every local drive, and has five themes, four of them in 90s colours.

A whole-drive scan can't tell a home video or a game's cutscene from a movie, so some still show up under Movies. The folders it skips are listed in `Library.cs`.

## 4. Folders (built, 2026-12-22)
Any number of TV folders, movie folders and folders to skip, and a switch for finding videos on all drives.

## Later: cover art
Download cover art for movies and shows, and show it in the lists (asked for 2026-12-22). Needs the cover art question below answered first. Downloaded art goes in the app's own folder, not next to the videos.

## Open questions
- Controlled by remote, game controller, or keyboard and mouse?
- Where do cover art and episode info come from: an online source, image files next to the videos, or both? Downloading is wanted; which online source is still open, and most need a free API key, which can't go in the repo.

## Decided
- Built with WPF on .NET 10 (Ryan, 2026-12-22). Windows only for now. Logic stays out of the window so a Mac version could reuse it. Just Pick One (`C:\GameLauncher`) has controller support and a big picture layout to learn from.
