#!/usr/bin/env python3
"""Offline yt-dlp double. Reads one synthetic feed and records every request."""

import json
import os
from pathlib import Path
import re
import sys


def run():
    argv = sys.argv[1:]
    root = Path(os.environ["RIPSTREAM_TEST_ROOT"]).resolve()
    feed = json.loads((root / "fixture.json").read_text(encoding="utf-8"))
    with (root / "requests.jsonl").open("a", encoding="utf-8") as out:
        out.write(json.dumps(argv) + "\n")

    if "--flat-playlist" in argv:
        if "--dump-single-json" not in argv and "-J" not in argv:
            sys.exit("Expected a single JSON feed")
        if feed.get("scan_failure"):
            sys.exit("Simulated transient listing failure")
        print(json.dumps({"title": "Example", "entries": feed["entries"]}))
        return

    match = re.fullmatch(r"https://www\.youtube\.com/watch\?v=([A-Za-z0-9_-]{11})", argv[-1])
    if not match:
        sys.exit("Expected a canonical watch address with a valid video ID")
    media_id = match.group(1)
    if "--print" not in argv or argv[argv.index("--print") + 1] != "after_move:filepath":
        sys.exit("Expected a final media path")
    flag = "-o" if "-o" in argv else "--output"
    if flag not in argv:
        sys.exit("Missing output template")
    template = Path(argv[argv.index(flag) + 1])
    if not template.is_absolute() or template.name != "media.%(ext)s":
        sys.exit("Expected an absolute media.%(ext)s template")
    # Only create files within this test's temporary directory.
    if not template.resolve().is_relative_to(root):
        sys.exit("Refusing to create files outside the test")
    template.parent.mkdir(parents=True, exist_ok=True)
    output = template.with_name("media.mkv")
    if media_id in feed.get("fail", []):
        output.with_suffix(".mkv.part").write_bytes(b"partial")
        sys.exit("Simulated interrupted transfer")
    output.write_bytes((media_id + "\n").encode("ascii") * 1024)
    print(output)


if __name__ == "__main__":
    run()
