"""Build the Ubuntu package with dpkg-deb or assemble a portable test DEB."""
import argparse
import hashlib
import io
import os
from pathlib import Path
import py_compile
import subprocess
import sys
import tarfile
from tempfile import TemporaryDirectory

from deb_control import package_control


HERE = Path(__file__).resolve().parent
VERSION = "0.1.1"
NAME = f"RipStream-Linux-{VERSION}-amd64.deb"
LAUNCHER = b"""#!/bin/sh
exec /usr/bin/python3 -E -s -B /usr/lib/ripstream/ripstream.pyc "$@"
"""
DESKTOP = b"""[Desktop Entry]
Type=Application
Name=RipStream
Comment=Convert recordings and public videos to MP3 or MP4
Exec=ripstream
Icon=ripstream
Terminal=false
Categories=AudioVideo;AudioVideoEditing;
"""


def payload(work, control):
    """Both builders use exactly the same bytes and permissions."""
    logo = (HERE.parent / "Manual/logo.png").read_bytes()
    data = {
        "usr/bin/ripstream": (0o755, LAUNCHER),
        "usr/share/applications/ripstream.desktop": (0o644, DESKTOP),
        "usr/share/icons/hicolor/128x128/apps/ripstream.png": (0o644, logo),
        "usr/lib/ripstream/logo.png": (0o644, logo),
        "usr/lib/ripstream/style.css": (0o644, (HERE / "style.css").read_text(encoding="utf-8").encode()),
    }
    for name in ("engine", "links", "ripstream"):
        # Normalize checkout line endings and avoid storing the local source path.
        source = work / f"{name}.py"
        source.write_bytes((HERE / source.name).read_text(encoding="utf-8").encode())
        output = source.with_suffix(".pyc")
        py_compile.compile(str(source), cfile=str(output), dfile=source.name, doraise=True,
                           invalidation_mode=py_compile.PycInvalidationMode.UNCHECKED_HASH)
        data["usr/lib/ripstream/" + output.name] = (0o644, output.read_bytes())
    # Debian's installed-file manifest is distinct from the package's SHA-256.
    sums = "".join(f"{hashlib.md5(body, usedforsecurity=False).hexdigest()}  {path}\n"
                   for path, (_, body) in sorted(data.items()))
    return {"control": (0o644, control.encode()), "md5sums": (0o644, sums.encode())}, data


def tar_bytes(files, epoch):
    output = io.BytesIO()
    with tarfile.open(fileobj=output, mode="w:xz", format=tarfile.USTAR_FORMAT) as archive:
        parents = {folder.as_posix() for path in files for folder in Path(path).parents}
        for name in sorted(parents | files.keys()):
            mode, body = files.get(name, (0o755, b""))
            entry = tarfile.TarInfo("." if name == "." else "./" + name)
            entry.mode, entry.mtime, entry.size = mode, epoch, len(body)
            entry.uname = entry.gname = "root"
            if name in parents:
                entry.type = tarfile.DIRTYPE
            archive.addfile(entry, io.BytesIO(body))
    return output.getvalue()


def portable(target, metadata, data):
    """Debian binary package v2.0, three ar members with even-byte alignment."""
    epoch = int(os.environ.get("SOURCE_DATE_EPOCH", "1704067200"))
    with target.open("xb") as archive:
        archive.write(b"!<arch>\n")
        for name, body in (("debian-binary", b"2.0\n"), ("control.tar.xz", tar_bytes(metadata, epoch)),
                           ("data.tar.xz", tar_bytes(data, epoch))):
            header = f"{name:<16}{epoch:<12}{0:<6}{0:<6}{'100644':<8}{len(body):<10}\x60\n"
            if len(header) != 60:
                raise ValueError("Invalid ar header")
            archive.write(header.encode("ascii") + body)
            if len(body) % 2:
                archive.write(b"\n")


def native(target, metadata, data):
    if subprocess.check_output(["dpkg", "--print-architecture"], text=True).strip() != "amd64":
        raise ValueError("Build on amd64")
    root = target.parent / "package"
    for base, files in ((root / "DEBIAN", metadata), (root, data)):
        for name, (mode, body) in files.items():
            path = base / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(body)
            path.chmod(mode)
    subprocess.run(["desktop-file-validate", root / "usr/share/applications/ripstream.desktop"], check=True)
    subprocess.run(["dpkg-deb", "-Zxz", "--root-owner-group", "--build", root, target], check=True)
    subprocess.run(["dpkg-deb", "--info", target], check=True)


def verify(target, metadata, data):
    """Read back the archive and compare every installed path, permission and byte."""
    with target.open("rb") as archive:
        if archive.read(8) != b"!<arch>\n":
            raise ValueError("Missing ar signature")
        for name, expected in (("debian-binary", None), ("control.tar.xz", metadata), ("data.tar.xz", data)):
            header = archive.read(60)
            if (header[:16].strip().rstrip(b"/") != name.encode()
                    or header[58:] != b"\x60\n"):
                raise ValueError(f"Invalid {name} member")
            size = int(header[48:58])
            body = archive.read(size)
            if len(body) != size or (size % 2 and archive.read(1) != b"\n"):
                raise ValueError(f"Truncated {name}")
            if expected is None:
                if body != b"2.0\n":
                    raise ValueError("Unexpected package version")
                continue
            actual = {}
            with tarfile.open(fileobj=io.BytesIO(body), mode="r:xz") as contents:
                for member in contents:
                    path = member.name.removeprefix("./")
                    if member.uid or member.gid or path in actual:
                        raise ValueError("Unexpected ownership or duplicate path")
                    if member.isdir() and member.mode == 0o755:
                        continue
                    if not member.isfile():
                        raise ValueError(f"Unexpected type or directory permissions for {path}")
                    actual[path] = member.mode, contents.extractfile(member).read()
            if actual != expected:
                raise ValueError(f"Unexpected {name} contents")
        if archive.read(1):
            raise ValueError("Unexpected additional member")


def build(directory, control, *, cross=False):
    if sys.implementation.name != "cpython" or sys.version_info[:2] != (3, 12):
        raise ValueError("Build with CPython 3.12 for Ubuntu 24.04")
    directory.mkdir(parents=True, exist_ok=True)
    destination = directory / NAME
    with TemporaryDirectory(dir=directory) as tmp:
        work = Path(tmp)
        metadata, data = payload(work, control)
        target = work / NAME
        (portable if cross else native)(target, metadata, data)
        verify(target, metadata, data)
        target.replace(destination)
    return destination


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--stable", action="store_true", help="Require a monitored maintainer address")
    parser.add_argument("--portable", action="store_true", help="Build a test DEB without native package tools")
    parser.add_argument("--output", type=Path, default=HERE.parents[1] / "dist", help="Destination directory")
    args = parser.parse_args()
    try:
        control = package_control(VERSION, os.environ.get("RIPSTREAM_MAINTAINER_EMAIL"), stable=args.stable)
        output = build(args.output, control, cross=args.portable)
    except (ValueError, OSError) as error:
        parser.error(str(error))
    print(hashlib.sha256(output.read_bytes()).hexdigest(), output)
