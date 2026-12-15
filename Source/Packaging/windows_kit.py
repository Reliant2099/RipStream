"""Build a local, unsigned candidate from a fresh build directory. Never publish."""
import argparse
import hashlib
import re
from pathlib import Path
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "Source" / "Windows"
TOOLS = ROOT / "Apps" / "Windows" / "tools"
PROGRAMS = {"deno.exe", "ffmpeg.exe", "ffprobe.exe", "yt-dlp.exe"}
NOTICES = ("deno-LICENSE.txt", "codexffmpeg-LICENSE.txt", "yt-dlp-LICENSE.txt")
PLAYER = ("Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.Wpf.dll",
          "WebView2Loader.dll", "RipStream.WatchPlayer.dll", "WebView2-LICENSE.txt")
SAMPLES = ("ten-songs.tsv", "playlist-review.tsv", "apple-music.txt", "spotify-playlists.json")


def digest(file):
    with file.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def plain(file):
    if file.resolve() != file.absolute() or not file.is_file() or not file.stat().st_size:
        raise ValueError(f"Missing, empty or redirected file: {file.name}")
    return file


def checked_tools():
    notice = SOURCE / "Components.txt"
    pins = dict(re.findall(r"^([\w.-]+\.exe)\s+([a-f0-9]{64})\s*$",
                           notice.read_text(encoding="utf-8"), re.MULTILINE))
    if set(pins) != PROGRAMS:
        raise ValueError("Expected four pinned media tools")
    for name, expected in pins.items():
        if digest(plain(TOOLS / name)) != expected:
            raise ValueError(f"Tool checksum mismatch: {name}")
    return {"tools/Components.txt": notice, **{
        "tools/" + name: plain(TOOLS / name) for name in (*pins, *NOTICES)
    }}


def build(directory, version, player, pdf):
    if not re.fullmatch(r"\d+\.\d+\.\d+", version):
        raise ValueError("Expected a three-part Windows version")
    files = checked_tools()
    if not (SOURCE / "Components.txt").read_text(encoding="utf-8").startswith(f"RipStream {version} "):
        raise ValueError("Component guide does not match EXE version")
    files["RipStream.exe"] = directory / "bin" / "RipStream.exe"
    if player:
        files.update({name: directory / "bin" / name for name in PLAYER})
    files["Samples/Sample clip.mp4"] = ROOT / "Source/Manual/sample.mp4"
    files.update({"Samples/" + name: SOURCE / "tests/fixtures" / name for name in SAMPLES})
    files["RipStream User Manual.html"] = directory / "RipStream User Manual.html"
    if pdf:
        files["RipStream User Manual.pdf"] = directory / "proof.pdf"
    files["START HERE.txt"] = SOURCE.parent / "Packaging" / "windows-start.txt"
    files["Privacy.md"] = ROOT / "PRIVACY.md"
    for file in files.values():
        plain(file)
    target = directory / f"RipStream-Windows-x64-{version}-local.zip"
    hashes = {name: digest(path) for name, path in sorted(files.items())}
    listing = "".join(f"{value}  {name}\n" for name, value in hashes.items())
    with ZipFile(target, "x", compression=ZIP_DEFLATED, compresslevel=3) as archive:
        for name in hashes:
            archive.write(files[name], "RipStream/" + name)
        archive.writestr(ZipInfo("RipStream/CONTENTS.sha256"), listing.encode())
    # Reopen the delivered bytes, verify the exact set and copy only the known paths.
    with ZipFile(target) as archive:
        expected = {"RipStream/" + name for name in (*hashes, "CONTENTS.sha256")}
        if set(archive.namelist()) != expected or len(archive.namelist()) != len(expected):
            raise ValueError("Unexpected archive contents")
        if archive.read("RipStream/CONTENTS.sha256") != listing.encode():
            raise ValueError("Archive inventory mismatch")
        for name, check in hashes.items():
            with archive.open("RipStream/" + name) as stream:
                if hashlib.file_digest(stream, "sha256").hexdigest() != check:
                    raise ValueError(f"Corrupted ZIP member: {name}")
        archive.extractall(directory / "installed")
    print(f"{target.name} verified {len(hashes)} files")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--version")
    parser.add_argument("--player", action="store_true")
    parser.add_argument("--pdf", action="store_true")
    args = parser.parse_args()
    if args.version:
        build(args.directory, args.version, args.player, args.pdf)
    else:
        checked_tools()
        print("Verified the four tool hashes before running media tests.")
