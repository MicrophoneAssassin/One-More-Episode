# Plan

## 1. Quick test (do this first)
A small script that starts VLC on a file, reads the playback position while it plays, saves it, and resumes from there.

Done when: close VLC partway through a video, run the script again, and it picks up within a few seconds of where it stopped.

## 2. First milestone
Point it at a folder, list movies and TV episodes, play one in VLC, and resume where you left off. Break this into tasks with tests once the quick test works.

## Open questions
- Controlled by remote, game controller, or keyboard and mouse?
- Where do cover art and episode info come from: an online source, image files next to the videos, or both?
- What is it built with? Not decided. Just Pick One (`C:\GameLauncher`) uses .NET 9 and WPF, and already has controller support and a big picture layout to learn from.
- What is it called?
