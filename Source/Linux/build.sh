#!/bin/sh
set -eu
cd "$(dirname "$0")"
umask 022
export PYTHONHASHSEED=0
export SOURCE_DATE_EPOCH="${SOURCE_DATE_EPOCH:-1704067200}"

/usr/bin/python3 -B -s -P - <<'PY'
from pathlib import Path
import py_compile
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory

if sys.implementation.name != "cpython" or sys.version_info[:2] != (3, 12):
    raise SystemExit("Build with Ubuntu 24.04 system CPython 3.12")
if subprocess.check_output(["dpkg", "--print-architecture"], text=True).strip() != "amd64":
    raise SystemExit("Build on amd64")

version = "0.1.0"
dist = Path.cwd().parents[1] / "dist"
dist.mkdir(exist_ok=True)
output = dist / f"RipStream-Linux-{version}-amd64.deb"

with TemporaryDirectory(dir=dist) as tmp:
    root = Path(tmp) / "package"
    app = root / "usr/lib/ripstream"
    desktop = root / "usr/share/applications/ripstream.desktop"
    icon = root / "usr/share/icons/hicolor/128x128/apps/ripstream.png"
    for folder in (app, desktop.parent, icon.parent, root / "usr/bin", root / "DEBIAN"):
        folder.mkdir(parents=True)

    for name in ("engine", "ripstream"):
        py_compile.compile(
            f"{name}.py", cfile=str(app / f"{name}.pyc"),
            dfile=f"{name}.py", doraise=True,
            invalidation_mode=py_compile.PycInvalidationMode.UNCHECKED_HASH,
        )
    shutil.copyfile("style.css", app / "style.css")
    shutil.copyfile("../Manual/logo.png", app / "logo.png")
    shutil.copyfile(app / "logo.png", icon)

    wrapper = root / "usr/bin/ripstream"
    wrapper.write_text("""#!/bin/sh
exec /usr/bin/python3 -E -s -B /usr/lib/ripstream/ripstream.pyc "$@"
""")
    wrapper.chmod(0o755)
    desktop.write_text("""[Desktop Entry]
Type=Application
Name=RipStream
Comment=Convert local media to MP3 or MP4
Exec=ripstream
Icon=ripstream
Terminal=false
Categories=AudioVideo;AudioVideoEditing;
""")
    subprocess.run(["desktop-file-validate", desktop], check=True)
    (root / "DEBIAN/control").write_text(f"""Package: ripstream
Version: {version}
Architecture: amd64
Section: video
Priority: optional
Maintainer: RipStream <ripstream@example.invalid>
Depends: python3 (>= 3.12), python3 (<< 3.13), python3-gi, gir1.2-gtk-3.0, ffmpeg
Description: Local audio and video converter
 Export local recordings as MP3 audio or MP4 video using GTK and FFmpeg.
""")
    archive = Path(tmp) / output.name
    subprocess.run(["dpkg-deb", "--root-owner-group", "--build", root, archive], check=True)
    archive.replace(output)
    print(output)
PY
