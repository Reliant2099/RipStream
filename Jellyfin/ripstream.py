"""RipStream subscriber. Single worker, offline state, no listening socket."""
import argparse
from contextlib import contextmanager
import hashlib
import json
import logging
import os
from pathlib import Path
import re
import shutil
import signal
import sqlite3
import subprocess
import sys
import tempfile
import threading
import unicodedata
from urllib.parse import unquote, urlsplit, parse_qs

import watch_once

log = logging.getLogger("ripstream")
STOP = threading.Event()
VIDEO = re.compile(r"[A-Za-z0-9_-]{11}")
INVALID = re.compile(r'[\\/:*?"<>|\x00-\x1f\x7f\u202a-\u202e\u2066-\u2069]')
DEVICE = re.compile(r"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", re.I)
BASE = "https://www.youtube.com/"
LIVE = {"is_live", "is_upcoming", "post_live"}
WINDOW = 100


def youtube(value, short=False):
    if not isinstance(value, str) or len(value) > 1024 or any(c.isspace() for c in value):
        raise ValueError("Expected a YouTube URL")
    parts = urlsplit(value)
    hosts = {"www.youtube.com", "youtube.com", "m.youtube.com"}
    if short:
        hosts.add("youtu.be")
    if parts.scheme != "https" or parts.netloc.lower() not in hosts:
        raise ValueError("Expected an https YouTube link")
    return parts


def source_url(raw):
    path = unquote(youtube(raw).path).strip("/")
    found = re.fullmatch(r"(@[\w.-]{1,80}|channel/UC[A-Za-z0-9_-]{22})(?:/(videos|streams|shorts))?", path)
    if not found:
        raise ValueError("Use a YouTube @handle or /channel/UC… link with an optional tab")
    return BASE + found[1] + "/" + (found[2] or "videos")


def video_id(raw):
    parts = youtube(raw, short=True)
    if parts.hostname == "youtu.be":
        key = parts.path.strip("/")
    elif parts.path == "/watch":
        key = parse_qs(parts.query).get("v", [""])[0]
    elif re.fullmatch(r"/(shorts|live)/[A-Za-z0-9_-]{11}/?", parts.path):
        key = parts.path.split("/")[2]
    else:
        raise ValueError("Expected a YouTube video link")
    if not VIDEO.fullmatch(key):
        raise ValueError("Invalid video ID")
    return key


def integer(n, lo, hi, label):
    if type(n) is not int or not lo <= n <= hi:
        raise ValueError(f"{label} must be an integer from {lo} to {hi}")
    return n


def settings(path):
    raw = json.loads(path.read_text(encoding="utf-8-sig"))
    if not isinstance(raw, dict) or not isinstance(raw.get("channels"), list):
        raise ValueError("Expected a channels list")
    interval = integer(raw.get("interval_minutes", 30), 5, 1440, "interval_minutes")
    batch = integer(raw.get("max_per_channel", 5), 1, 50, "max_per_channel")
    reserve = integer(raw.get("reserve_mb", 1024), 0, 1048576, "reserve_mb")
    entries = {}
    for ch in raw["channels"]:
        if not isinstance(ch, dict):
            raise ValueError("Invalid channel entry")
        source = source_url(ch.get("url"))
        if source in entries:
            raise ValueError(f"Duplicate channel tab {source}")
        folder = ch.get("folder")
        if (not isinstance(folder, str) or not 1 <= len(folder) <= 80
                or folder != folder.strip(" .") or DEVICE.match(folder)
                or INVALID.search(folder) or folder.casefold() == "watch once"
                or len(folder.encode()) > 240):
            raise ValueError("Use a single safe folder name for each channel")
        temporary = ch.get("temporary", False)
        if type(temporary) is not bool:
            raise ValueError("temporary must be true or false")
        entries[source] = (folder, integer(ch.get("backfill", 0), 0, 50, "backfill"), temporary)
    watch = raw.get("watch_once", {})
    if not isinstance(watch, dict) or watch.get("mode", "off") not in ("off", "dry_run", "delete"):
        raise ValueError("Invalid watch_once mode")
    if watch.get("mode", "off") != "off":
        watch_once.validate_settings(watch)
    return interval, entries, batch, reserve * 1024**2, watch


def clean_title(title):
    name = INVALID.sub(" ", unicodedata.normalize("NFC", str(title or "")))
    name = " ".join(name.split()).strip(" .")
    name = name.encode()[:170].decode("utf-8", errors="ignore").rstrip(" .") or "Video"
    return ("_" if DEVICE.match(name) else "") + name


def fetch(args, timeout):
    program = os.environ.get("RIPSTREAM_YTDLP", "yt-dlp")
    cmd = [sys.executable, program] if program.endswith(".py") else [program]
    result = subprocess.run(cmd + ["--ignore-config", "--no-progress", "--encoding", "utf-8",
                                   "--socket-timeout", "30", "--retries", "3", *args],
                            capture_output=True, encoding="utf-8", errors="replace", timeout=timeout)
    if result.returncode:
        hint = "Check channel availability and downloader updates"
        msg = result.stderr.lower()
        if "sign in" in msg or "private video" in msg:
            hint = "YouTube requires sign-in. This worker uses public access"
        elif "space left" in msg:
            hint = "Insufficient disk space"
        elif "429" in msg:
            hint = "Rate limited. Increase interval_minutes"
        raise RuntimeError(f"yt-dlp exited {result.returncode}. {hint}")
    return result.stdout.strip()


def database(root):
    db = sqlite3.connect(root / "ripstream.sqlite3")
    db.executescript("""
        CREATE TABLE IF NOT EXISTS feeds(source TEXT PRIMARY KEY);
        CREATE TABLE IF NOT EXISTS videos(
            source TEXT, id TEXT, title TEXT, status TEXT, path TEXT,
            digest TEXT, watched REAL, PRIMARY KEY(source,id)
        );
        CREATE INDEX IF NOT EXISTS queue ON videos(source,status);
    """)
    return db


def discover(db, source, backfill):
    data = json.loads(fetch(["--flat-playlist", "--dump-single-json", "--abort-on-error",
                             "--playlist-end", str(WINDOW), "--", source], 360))
    entries = data.get("entries") if isinstance(data, dict) else None
    if not isinstance(entries, list):
        raise ValueError("Channel listing unavailable")
    feed = {}
    for item in entries:
        if isinstance(item, dict) and isinstance(item.get("id"), str) and VIDEO.fullmatch(item["id"]):
            feed.setdefault(item["id"], item)
    if entries and not feed:
        raise ValueError("No usable video IDs in this listing")
    initial = not db.execute("SELECT 1 FROM feeds WHERE source=?", (source,)).fetchone()
    known = {}
    if feed:
        marks = ",".join("?" for _ in feed)
        known = dict(db.execute(f"SELECT id,status FROM videos WHERE source=? AND id IN ({marks})",
                                [source, *feed]))
    # A previously hidden tail entry can appear when a newer video is removed.
    # Treat unfamiliar items below the oldest previously observed entry as history.
    frontier = max((i for i, key in enumerate(feed) if key in known), default=len(feed))
    added = 0
    with db:
        for i, (key, item) in enumerate(feed.items()):
            prev = known.get(key)
            if prev and prev != "live":
                continue
            if item.get("live_status") in LIVE:
                status = "live"
            elif initial:
                status = "pending" if added < backfill else "history"
            elif prev == "live" or i < frontier or not known:
                status = "pending"
            else:
                status = "history"
            if status == "pending":
                added += 1
            db.execute("""INSERT INTO videos(source,id,title,status) VALUES (?,?,?,?)
                          ON CONFLICT(source,id) DO UPDATE SET status=excluded.status,title=excluded.title""",
                       (source, key, clean_title(item.get("title")), status))
        db.execute("INSERT OR IGNORE INTO feeds VALUES (?)", (source,))
    log.info("%s %s · %d listed, %d queued", "Subscribed" if initial else "Checked", source, len(feed), added)


def directory(parent, name):
    folder = parent / name
    if folder.is_symlink() or folder.resolve().parent != parent or not folder.name == name:
        raise ValueError("Unsafe output directory")
    folder.mkdir(exist_ok=True)
    return folder


def publish(media, output, reserve):
    """Publish a completed file with a no-clobber link. Never expose partial video."""
    if shutil.disk_usage(output.parent).free < media.stat().st_size + reserve:
        raise RuntimeError("Not enough free library space, keeping this item queued")
    fd, temporary = tempfile.mkstemp(prefix=".ripstream-", suffix=".part", dir=output.parent)
    digest = hashlib.sha256()
    try:
        with os.fdopen(fd, "wb") as target, media.open("rb") as source:
            for block in iter(lambda: source.read(2**20), b""):
                target.write(block)
                digest.update(block)
            target.flush()
            os.fsync(target.fileno())
        os.chmod(temporary, 0o644)
        try:
            if os.name == "nt":
                os.rename(temporary, output)  # Windows refuses to replace a destination.
            else:
                os.link(temporary, output)
        except FileExistsError:
            raise
        except OSError as exc:
            # Some NAS shares disallow hard links. Linux renameat2 with NOREPLACE
            # gives equivalent atomic publication on supported mounts.
            if not sys.platform.startswith("linux"):
                raise
            import ctypes
            libc = ctypes.CDLL(None, use_errno=True)
            if not hasattr(libc, "renameat2"):
                raise exc
            if libc.renameat2(-100, os.fsencode(temporary), -100, os.fsencode(output), 1):
                err = ctypes.get_errno()
                raise OSError(err, os.strerror(err), output)
    finally:
        Path(temporary).unlink(missing_ok=True)
    return digest.hexdigest()


def save_one(db, state, library, source, folder, temporary, key, title, reserve):
    parent = directory(library, "Watch Once") if temporary else library
    dest = directory(parent, folder)
    existing = [p for p in dest.iterdir() if p.name.endswith(f"[{key}].mkv")]
    if existing:
        if any(p.is_symlink() or not p.is_file() or p.stat().st_size == 0 for p in existing):
            raise RuntimeError("Unusable pre-existing file. Inspect the destination")
        # Never adopt an existing file for automated removal.
        with db:
            db.execute("UPDATE videos SET status='existing' WHERE source=? AND id=?", (source, key))
        log.info("Preserved existing file for %s", key)
        return
    if min(shutil.disk_usage(state).free, shutil.disk_usage(library).free) < reserve:
        raise RuntimeError("Free space below reserve_mb")
    with tempfile.TemporaryDirectory(prefix="transfer-", dir=state) as staging:
        root = Path(staging)
        watch = BASE + "watch?v=" + key
        args = ["--no-playlist", "--no-simulate", "--abort-on-unavailable-fragments",
                "--match-filters", "!is_live & live_status!=is_upcoming & live_status!=post_live",
                "-f", "bv+ba/b", "--merge-output-format", "mkv", "--remux-video", "mkv",
                "--print", "after_move:filepath", "-o", str(root / "media.%(ext)s"), "--", watch]
        result = fetch(args, 6 * 3600)
        media = root / "media.mkv"
        if not result:
            raise RuntimeError("No finished recording available yet")
        if (media.is_symlink() or Path(result).resolve() != media or not media.is_file()
                or media.stat().st_size == 0):
            raise RuntimeError("Unexpected download result")
        output = dest / f"{clean_title(title)} [{key}].mkv"
        digest = publish(media, output, reserve)
        with db:
            db.execute("UPDATE videos SET status='saved',path=?,digest=? WHERE source=? AND id=?",
                       (output.relative_to(library).as_posix(), digest, source, key))
        log.info("Saved %s", output.relative_to(library))


def cycle(opts, db, state, library):
    interval, channels, batch, reserve, watch = opts
    errors = 0
    for source, (folder, backfill, temporary) in channels.items():
        if STOP.is_set():
            break
        try:
            discover(db, source, backfill)
        except (OSError, ValueError, RuntimeError, subprocess.TimeoutExpired) as exc:
            log.error("Could not check %s · %s", source, exc)
            errors += 1
        jobs = db.execute("SELECT id,title FROM videos WHERE source=? AND status='pending' ORDER BY rowid LIMIT ?",
                          (source, batch)).fetchall()
        for key, title in jobs:
            if STOP.is_set():
                break
            try:
                save_one(db, state, library, source, folder, temporary, key, title, reserve)
            except (OSError, RuntimeError, ValueError, subprocess.TimeoutExpired) as exc:
                log.warning("Retrying %s next cycle · %s", key, exc)
                errors += 1
                with db:  # Rotate failures behind untried downloads.
                    db.execute("UPDATE videos SET rowid=(SELECT MAX(rowid)+1 FROM videos) WHERE source=? AND id=?",
                               (source, key))
    if not channels:
        log.info("No subscriptions yet. Use Subscriptions.html to create config/subscriptions.json")
    if not STOP.is_set() and watch.get("mode", "off") != "off":
        watch_once.cleanup(db, library, {"watch_once": watch})
    return int(errors > 0)


@contextmanager
def worker(state):
    # A separate SQLite transaction prevents overlapping workers using one state volume.
    lock = sqlite3.connect(state / "worker.lock", timeout=0)
    try:
        lock.execute("BEGIN EXCLUSIVE")
        db = database(state)
        try:
            yield db
        finally:
            db.close()
    finally:
        lock.close()


def manual(args, db, state, library, reserve):
    key = video_id(args.video)
    source = "manual-temp" if args.temporary else "manual"
    status = db.execute("SELECT status FROM videos WHERE source=? AND id=?", (source, key)).fetchone()
    if status and status[0] in ("saved", "existing"):
        log.info("Already saved %s", key)
        return
    meta = json.loads(fetch(["--no-playlist", "--dump-single-json", "--", BASE + "watch?v=" + key], 180))
    if meta.get("id") != key or meta.get("live_status") in LIVE:
        raise ValueError("Choose a completed YouTube video")
    title = clean_title(meta.get("title"))
    with db:
        db.execute("INSERT OR REPLACE INTO videos(source,id,title,status) VALUES (?,?,?,'pending')",
                   (source, key, title))
    save_one(db, state, library, source, "Requests", args.temporary, key, title, reserve)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--config", type=Path, default=Path("/config/subscriptions.json"))
    p.add_argument("--state", type=Path, default=Path("/state"))
    p.add_argument("--library", type=Path, default=Path("/library"))
    modes = p.add_mutually_exclusive_group()
    modes.add_argument("--once", action="store_true", help="Run one subscription check and exit")
    modes.add_argument("--check", action="store_true", help="Validate subscriptions offline")
    modes.add_argument("--video", help="Save one completed YouTube video by URL")
    p.add_argument("--temporary", action="store_true", help="Save --video under Watch Once")
    args = p.parse_args()
    if args.temporary and not args.video:
        p.error("--temporary requires --video")
    logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(message)s")
    signal.signal(signal.SIGTERM, lambda *_: STOP.set())
    signal.signal(signal.SIGINT, lambda *_: STOP.set())
    if args.check:
        opts = settings(args.config)
        log.info("Validated %d subscriptions · interval %d minutes", len(opts[1]), opts[0])
        return 0
    state, library = args.state.resolve(), args.library.resolve()
    if library.is_relative_to(state) or state.is_relative_to(library):
        raise ValueError("Keep state and media in separate folders")
    for root in (state, library):
        root.mkdir(parents=True, exist_ok=True)
    while not STOP.is_set():
        interval = 5
        try:
            opts = settings(args.config)
            interval = opts[0]
            with worker(state) as db:
                if args.video:
                    manual(args, db, state, library, opts[3])
                    return 0
                code = cycle(opts, db, state, library)
                if args.once:
                    return code
        except (OSError, ValueError, RuntimeError, sqlite3.Error, subprocess.TimeoutExpired) as exc:
            log.error("Check failed · %s", exc)
            if args.once or args.video:
                return 1
        STOP.wait(interval * 60)
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (ValueError, OSError, sqlite3.Error) as error:
        log.error("%s", error)
        sys.exit(1)
