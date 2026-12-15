"""Convert a recording or retrieve a signed-out video on a worker thread."""

import ctypes
import errno
import os
from pathlib import Path
import re
import shutil
import signal
import subprocess
import sys
from tempfile import TemporaryDirectory
import threading
import time
from typing import Callable

from links import video_link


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
_LINK_UNAVAILABLE = {errno.EPERM, errno.EACCES, errno.EMLINK, errno.EINVAL,
                     errno.ENOTSUP, errno.EOPNOTSUPP, errno.ENOSYS}
_NO_SPACE = "Free some space or use Browse to choose another drive, then try again."


def _check(cancel):
    if cancel.is_set():
        raise Cancelled("Export canceled.")


def _rename_new(source, destination):
    """Move within the destination filesystem, never replacing another writer's file."""
    if os.name == "nt":
        # Windows rename already refuses an existing destination.
        os.rename(source, destination)
        return
    if sys.platform.startswith("linux"):
        rename = getattr(ctypes.CDLL(None, use_errno=True), "renameat2", None)
        if rename is not None:
            at_fdcwd, no_replace = -100, 1
            if rename(at_fdcwd, os.fsencode(source), at_fdcwd, os.fsencode(destination), no_replace):
                code = ctypes.get_errno()
                raise OSError(code, os.strerror(code), destination)
            return
    raise OSError(errno.ENOTSUP, "No safe rename operation")


def _publish(source, destination):
    try:
        os.link(source, destination)
    except OSError as exc:
        if exc.errno not in _LINK_UNAVAILABLE:
            raise
        try:
            _rename_new(source, destination)
        except OSError as fallback:
            if fallback.errno not in _LINK_UNAVAILABLE:
                raise
            raise ExportError("This drive cannot save the file safely. Use Browse to export to "
                              "your home folder, then copy the finished file to the drive.") from fallback


def _run(command, work, cancel, on_line, *, download=False):
    """Poll even when the tool is silent so Cancel also works during probing."""
    _check(cancel)
    log = work / "stdout"
    with log.open("wb") as out, (work / "stderr").open("wb") as err:
        try:
            process = subprocess.Popen(command, stdin=subprocess.DEVNULL,
                                       cwd=work if download else None,
                                       start_new_session=os.name == "posix",
                                       stdout=out, stderr=err)
        except FileNotFoundError as exc:
            if download:
                raise ExportError("Install yt-dlp to save public links or choose a local file.") from exc
            raise ExportError(f"Install FFmpeg with {command[0]} on PATH.") from exc
        started = time.monotonic()
        try:
            with log.open("rb") as reader:
                pending = b""
                while True:
                    try:
                        process.wait(timeout=0.1)
                    except subprocess.TimeoutExpired:
                        pass
                    _check(cancel)
                    if download and time.monotonic() - started > 6 * 3600:
                        raise ExportError("The download timed out. Check your connection and try again.")
                    *lines, pending = (pending + reader.read()).split(b"\n")
                    for line in lines:
                        on_line(line.strip())
                    if process.returncode is not None:
                        break
        finally:
            if process.poll() is None:
                try:
                    # yt-dlp can spawn an FFmpeg merge. Stop the whole group on Linux.
                    if os.name == "posix":
                        os.killpg(process.pid, signal.SIGKILL)
                    else:
                        process.kill()
                except ProcessLookupError:
                    pass
            process.wait()
    if process.returncode:
        if command[0] == "ffprobe":
            raise ExportError("Choose a supported local audio or video file.")
        detail = (work / "stderr").read_bytes().decode(errors="replace").strip()
        if "no space left on device" in detail.lower() or "disk quota exceeded" in detail.lower():
            raise ExportError(_NO_SPACE)
        if download:
            # Never display provider URLs, tokens or raw downloader diagnostics.
            if any(item in detail.lower() for item in ("sign in", "login", "private", "cookies")):
                raise ExportError("This video needs sign-in. Choose a public video or import a local export.")
            if "429" in detail:
                raise ExportError("The service is limiting requests. Wait before trying again.")
            if "no such option" in detail.lower():
                raise ExportError("Update yt-dlp to a version that supports signed-out downloads.")
            raise ExportError("Download failed. Check public access, your connection and the yt-dlp version.")
        if "matches no streams" in detail.lower():
            raise ExportError("This recording lacks the requested track. Try a different file or output format.")
        raise ExportError("Conversion failed. " + " ".join(detail.split())[:400])


def _download(video, suffix, work, cancel):
    tool = shutil.which("yt-dlp")
    if not tool:
        raise ExportError("Install yt-dlp to save public links or choose a local file.")
    fmt = "bestaudio/best" if suffix == ".mp3" else "bestvideo+bestaudio/best"
    command = [str(Path(tool).absolute()), "--ignore-config", "--no-plugin-dirs", "--no-cache-dir",
               "--no-cookies", "--no-cookies-from-browser", "--no-playlist", "--playlist-items", "1",
               "--no-progress", "--socket-timeout", "20", "--retries", "2", "--fragment-retries", "2",
               "--abort-on-unavailable-fragments", "--match-filters",
               "!is_live & live_status!=?is_live & live_status!=?is_upcoming & live_status!=?post_live",
               "-f", fmt, "--merge-output-format", "mkv", "-o", "source.%(ext)s", "--", video.url]
    _run(command, work, cancel, lambda line: None, download=True)
    _check(cancel)
    files = list(work.glob("source.*"))
    if (len(files) != 1 or not re.fullmatch(r"source\.[a-zA-Z0-9]{2,8}", files[0].name)
            or files[0].is_symlink() or not files[0].is_file() or not files[0].stat().st_size):
        raise ExportError("No completed recording was returned. Choose one public video that has finished.")
    return files[0]


def export(source: Path | str, destination: Path, cancel: threading.Event,
           progress: Callable[[float], None]) -> None:
    """Pass a Path for local media or a public HTTPS URL. Only 1.0 means published."""
    _check(cancel)
    video = None
    if isinstance(source, str):
        video = video_link(source)
        if video is None:
            raise ExportError("Paste a direct HTTPS link to one supported public video.")
    else:
        source = source.absolute()
    destination = destination.absolute()
    suffix = destination.suffix.lower()
    if suffix not in _OUTPUT:
        raise ExportError("Save as .mp3 or .mp4.")
    try:
        if video is None and not source.is_file():
            raise ExportError("Choose an existing local media file.")
        if not destination.parent.is_dir():
            raise ExportError("Choose an existing destination folder.")
        if destination.exists() or destination.is_symlink():
            raise FileExistsError

        progress(0.0)
        with TemporaryDirectory(prefix=".ripstream-", dir=destination.parent) as folder:
            work = Path(folder)
            # Test the drive before spending time encoding a long recording.
            probe = work / "probe"
            probe.touch()
            _publish(probe, work / "published")
            if video is not None:
                source = _download(video, suffix, work, cancel)
            inputs = ["-v", "error", "-protocol_whitelist", "file",
                      "-format_whitelist", _FORMATS, "-i", str(source)]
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
            _publish(output, destination)
    except FileExistsError as exc:
        raise ExportError("Destination already exists. Choose a new filename.") from exc
    except OSError as exc:
        if exc.errno in (errno.ENOSPC, errno.EDQUOT):
            raise ExportError(_NO_SPACE) from exc
        if exc.errno in (errno.EROFS, errno.EPERM, errno.EACCES):
            raise ExportError("Check file permissions or use Browse to choose a writable folder.") from exc
        raise ExportError(f"Cannot export this file. {exc}") from exc
    except ValueError as exc:
        raise ExportError(f"Cannot export this file. {exc}") from exc
    progress(1.0)
