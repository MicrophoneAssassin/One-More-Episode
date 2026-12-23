# One More Episode

Lightweight media center for local movie and TV files; VLC does the playing. Owner: Ryan. Idea card: https://trello.com/c/CDp1Ub7m (AI Cookery board).

- .NET 10, WPF. Logic goes in `src/OneMoreEpisode.Core` with tests; keep `src/OneMoreEpisode.App` thin. Test with `dotnet test`.
- Read `docs/PLAN.md` first: the open questions there are Ryan's to decide.
- To try the app without touching real progress, set `ONEMOREEPISODE_DATA` to an empty folder.
- The point is being simpler than Plex and Kodi. Don't add features nobody asked for.
- Never rename, move, edit or delete anyone's video files. Cleaned-up names are for display only.
- No passwords, API keys or tokens in the repo.
