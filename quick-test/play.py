"""Quick test: play a video in VLC, save the position, resume next time.

Usage: python quick-test/play.py "C:\\path\\to\\video.mkv"

The video file is only ever read. Positions go in positions.json next to
this script.
"""

import base64
import json
import os
import secrets
import socket
import subprocess
import sys
import time
import urllib.request
from pathlib import Path

VLC = Path(os.environ.get("VLC_EXE", r"C:\Program Files\VideoLAN\VLC\vlc.exe"))
POSITIONS = Path(__file__).with_name("positions.json")
POLL_SECONDS = 1
FINISHED_AT = 0.95  # past this fraction (the credits), start over next time


def load_positions():
    try:
        return json.loads(POSITIONS.read_text(encoding="utf-8"))
    except FileNotFoundError:
        return {}


def save_position(key, position, length):
    positions = load_positions()
    positions[key] = {"position": position, "length": length}
    # Write then swap, so a crash can't leave a half-written file.
    temp = POSITIONS.with_suffix(".tmp")
    temp.write_text(json.dumps(positions, indent=2, ensure_ascii=False), encoding="utf-8")
    os.replace(temp, POSITIONS)


def resume_point(entry):
    if not entry or entry["position"] >= entry["length"] * FINISHED_AT:
        return 0
    return entry["position"]


def free_port():
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


def read_status(port, password):
    """VLC's current status, or None if it isn't answering."""
    login = base64.b64encode(f":{password}".encode()).decode()
    request = urllib.request.Request(
        f"http://127.0.0.1:{port}/requests/status.json",
        headers={"Authorization": f"Basic {login}"},
    )
    try:
        with urllib.request.urlopen(request, timeout=2) as response:
            return json.load(response)
    except (OSError, ValueError):
        return None


def position_in(status, video):
    """(position, length) in seconds if VLC is on this video, else None."""
    if not status or status.get("state") not in ("playing", "paused"):
        return None
    category = (status.get("information") or {}).get("category") or {}
    filename = (category.get("meta") or {}).get("filename")
    if filename and filename != video.name:
        return None  # something else was opened in the same window
    position, length = status.get("time", 0), status.get("length", 0)
    return (position, length) if position > 0 and length > 0 else None


def clock(seconds):
    return f"{seconds // 3600}:{seconds // 60 % 60:02}:{seconds % 60:02}"


def main():
    if len(sys.argv) != 2:
        sys.exit('Usage: python play.py "path to video"')
    video = Path(sys.argv[1]).resolve()
    if not video.is_file():
        sys.exit(f"No such file: {video}")
    if not VLC.is_file():
        sys.exit(f"VLC not found at {VLC}. Set VLC_EXE to its location.")

    key = str(video)
    start = resume_point(load_positions().get(key))
    print(f"Resuming at {clock(start)}" if start else "Starting from the beginning")

    port, password = free_port(), secrets.token_urlsafe(16)
    vlc = subprocess.Popen([
        str(VLC),
        "--no-one-instance",   # always a VLC of our own, not one already open
        "--extraintf=http", "--http-host=127.0.0.1",
        f"--http-port={port}", f"--http-password={password}",
        "--qt-continue=0",     # we handle resuming, so VLC shouldn't ask
        "--play-and-exit",
        str(video), f":start-time={start}",
    ])

    last = None
    answered = False
    while vlc.poll() is None:
        status = read_status(port, password)
        answered = answered or status is not None
        current = position_in(status, video)
        if current and current != last:
            save_position(key, *current)
            last = current
        time.sleep(POLL_SECONDS)

    if last:
        done = resume_point({"position": last[0], "length": last[1]}) == 0
        print("Finished" if done else f"Stopped at {clock(last[0])} of {clock(last[1])}")
    elif answered:
        sys.exit("VLC opened but never played the video, so nothing was saved.")
    else:
        sys.exit("Couldn't read the position from VLC, so nothing was saved.")


if __name__ == "__main__":
    main()
