"""Blocking local media export. Call from a worker thread."""

import os
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory
import threading
from typing import Callable


class ExportError(Exception):
    """An export failure suitable for display in the desktop app."""


class Cancelled(ExportError):
    """The caller stopped the export before publication."""


# Restrict both tools by actual demuxer, including for renamed playlists.
_FORMATS = ("mov,mp4,m4a,3gp,3g2,mj2,matroska,webm,wav,mp3,aac,flac,ogg,"
            "avi,mpeg,mpegts")
_OUTPUT = {
    ".mp3": ["-map", "0:a:0", "-c:a", "libmp3lame", "-b:a", "192k"],
    ".mp4": ["-map", "0:V:0", "-map", "0:a:0?", "-c:v", "libx264",
             "-vf", "pad=ceil(iw/2)*2:ceil(ih/2)*2", "-pix_fmt", "yuv420p",
             "-c:a", "aac", "-movflags", "+faststart"],
}


def _check(cancel):
    if cancel.is_set():
        raise Cancelled("Export canceled.")


def _run(command, work, cancel, on_line):
    """Poll even when the tool is silent so Cancel also works during probing."""
    _check(cancel)
    log = work / "stdout"
    with log.open("wb") as out, (work / "stderr").open("wb") as err:
        try:
            process = subprocess.Popen(command, stdin=subprocess.DEVNULL,
                                       stdout=out, stderr=err)
        except FileNotFoundError as exc:
            raise ExportError(f"Install FFmpeg with {command[0]} on PATH.") from exc
        try:
            with log.open("rb") as reader:
                pending = b""
                while True:
                    try:
                        process.wait(timeout=0.1)
                    except subprocess.TimeoutExpired:
                        pass
                    _check(cancel)
                    *lines, pending = (pending + reader.read()).split(b"\n")
                    for line in lines:
                        on_line(line.strip())
                    if process.returncode is not None:
                        break
        finally:
            if process.poll() is None:
                process.kill()
            process.wait()
    if process.returncode:
        if command[0] == "ffprobe":
            raise ExportError("Choose a supported local audio or video file.")
        detail = (work / "stderr").read_bytes().decode(errors="replace").strip()
        raise ExportError("Conversion failed. " + " ".join(detail.split())[:400])


def export(source: Path, destination: Path, cancel: threading.Event,
           progress: Callable[[float], None]) -> None:
    """Report fractions on the calling thread. Only 1.0 means published."""
    _check(cancel)
    source = source.absolute()
    destination = destination.absolute()
    suffix = destination.suffix.lower()
    if suffix not in _OUTPUT:
        raise ExportError("Save as .mp3 or .mp4.")
    try:
        if not source.is_file():
            raise ExportError("Choose an existing local media file.")
        if not destination.parent.is_dir():
            raise ExportError("Choose an existing destination folder.")
        if destination.exists() or destination.is_symlink():
            raise FileExistsError

        progress(0.0)
        inputs = ["-v", "error", "-protocol_whitelist", "file",
                  "-format_whitelist", _FORMATS, "-i", str(source)]
        with TemporaryDirectory(prefix=".ripstream-", dir=destination.parent) as folder:
            work = Path(folder)
            output = work / ("export" + suffix)
            durations = []
            _run(["ffprobe", *inputs, "-show_entries", "format=duration",
                  "-of", "csv=p=0"], work, cancel, durations.append)
            try:
                duration_us = float(durations[0]) * 1_000_000
            except (ValueError, IndexError):
                duration_us = 0  # Some recordings lack duration metadata.

            last = 0.0

            def update(line):
                nonlocal last
                key, _, value = line.partition(b"=")
                if key == b"out_time_us" and value.isdigit() and duration_us > 0:
                    fraction = min(0.99, int(value) / duration_us)
                    if fraction > last:
                        last = fraction
                        progress(fraction)

            _run(["ffmpeg", "-nostdin", "-nostats", "-progress", "pipe:1",
                  "-xerror", *inputs, *_OUTPUT[suffix], "-abort_on", "empty_output",
                  str(output)], work, cancel, update)
            _check(cancel)
            # link() publishes the complete file atomically and refuses collisions.
            os.link(output, destination)
    except FileExistsError as exc:
        raise ExportError("Destination already exists. Choose a new filename.") from exc
    except (OSError, ValueError) as exc:
        raise ExportError(f"Cannot export this file. {exc}") from exc
    progress(1.0)
