"""Parse supported public video URLs without contacting a service."""
from dataclasses import dataclass
import re
from urllib.parse import urlsplit


@dataclass(frozen=True)
class Video:
    site: str
    key: str
    url: str


def _field(query, name):
    values = [pair.partition("=")[2] for pair in query.split("&") if pair.partition("=")[0] == name]
    return values[0] if len(values) == 1 else ""


def video_link(text: str) -> Video | None:
    """Reconstruct one canonical HTTPS video URL and strip tracking parameters."""
    if not isinstance(text, str) or len(text) > 4096:
        return None
    text = text.strip()
    if re.search(r"[\x00-\x20\x7f\\\s]", text):
        return None
    try:
        parts = urlsplit(text)
    except ValueError:
        return None
    if parts.scheme != "https" or not parts.netloc.isascii() or "//" in parts.path:
        return None
    host = parts.netloc.lower()
    path = parts.path.removesuffix("/")
    if host in ("youtube.com", "www.youtube.com", "m.youtube.com", "music.youtube.com", "youtu.be"):
        if host == "youtu.be":
            key = path.removeprefix("/")
        elif path == "/watch":
            key = _field(parts.query, "v")
        elif match := re.fullmatch(r"/(?:shorts|live|embed)/([a-zA-Z0-9_-]{11})", path):
            key = match[1]
        else:
            return None
        if re.fullmatch(r"[a-zA-Z0-9_-]{11}", key):
            return Video("YouTube", key, "https://www.youtube.com/watch?v=" + key)
    elif host in ("instagram.com", "www.instagram.com", "m.instagram.com"):
        match = re.fullmatch(r"/(?:[a-zA-Z0-9_][a-zA-Z0-9_.]*/)?(p|tv|reels?)/([a-zA-Z0-9_-]{3,180})", path)
        if match and match[2] != "audio":
            kind = "reel" if match[1] == "reels" else match[1]
            return Video("Instagram", match[2], f"https://www.instagram.com/{kind}/{match[2]}/")
    elif host in ("x.com", "www.x.com", "mobile.x.com", "twitter.com", "www.twitter.com", "mobile.twitter.com"):
        match = re.fullmatch(r"/(?:[a-zA-Z0-9_]+|i/web)/status/([0-9]{1,32})(?:/video/[1-9][0-9]*)?", path)
        if match:
            return Video("X", match[1], "https://x.com" + path)
    elif host in ("tiktok.com", "www.tiktok.com", "m.tiktok.com"):
        match = re.fullmatch(r"/@[a-zA-Z0-9_][a-zA-Z0-9_.]*/video/([0-9]{1,32})", path)
        if match:
            return Video("TikTok", match[1], "https://www.tiktok.com" + path)
    elif host in ("vimeo.com", "www.vimeo.com", "player.vimeo.com"):
        prefix = "/video/" if host == "player.vimeo.com" else "/"
        match = re.fullmatch(prefix + r"([0-9]{1,32})", path)
        if match:
            return Video("Vimeo", match[1], "https://vimeo.com/" + match[1])
    elif host in ("facebook.com", "www.facebook.com", "m.facebook.com", "web.facebook.com"):
        if path in ("/watch", "/video.php"):
            key = _field(parts.query, "v")
            if re.fullmatch(r"[0-9]{1,32}", key):
                return Video("Facebook", key, "https://www.facebook.com/watch/?v=" + key)
        match = re.fullmatch(r"/(?:reel|[a-zA-Z0-9_][a-zA-Z0-9_.-]*/videos)/([0-9]{1,32})", path)
        if match:
            return Video("Facebook", match[1], "https://www.facebook.com" + path)
    return None
