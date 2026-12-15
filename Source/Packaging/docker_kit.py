"""Run PYTHONHASHSEED=0 python Source/Packaging/docker_kit.py in clean CPython 3.13 CI."""

import hashlib
from pathlib import Path
import py_compile
import sys
from tempfile import TemporaryDirectory
from zipfile import ZipFile, ZipInfo

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "Jellyfin"
NAME = "RipStream-Docker-0.1.0-experimental.zip"

GUIDE = """RipStream for Jellyfin 0.1.0 experimental | Private test kit

This standalone Docker Compose worker saves completed videos to a local
folder. It does not install Jellyfin, expose a port or require an API key.
Only save recordings you own or have permission to save. Keep this kit
private. The worker is compiled Python bytecode and can be reverse engineered.

First check on Linux

Use Docker Compose v2 with Linux containers on amd64 or arm64. Extract
to a new, uniquely named folder on local disk, separate from any live
deployment. Run these commands there as a nonroot user with Docker access.
The build downloads dependencies. The check validates settings offline.

    mkdir state library
    printf 'RIPSTREAM_UID=%s\\nRIPSTREAM_GID=%s\\nRIPSTREAM_LIBRARY=./library\\n' "$(id -u)" "$(id -g)" > .env
    docker compose config

Confirm the resolved user owns state and library, both are writable and
empty, and all three bind mounts point inside this test folder. Stop if
any point to existing media or another deployment.

    docker compose build
    docker compose run --rm --no-deps ripstream --check

Expect "Validated 0 subscriptions". This verifies the worker starts and
reads the empty configuration. It does not check downloads or write access.
No need to connect a server. Watch Once cleanup is off. Leave it off.

Optional single test

Open Subscriptions.html locally. Start a fresh list with one authorized
public YouTube channel and choose one recent upload. Save the result over
config/subscriptions.json. Keep credentials and existing server settings
out of this folder. Check again and expect one subscription before running
the second command, which contacts YouTube and may save a video.

    docker compose run --rm --no-deps ripstream --check
    docker compose run --rm --no-deps ripstream --once

Check library for completed files. Site restrictions can prevent downloads.
Zero recent uploads means only future uploads after the first successful
scan. Keep state for download history and use only one worker per state
folder. If you later add this test library to Jellyfin, give it read-only
access to library alone. No in-player button or live streaming is included.
For optional continuous polling every 30 minutes, run docker compose up -d.
Use docker compose logs --tail=80 ripstream to inspect and docker compose
stop to pause. Keep state, config, logs, .env and media private.
"""


def runtime_files():
    # Never read a local subscriptions file, .env, key, state or media.
    files = {
        "START HERE.txt": GUIDE,
        "config/subscriptions.json": (
            '{"interval_minutes":30,"channels":[],"watch_once":{"mode":"off"}}\n'
        ),
    }
    for name in ("Dockerfile", ".dockerignore", "compose.yaml",
                 "requirements.txt", "Subscriptions.html", ".env.example"):
        files[name] = (SOURCE / name).read_text(encoding="utf-8")

    with TemporaryDirectory() as tmp:
        for module in ("ripstream", "watch_once"):
            src = module + ".py"
            dest = module + ".pyc"
            for name in ("Dockerfile", ".dockerignore"):
                if src not in files[name]:
                    raise ValueError(f"Missing {src} in {name}")
                files[name] = files[name].replace(src, dest)
            # Adjacent sourceless modules are importable without __pycache__.
            output = Path(tmp) / dest
            py_compile.compile(
                str(SOURCE / src), cfile=str(output), dfile=src,
                doraise=True, optimize=0,
                invalidation_mode=py_compile.PycInvalidationMode.UNCHECKED_HASH,
            )
            files[dest] = output.read_bytes()
    return files


def package(target):
    files = runtime_files()
    with ZipFile(target, "x") as archive:
        for name, data in sorted(files.items()):
            entry = ZipInfo(name)
            entry.create_system = 3
            entry.external_attr = 0o100644 << 16
            archive.writestr(entry, data)
    print(target.name, hashlib.sha256(target.read_bytes()).hexdigest())


if __name__ == "__main__":
    if sys.implementation.name != "cpython" or sys.version_info[:2] != (3, 13):
        raise SystemExit("Use CPython 3.13 to match the pinned Docker image")
    package(ROOT / NAME)
