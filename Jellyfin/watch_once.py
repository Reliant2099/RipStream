"""Optional cleanup of subscriber-owned recordings after a Jellyfin viewer finishes them."""

from contextlib import ExitStack
import hashlib
import http.client
import json
import logging
import math
import os
from pathlib import Path
import re
import stat
import time
from urllib.parse import urlencode, urlsplit
from uuid import UUID


_LOG = logging.getLogger(__name__)
_DIRECTORY = "Watch Once"
_PAGE = 200
_LIMIT = 8 * 1024 * 1024


def validate_settings(options):
    server = options.get("server", "")
    user = options.get("user_id", "")
    root = options.get("library_path", "/media/ripstream")
    hours = options.get("grace_hours", 24)
    if not all(isinstance(v, str) for v in (server, user, root)):
        raise ValueError("Invalid Watch Once settings")
    if not isinstance(hours, (int, float)) or isinstance(hours, bool) or not math.isfinite(hours) or hours < 1:
        raise ValueError("Watch Once grace_hours must be at least 1")
    if not re.fullmatch(r"[a-fA-F0-9-]{32,36}", user) or not UUID(user).int:
        raise ValueError("Use one Jellyfin viewer ID")
    if (not root.startswith("/") or root.startswith("//") or re.search(r"[\x00-\x1f\\]", root)
            or any(x in ("", ".", "..") for x in root.rstrip("/").split("/")[1:])):
        raise ValueError("Use the absolute library root as seen by Jellyfin")
    if re.search(r"[\x00-\x20\\?#]", server):
        raise ValueError("Invalid Jellyfin server URL")
    url = urlsplit(server)
    if (url.scheme not in ("http", "https") or not url.hostname or url.username is not None
            or url.port == 0 or not re.fullmatch(r"[A-Za-z0-9._:/~-]*", url.path)
            or any(x in (".", "..") for x in url.path.split("/"))):
        raise ValueError("Invalid Jellyfin server URL")
    return url, UUID(user).hex, root.rstrip("/"), hours * 3600


def _get(server, key, endpoint, **parameters):
    # Do not use redirects, proxy settings, URL credentials or query-string tokens.
    cls = http.client.HTTPSConnection if server.scheme == "https" else http.client.HTTPConnection
    conn = cls(server.hostname, server.port, timeout=15)
    route = server.path.rstrip("/") + "/" + endpoint
    if parameters:
        route += "?" + urlencode(parameters)
    try:
        conn.request("GET", route, headers={
            "Authorization": f'MediaBrowser Token="{key}"', "Accept": "application/json"
        })
        reply = conn.getresponse()
        if reply.status != 200:
            raise ValueError("Jellyfin did not return data")
        raw = reply.read(_LIMIT + 1)
        if len(raw) > _LIMIT:
            raise ValueError("Oversized Jellyfin response")
        return json.loads(raw)
    finally:
        conn.close()


def _items(get, user, wanted, **params):
    """Read complete, paged listings. Missing or ambiguous paths never match."""
    found = {}
    offset = 0
    total = None
    while True:
        response = get("Items", UserId=user, Fields="Path", Recursive="true", MediaTypes="Video",
                       EnableImages="false", EnableUserData="true", EnableTotalRecordCount="true",
                       StartIndex=offset, Limit=_PAGE, **params)
        if not isinstance(response, dict) or not isinstance(response.get("Items"), list):
            raise ValueError("Missing Jellyfin listing")
        page, count = response["Items"], response.get("TotalRecordCount")
        if (type(count) is not int or not 0 <= count <= 1_000_000 or (total is not None and total != count)
                or response.get("StartIndex", offset) != offset or offset + len(page) > count
                or len(page) > _PAGE or (offset < count and not page)):
            raise ValueError("Incomplete Jellyfin listing")
        total = count
        for item in page:
            if not isinstance(item, dict):
                raise ValueError("Invalid item")
            path = item.get("Path")
            if path in wanted:
                found[path] = item if path not in found else None
        offset += len(page)
        if offset == total:
            return found


def _playing(get):
    # Protect playback by *any* viewer, including paused sessions.
    sessions = get("Sessions")
    if not isinstance(sessions, list):
        raise ValueError("Missing session list")
    ids, paths = set(), set()
    for session in sessions:
        if not isinstance(session, dict):
            raise ValueError("Invalid session")
        item = session.get("NowPlayingItem")
        if item is None:
            if not session.get("Id") or (session.get("PlayState") or {}).get("PositionTicks"):
                raise ValueError("Ambiguous session")
            continue
        if not isinstance(item, dict) or not isinstance(item.get("Id"), str) or not item["Id"]:
            raise ValueError("Ambiguous playback")
        ids.add(item["Id"].lower().replace("-", ""))
        paths.add(item.get("Path"))
    return ids, paths


def _eligible(item, active):
    if not item or not isinstance(item.get("Id"), str) or not item["Id"]:
        return False
    data = item.get("UserData")
    return (isinstance(data, dict) and data.get("Played") is True and data.get("IsFavorite") is False
            and not data.get("PlaybackPositionTicks") and item.get("MediaType", "Video") == "Video"
            and item["Id"].lower().replace("-", "") not in active[0] and item["Path"] not in active[1])


def _valid(relative, media_id, digest):
    if not all(isinstance(v, str) for v in (relative, media_id, digest)):
        return False
    parts = relative.split("/")
    return (len(parts) == 3 and parts[0] == _DIRECTORY
            and not re.search(r"[\\:\x00-\x1f]", relative)
            and all(part and part.rstrip(" .") == part for part in parts)
            and re.fullmatch(r"[A-Za-z0-9_-]{11}", media_id)
            and re.fullmatch(r".+ \[" + re.escape(media_id) + r"\]\.mkv", parts[2])
            and bool(re.fullmatch(r"[a-f0-9A-F]{64}", digest)))


def _signature(info, directory=False):
    if (getattr(info, "st_file_attributes", 0) or 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
        raise ValueError("Linked path")
    if directory:
        if not stat.S_ISDIR(info.st_mode):
            raise ValueError("Expected a directory")
        return info.st_dev, info.st_ino
    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or info.st_size <= 0:
        raise ValueError("Expected a single regular file")
    return info.st_dev, info.st_ino, info.st_size, info.st_mtime_ns, info.st_ctime_ns


def _verified(library, relative, digest, confirm=None, remove=False):
    """Reject links at every level and verify again after hashing and playback checks."""
    directory = library.absolute()
    parts = relative.split("/")
    filename = parts[-1]
    folders = [*reversed(directory.parents), directory]
    for part in parts[:-1]:
        directory = directory / part
        folders.append(directory)
    target = directory / filename

    def identities():
        return [_signature(p.lstat(), True) for p in folders], _signature(target.lstat())

    expected = identities()
    if confirm is None:
        return True
    with ExitStack() as stack:
        # Anchor every operation to open directories in the Linux container.
        parent = None
        if os.name == "posix":
            for folder, identity in zip(folders, expected[0]):
                handle = os.open(folder.name if parent is not None else folder,
                                 os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW, dir_fd=parent)
                stack.callback(os.close, handle)
                if _signature(os.fstat(handle), True) != identity:
                    return False
                parent = handle
            descriptor = os.open(filename, os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK, dir_fd=parent)
            stream = os.fdopen(descriptor, "rb")
        else:
            stream = target.open("rb")
        with stream:
            # On Windows fstat and lstat disagree about creation versus change
            # time. Compare file identity, size and mtime across both APIs,
            # and compare full lstat signatures before and after verification.
            handle_info = _signature(os.fstat(stream.fileno()))
            if handle_info[:4] != expected[1][:4] or (os.name == "posix" and handle_info != expected[1]):
                return False
            if hashlib.file_digest(stream, "sha256").hexdigest() != digest.lower():
                return False
        if not confirm() or identities() != expected:
            return False
        if remove:
            if parent is None:
                target.unlink()
            else:
                os.unlink(filename, dir_fd=parent)
        return True


def cleanup(db, library: Path, config: dict):
    """Record first observed playback, then recheck before any eligible deletion.

    Run after the subscriber's download transaction. No server-side writes. Returns
    the number of verified candidates (dry run) or removed recordings (delete).
    """
    options = config.get("watch_once", {})
    if not isinstance(options, dict) or options.get("mode", "off") == "off":
        return 0
    mode = options["mode"]
    completed = 0
    try:
        if mode not in ("dry_run", "delete"):
            raise ValueError("Unknown Watch Once mode")
        server, viewer, root, grace = validate_settings(options)
        rows = db.execute("SELECT source,id,path,digest,watched FROM videos "
                          "WHERE status='saved' AND path GLOB 'Watch Once/*'").fetchall()
        wanted = {root + "/" + row[2] for row in rows if _valid(row[2], row[1], row[3])}
        if not wanted:
            return 0
        keyfile = Path(os.getenv("RIPSTREAM_JELLYFIN_KEY_FILE", "/config/jellyfin.key"))
        key = keyfile.read_text(encoding="ascii").strip()
        if not re.fullmatch(r"[A-Za-z0-9_.~-]{1,256}", key):
            raise ValueError("Invalid Jellyfin key")

        def get(endpoint, **params):
            return _get(server, key, endpoint, **params)

        items = _items(get, viewer, wanted)
        active = _playing(get)
        now = time.time()
        scope = hashlib.sha256(repr((server.geturl(), viewer, root)).encode()).hexdigest()
        with db:
            db.execute("CREATE TABLE IF NOT EXISTS watch_once_scope (id INTEGER PRIMARY KEY, scope TEXT)")
            old = db.execute("SELECT scope FROM watch_once_scope WHERE id=1").fetchone()
            changed = old is not None and old[0] != scope
            if changed:
                db.execute("UPDATE videos SET watched=NULL WHERE status='saved' AND path GLOB 'Watch Once/*'")
            db.execute("INSERT OR REPLACE INTO watch_once_scope VALUES (1,?)", (scope,))
        for source, video_id, relative, digest, watched in rows:
            if not _valid(relative, video_id, digest):
                continue
            path = root + "/" + relative
            item = items.get(path)
            def confirm():
                fresh = _items(get, viewer, {path}, Ids=item["Id"]).get(path)
                if not fresh or fresh.get("Id") != item["Id"] or not _eligible(fresh, _playing(get)):
                    return False
                # Lock and revalidate the original database row before unlink.
                result = db.execute("UPDATE videos SET watched=watched WHERE source=? AND id=? AND status='saved' "
                                    "AND path=? AND digest=? AND watched=?", (source, video_id, relative, digest, watched))
                return result.rowcount == 1

            if changed or not isinstance(watched, (float, int)) or not 0 < watched <= now:
                watched = None
            ready = watched is not None and now - watched >= grace
            valid = _eligible(item, active)
            with db:
                if valid:
                    try:
                        valid = _verified(library, relative, digest, confirm if ready else None,
                                          remove=ready and mode == "delete")
                    except (OSError, ValueError):
                        valid = False
                removed = valid and ready and mode == "delete"
                stamp = (watched or now) if valid else None
                db.execute("UPDATE videos SET watched=?,status=? WHERE source=? AND id=? AND status='saved' "
                           "AND path=? AND digest=?", (stamp, "removed" if removed else "saved",
                                                      source, video_id, relative, digest))
            if ready and valid:
                completed += 1
                _LOG.warning("Watch Once %s %s", "removed" if removed else "would remove", relative)
    except (OSError, ValueError, TypeError, OverflowError, AttributeError, RecursionError, http.client.HTTPException):
        _LOG.warning("Watch Once skipped. Check the Jellyfin settings, key and read access to items and sessions.")
    return completed

