"""Compile RipStream Setup from a verified, complete Windows candidate."""
import argparse
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
from zipfile import ZipFile

import windows_kit as kit
from upgrade_kit import hashes

HERE = Path(__file__).resolve().parent
ISCC = "e0f9f1dc32032650c6629f6dee41eb6d20ba140e4e3c07c25d8a24f9ba781644"
MARKER = b"RipStream.Desktop\r\n"


def payload(candidate, folder):
    sums = hashes((candidate / "SHA256SUMS.txt").read_bytes())
    bundle, = candidate.glob("RipStream-Windows-x64-*-local.zip")
    if sums.get(bundle.name) != kit.digest(kit.plain(bundle)):
        raise ValueError("The Windows candidate did not pass checksum verification")
    files = {"RipStream.exe", "RipStream User Manual.html", "RipStream User Manual.pdf",
             "START HERE.txt", "Privacy.md", "Samples/Sample clip.mp4", *kit.PLAYER,
             *("Samples/" + name for name in kit.SAMPLES),
             *("tools/" + name for name in (*kit.PROGRAMS, *kit.NOTICES, "Components.txt"))}
    with ZipFile(bundle) as archive:
        contents = archive.read("RipStream/CONTENTS.sha256")
        pins = hashes(contents)
        if set(pins) != files or sorted(archive.namelist()) != sorted(
                "RipStream/" + name for name in (*files, "CONTENTS.sha256")):
            raise ValueError("Expected one complete Windows ZIP with manual, player and tools")
        for name in files:
            dest = folder / name
            dest.parent.mkdir(parents=True, exist_ok=True)
            with archive.open("RipStream/" + name) as src, dest.open("xb") as out:
                shutil.copyfileobj(src, out)
            if kit.digest(dest) != pins[name]:
                raise ValueError("Bad file in ZIP: " + name)
    (folder / "CONTENTS.sha256").write_bytes(contents)
    (folder / "RipStream.install").write_bytes(MARKER)
    return {**pins, "CONTENTS.sha256": hashlib.sha256(contents).hexdigest(),
            "RipStream.install": hashlib.sha256(MARKER).hexdigest()}


def compile_setup(compiler, folder, output, trial=False):
    output.mkdir()
    script = folder / "RipStream.iss"
    subprocess.run([compiler, "/Qp", "/O" + str(output),
                    "/DPayload=" + str(folder / "payload"),
                    "/DAppIcon=" + str(folder / "RipStream.ico"),
                    "/DArtwork=" + str(folder / "art.png"),
                    "/DSmallArt=" + str(HERE.parent / "Manual/logo.png"),
                    *(["/DTrial"] if trial else []), script], check=True, stdout=subprocess.PIPE)
    exe, = output.glob("*.exe")
    return exe


def trial_install(exe, pins):
    target = exe.parent / "Trial install"
    opts = ["/SP-", "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART"]
    target.mkdir()
    sentinel = target / "sample-owned-by-user.txt"
    sentinel.write_bytes(b"keep this file")
    blocked = subprocess.run([exe, *opts], timeout=120)
    if not blocked.returncode or list(target.iterdir()) != [sentinel]:
        raise AssertionError("Did not protect a non-empty destination")
    sentinel.unlink()
    for i in range(2):
        subprocess.run([exe, *opts, "/TASKS=desktopicon,sample"], check=True, timeout=180)
        for name, digest in pins.items():
            if kit.digest(target / name) != digest:
                raise AssertionError("Bad installed file: " + name)
        for link in ("Menu/RipStream", "Menu/RipStream user manual", "Menu/RipStream samples", "Desktop/RipStream"):
            if not (target / "QA" / (link + ".lnk")).is_file():
                raise AssertionError("Missing shortcut: " + link)
        if i == 0:
            sentinel.write_bytes(b"keep this file")
            (target / "Samples/Sample clip.mp4").write_bytes(b"simulate damaged installation")
    uninstall, = target.glob("unins*.exe")
    subprocess.run([uninstall, *opts], check=True, timeout=150)
    if sentinel.read_bytes() != b"keep this file" or any((target / name).exists() for name in pins):
        raise AssertionError("Uninstall did not preserve only user files")
    if list((target / "QA").rglob("*.lnk")):
        raise AssertionError("Leftover shortcuts")
    print("PASS isolated setup, nonempty folder guard, %d hashes, shortcuts, repair and uninstall" % len(pins))


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("candidate", type=Path)
    p.add_argument("--compiler", type=Path, required=True)
    args = p.parse_args()
    compiler = args.compiler.resolve(strict=True)
    if kit.digest(compiler) != ISCC:
        raise ValueError("Use the verified Inno Setup 7.1.1 x64 compiler")
    candidate = args.candidate.resolve(strict=True)
    out = candidate / "setup"
    if out.exists():
        raise FileExistsError(out)
    with tempfile.TemporaryDirectory(prefix="RipStreamSetup-") as path:
        work = Path(path)
        pins = payload(candidate, work / "payload")
        shutil.copyfile(HERE / "RipStream.iss", work / "RipStream.iss")
        shutil.copyfile(candidate / "obj/RipStream.ico", work / "RipStream.ico")
        env = os.environ.copy()
        env.pop("PSMODULEPATH", None)
        subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File",
                        HERE / "setup-art.ps1", work / "art.png"], check=True, env=env)
        with (work / "payload.iss").open("w", encoding="ascii") as inc:
            for name in sorted(pins):
                src = str(Path("payload") / name)
                sub = str(Path(name).parent)
                dest = "{app}" if sub == "." else "{app}\\" + sub
                inc.write(f'Source: "{src}"; DestDir: "{dest}"; Flags: ignoreversion\n')
        trial_install(compile_setup(compiler, work, work / "test", True), pins)
        package = compile_setup(compiler, work, work / "setup")
        out.mkdir()
        final = out / package.name
        shutil.copyfile(package, final)
        digest = kit.digest(final)
        if digest != kit.digest(package):
            raise ValueError("Installer changed during copy")
        (out / "SHA256SUMS.txt").write_text(f"{digest}  {final.name}\n", encoding="ascii")
        print("Setup verified", final, digest)


if __name__ == "__main__":
    main()
