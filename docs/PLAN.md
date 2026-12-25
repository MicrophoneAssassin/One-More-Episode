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

## 5. Cover art (built, 2026-12-22)
Movies are a grid of posters, and each show has one beside it. Pictures next to the videos come first, then TMDB with each person's own key.

TMDB's rules: credit them, show their logo, and keep nothing longer than 6 months. Free for non-commercial use only.

Works with a real TMDB key (tested 2026-12-25).

Still to do:
- If wrong covers turn out to be a problem, add a way to fix one by hand.

## 6. Subtitles (built, 2026-12-25)
A subtitle language in Settings, and a CC mark on videos that have subtitles. The app picks the exact track because VLC's own choice can be one that's only for foreign lines, and it skips unlabelled ones.

## Open questions
- Controlled by remote, game controller, or keyboard and mouse?
- Where does episode info come from: TMDB like the covers, files next to the videos, or both?

## Decided
- Cover art comes from TMDB, with files next to the videos used first (2026-12-22).
- Built with WPF on .NET 10 (Ryan, 2026-12-22). Windows only for now. Logic stays out of the window so a Mac version could reuse it. Just Pick One (`C:\GameLauncher`) has controller support and a big picture layout to learn from.
