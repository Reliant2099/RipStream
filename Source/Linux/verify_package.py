"""Exercise a trusted 0.1.1 DEB in a disposable profile, without installing it."""
import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import platform
import shutil
import subprocess
import sys
import tarfile
from tempfile import TemporaryDirectory
import threading
import time
from unittest.mock import patch


FILES = {
    "usr/bin/ripstream", "usr/share/applications/ripstream.desktop",
    "usr/share/icons/hicolor/128x128/apps/ripstream.png",
    "usr/lib/ripstream/engine.pyc", "usr/lib/ripstream/links.pyc", "usr/lib/ripstream/ripstream.pyc",
    "usr/lib/ripstream/logo.png", "usr/lib/ripstream/style.css",
}
URL = "https://youtu.be/vid00000001?si=remove-this"


def check(ok, message):
    if not ok:
        raise ValueError(message)


def members(deb, control):
    if sys.platform == "linux":
        flag = "--ctrl-tarfile" if control else "--fsys-tarfile"
        command = ["dpkg-deb", flag, deb]
    else:
        # Windows ships bsdtar, which supports ar containers.
        command = ["tar.exe", "-xOf", deb, "control.tar.xz" if control else "data.tar.xz"]
    stream = io.BytesIO(subprocess.check_output(command, timeout=30))
    expected = {"control", "md5sums"} if control else FILES
    result = {}
    with tarfile.open(fileobj=stream, mode="r:*") as archive:
        for entry in archive:
            name = entry.name.removeprefix("./")
            check(entry.uid == entry.gid == 0, "Unexpected file ownership")
            if entry.isdir():
                check(name == "." or any(path.startswith(name + "/") for path in expected),
                      "Unexpected package directory")
                continue
            check(entry.isfile() and name in expected and name not in result, "Unexpected package member")
            check(entry.mode == (0o755 if name == "usr/bin/ripstream" else 0o644), "Unexpected file mode")
            result[name] = archive.extractfile(entry).read()
    check(result.keys() == expected, "Incomplete package")
    return result


def unpack(deb, root, installed):
    metadata = members(deb, True)
    fields = metadata["control"].decode().splitlines()
    for field in ("Package: ripstream", "Version: 0.1.1", "Architecture: amd64"):
        check(field in fields, "Expected " + field)
    files = members(deb, False)
    manifest = {hashlib.md5(body, usedforsecurity=False).hexdigest() + "  " + name
                for name, body in files.items()}
    check(manifest == set(metadata["md5sums"].decode().splitlines()), "File manifest mismatch")
    if sys.platform == "linux":
        if installed:
            status = subprocess.check_output(
                ["dpkg-query", "-W", "-f=${Status} ${Version} ${Architecture}", "ripstream"],
                text=True, timeout=10)
            check(status == "install ok installed 0.1.1 amd64", "Installed package identity mismatch")
        else:
            subprocess.run(["dpkg-deb", "--extract", deb, root], check=True, timeout=30)
        launcher = root / "usr/bin/ripstream"
        check(os.access(launcher, os.X_OK), "Launcher is not executable")
        subprocess.run(["/bin/sh", "-n", launcher], check=True, timeout=10)
        subprocess.run(["desktop-file-validate", root / "usr/share/applications/ripstream.desktop"],
                       check=True, timeout=10)
    else:
        for name, body in files.items():
            dest = root / name
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_bytes(body)
    for name, body in files.items():
        path = root / name
        check(not path.is_symlink() and path.read_bytes() == body, f"Package mismatch for {name}")
    print("PASS metadata, ownership, permissions and eight package files")


def check_launcher():
    # Only for a verified installation. The candidate's launcher uses an absolute
    # /usr path, so invoking it directly from a staging directory would be wrong.
    with subprocess.Popen(["/usr/bin/ripstream"], stdin=subprocess.DEVNULL) as child:
        try:
            child.wait(timeout=2)
        except subprocess.TimeoutExpired:
            child.terminate()
            try:
                child.wait(timeout=5)
            except subprocess.TimeoutExpired:
                child.kill()
                raise
        else:
            raise ValueError("The installed launcher exited before the window check")
    print("PASS installed launcher startup")


def check_output(path, codecs):
    data = subprocess.check_output(["ffprobe", "-v", "error", "-show_entries", "stream=codec_name,duration",
                                    "-of", "json", path], timeout=15)
    streams = json.loads(data)["streams"]
    check([s["codec_name"] for s in streams] == codecs, "Unexpected output codecs")
    check(all(abs(float(s["duration"]) - 2) < 0.2 for s in streams), "Unexpected output duration")


def gtk_test(app_dir, folder, sample, calls):
    import ripstream as ui
    check(Path(ui.__file__) == app_dir / "ripstream.pyc", "Loaded the wrong GTK app")
    check(ui.Gtk.init_check()[0], "Run under xvfb-run or a disposable graphical session")
    ui.install_style()
    app = ui.Converter()

    def convert(codecs):
        check(app.destination.resolve().is_relative_to(folder), "Destination outside test profile")
        check(app.action.get_sensitive(), "Conversion disabled")
        app.action.clicked()
        deadline = time.monotonic() + 30
        while app.cancel_event is not None:
            if time.monotonic() >= deadline:
                app.cancel_event.set()
                raise TimeoutError("GTK conversion timed out")
            ui.GLib.MainContext.default().iteration(False)
            time.sleep(0.01)
        check(app.reveal.get_visible() and app.bar.get_fraction() == 1, app.status.get_text())
        check_output(app.destination, codecs)

    try:
        app.show_all()
        app.select_source(sample)
        app.mp3.clicked()
        convert(["mp3"])
        before = len(calls)
        app.online.clicked()
        app.link.set_text("https://example.invalid/no")
        check(not app.action.get_sensitive(), "Unsupported link enabled")
        app.link.set_text(URL)
        app.mp4.clicked()
        check(len(calls) == before, "A download started while editing")
        convert(["h264", "aac"])
        check(len(calls) == before + 1, "Expected exactly one simulated provider request")
        app.local.clicked()
        check(app.source == sample, "Switching modes lost the local selection")
    finally:
        app.destroy()
    print("PASS packaged GTK local MP3, public-link MP4 and mode switching")


def exercise(app_dir, folder, engine_only):
    sys.path.insert(0, str(app_dir))
    import engine
    import links
    check(Path(engine.__file__) == app_dir / "engine.pyc" and Path(links.__file__) == app_dir / "links.pyc",
          "Expected the packaged modules")
    sample = folder / "Test clip.mp4"
    subprocess.run(["ffmpeg", "-nostdin", "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=160x90:r=24",
                    "-f", "lavfi", "-i", "sine=frequency=440", "-t", "2", "-c:v", "libx264",
                    "-pix_fmt", "yuv420p", "-c:a", "aac", sample], check=True, timeout=30)
    original = sample.read_bytes()
    calls = []
    run = engine._run
    which = shutil.which

    def lookup(name, *args, **kwargs):
        return str(folder / "mock-provider") if name == "yt-dlp" else which(name, *args, **kwargs)

    def offline(command, work, cancel, on_line, *, download=False):
        check(work.resolve().is_relative_to(folder), "Unexpected staging directory")
        if not download:
            check(command[0] in ("ffmpeg", "ffprobe"), "Unexpected program")
            return run(command, work, cancel, on_line)
        check(command[-2:] == ["--", "https://www.youtube.com/watch?v=vid00000001"], "Unexpected URL")
        check(all(opt in command for opt in ("--ignore-config", "--no-cookies", "--no-cookies-from-browser",
                                              "--no-playlist", "--no-plugin-dirs")), "Unsafe download options")
        calls.append(command)
        shutil.copyfile(sample, work / "source.mp4")

    with patch.object(engine.shutil, "which", lookup), patch.object(engine, "_run", offline):
        for source, name, codecs in ((sample, "local.mp4", ["h264", "aac"]), (URL, "link.mp3", ["mp3"])):
            result = folder / name
            progress = []
            engine.export(source, result, threading.Event(), progress.append)
            check(progress[-1] == 1, "Export did not complete")
            check_output(result, codecs)
            saved = result.read_bytes()
            try:
                engine.export(source, result, threading.Event(), progress.append)
            except engine.ExportError:
                pass
            else:
                raise ValueError("Conversion overwrote an existing destination")
            check(result.read_bytes() == saved, "Destination changed")
        check(len(calls) == 1, "Expected one simulated download across collision checks")
        print("PASS packaged engine local MP4, public-link MP3, codecs, durations and collision handling")
        if not engine_only:
            gtk_test(app_dir, folder, sample, calls)
    check(sample.read_bytes() == original and not list(folder.rglob(".ripstream-*")), "Unexpected file changes")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("deb", type=Path, help="Trusted local candidate package")
    parser.add_argument("--installed", action="store_true", help="Check the existing installation against this DEB")
    parser.add_argument("--engine-only", action="store_true", help="Skip GTK, including on a Windows build machine")
    parser.add_argument("--sha256", help="Reject a different package before loading code")
    args = parser.parse_args()
    check(sys.implementation.name == "cpython" and sys.version_info[:2] == (3, 12), "Use CPython 3.12")
    if sys.platform == "linux":
        check(platform.machine() == "x86_64" and os.geteuid() != 0, "Run unprivileged on Ubuntu amd64")
    elif not (os.name == "nt" and args.engine_only and not args.installed):
        parser.error("Use Ubuntu 24.04 amd64, or --engine-only on Windows")
    deb = args.deb.resolve(strict=True)
    digest = hashlib.sha256(deb.read_bytes()).hexdigest()
    check(args.sha256 is None or args.sha256.lower() == digest, "SHA-256 mismatch")
    print("SHA-256", digest)
    with TemporaryDirectory(prefix="ripstream-check-") as tmp:
        folder = Path(tmp).resolve()
        root = Path("/") if args.installed else folder / "package"
        unpack(deb, root, args.installed)
        for key in ("HOME", "XDG_CONFIG_HOME", "XDG_CACHE_HOME", "XDG_DATA_HOME", "XDG_RUNTIME_DIR"):
            directory = folder / key
            directory.mkdir(mode=0o700)
            os.environ[key] = str(directory)
        os.environ.update(GSETTINGS_BACKEND="memory", NO_AT_BRIDGE="1", GTK_USE_PORTAL="0")
        if args.installed and not args.engine_only:
            check_launcher()
        exercise(root / "usr/lib/ripstream", folder, args.engine_only)
    print("PASS isolated offline package verification")


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, tarfile.TarError, subprocess.SubprocessError) as error:
        sys.exit(f"Package verification failed. {error}")
