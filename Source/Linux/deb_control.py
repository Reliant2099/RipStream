"""Debian control metadata for local preview builds and release candidates."""
import re


def package_control(version, email, *, stable):
    if not email and not stable:
        email = "ripstream@example.invalid"
    elif (not email or len(email) > 254
          or not re.fullmatch(r"[a-zA-Z0-9_+%-]+(?:\.[a-zA-Z0-9_+%-]+)*@"
                              r"(?:[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?\.)+[a-zA-Z]{2,63}", email)
          or email.lower().endswith((".invalid", ".example", ".test", ".localhost",
                                     "@example.com", "@example.net", "@example.org"))):
        raise ValueError("Set RIPSTREAM_MAINTAINER_EMAIL to an approved support address")
    return f"""Package: ripstream
Version: {version}
Architecture: amd64
Section: video
Priority: optional
Maintainer: RipStream <{email}>
Homepage: https://reliant2099.github.io/RipStream-Site/
Bugs: https://github.com/Reliant2099/RipStream/issues
Depends: python3 (>= 3.12), python3 (<< 3.13), python3-gi, gir1.2-gtk-3.0, ffmpeg
Suggests: yt-dlp
Description: Audio and video converter for local files and public links
 Export recordings as MP3 audio or MP4 video using GTK and FFmpeg.
 A separately installed yt-dlp enables supported public video links.
"""
