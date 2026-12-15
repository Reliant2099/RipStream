"""Build an isolated local installer or a public installer with direct tool downloads."""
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


def payload(candidate, folder, *, public=False, manual=None):
    sums = hashes((candidate / "SHA256SUMS.txt").read_bytes())
    bundle, = candidate.glob("RipStream-Windows-x64-*-local.zip")
    if sums.get(bundle.name) != kit.digest(kit.plain(bundle)):
        raise ValueError("The Windows candidate did not pass checksum verification")
    files = {"RipStream.exe", "RipStream User Manual.html", "RipStream User Manual.pdf",
             "START HERE.txt", "Privacy.md", "Samples/Sample clip.mp4", *kit.PLAYER,
             *("tools/" + name for name in (*kit.PROGRAMS, *kit.NOTICES, "Components.txt"))}
    with ZipFile(bundle) as archive:
        contents = archive.read("RipStream/CONTENTS.sha256")
        pins = hashes(contents)
        if set(pins) != files or sorted(archive.namelist()) != sorted(
                "RipStream/" + name for name in (*files, "CONTENTS.sha256")):
            raise ValueError("Expected one complete Windows ZIP with manual, player and tools")
        for name in files:
            if public and (name in kit.PLAYER or name.startswith("tools/") and name.endswith(".exe")):
                continue
            dest = folder / name
            dest.parent.mkdir(parents=True, exist_ok=True)
            with archive.open("RipStream/" + name) as src, dest.open("xb") as out:
                shutil.copyfileobj(src, out)
            if kit.digest(dest) != pins[name]:
                raise ValueError("Bad file in ZIP: " + name)
    if public:
        for name in kit.PLAYER:
            del pins[name]
        for name in kit.PROGRAMS:
            value = kit.digest(kit.plain(kit.TOOLS / name))
            if pins["tools/" + name] != value:
                raise ValueError("Candidate tool differs from the checked upstream build")
        kit.checked_tools()
        replacements = {
            "START HERE.txt": HERE / "windows-public-start.txt",
            "Privacy.md": kit.ROOT / "PRIVACY.md",
        }
        if manual:
            replacements["RipStream User Manual.html"] = manual / "RipStream User Manual.html"
            replacements["RipStream User Manual.pdf"] = manual / "proof.pdf"
        for name, source in replacements.items():
            shutil.copyfile(kit.plain(source), folder / name)
            pins[name] = kit.digest(source)
            if pins[name] != kit.digest(folder / name):
                raise ValueError("Public document changed during copy")
        contents = "".join(f"{pins[name]}  {name}\n" for name in sorted(pins)).encode("ascii")
    (folder / "CONTENTS.sha256").write_bytes(contents)
    (folder / "RipStream.install").write_bytes(MARKER)
    return {**pins, "CONTENTS.sha256": hashlib.sha256(contents).hexdigest(),
            "RipStream.install": hashlib.sha256(MARKER).hexdigest()}


def compile_setup(compiler, folder, output, trial=False, public=False):
    output.mkdir()
    script = folder / "RipStream.iss"
    subprocess.run([compiler, "/Qp", "/O" + str(output),
                    "/DPayload=" + str(folder / "payload"),
                    "/DAppIcon=" + str(folder / "RipStream.ico"),
                    "/DArtwork=" + str(folder / "art.png"),
                    "/DSmallArt=" + str(HERE.parent / "Manual/logo.png"),
                    *(["/DTrial"] if trial else []), *(["/DOnline"] if public else []),
                    script], check=True, stdout=subprocess.PIPE)
    exe, = output.glob("*.exe")
    return exe


def trial_install(exe, pins, public=False):
    target = exe.parent / "Trial install"
    opts = ["/SP-", "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART"]
    target.mkdir()
    sentinel = target / "sample-owned-by-user.txt"
    sentinel.write_bytes(b"keep this file")
    blocked = subprocess.run([exe, *opts], timeout=120)
    if not blocked.returncode or list(target.iterdir()) != [sentinel]:
        raise AssertionError("Did not protect a non-empty destination")
    sentinel.unlink()
    if public:
        denied = subprocess.run([exe, *opts], timeout=120)
        if not denied.returncode or list(target.iterdir()):
            raise AssertionError("Silent installation did not require download permission")
        print("PASS silent installation without download consent stopped before installation")
    for i in range(2):
        # The repair must reuse the previously verified tools without network permission.
        log = exe.parent / ("trial-%d.log" % i)
        trial = subprocess.run([exe, *opts, "/TASKS=desktopicon,sample", f"/LOG={log}",
                               *(["/DOWNLOADTOOLS=1"] if public and not i else [])], timeout=600)
        if trial.returncode:
            if log.is_file():
                print(log.read_text(encoding="utf-8-sig", errors="replace")[-1800:])
            trial.check_returncode()
        for name, digest in pins.items():
            if kit.digest(target / name) != digest:
                raise AssertionError("Bad installed file: " + name)
        env = os.environ.copy()
        env.pop("PSMODULEPATH", None)
        subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File",
                        HERE / "test_shortcuts.ps1", target / "QA/Menu", target], check=True, env=env)
        for link in ("Menu/RipStream samples", "Desktop/RipStream"):
            if not (target / "QA" / (link + ".lnk")).is_file():
                raise AssertionError("Missing shortcut: " + link)
        if i == 0:
            # A repair or upgrade must leave extra samples from earlier installs alone.
            sentinel = target / "Samples" / sentinel.name
            sentinel.write_bytes(b"keep this file")
            (target / "Samples/Sample clip.mp4").write_bytes(b"simulate damaged installation")
    uninstall, = target.glob("unins*.exe")
    subprocess.run([uninstall, *opts], check=True, timeout=150)
    if sentinel.read_bytes() != b"keep this file" or any((target / name).exists() for name in pins):
        raise AssertionError("Uninstall did not preserve only user files")
    if list((target / "QA").rglob("*.lnk")):
        raise AssertionError("Leftover shortcuts")
    print("PASS isolated setup, nonempty folder guard, %d hashes, shortcuts, repair and uninstall" % len(pins))


def prepare_online(work, pins, inc):
    framework = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319"
    subprocess.run([framework / "csc.exe", "/nologo", "/platform:x64", "/optimize+",
                    "/r:System.IO.Compression.dll", "/out:" + str(work / "UnpackTools.exe"),
                    HERE / "UnpackTools.cs"], check=True)
    shutil.copyfile(HERE / "public-tools.iss", work / "public-tools.iss")
    inc.write('Source: "UnpackTools.exe"; Flags: dontcopy\n')
    macros = {"yt-dlp.exe": "Yt", "deno.exe": "Deno", "ffmpeg.exe": "FFmpeg", "ffprobe.exe": "FFprobe"}
    if set(macros) != kit.PROGRAMS:
        raise ValueError("Unexpected media tool inventory")
    with (work / "ToolPins.iss").open("x", encoding="ascii") as include:
        for name, macro in macros.items():
            digest = pins["tools/" + name]
            include.write(f'#define {macro}Hash "{digest}"\n')
            size = (kit.TOOLS / name).stat().st_size
            inc.write(f'Source: "{{tmp}}\\{name}"; DestDir: "{{app}}\\tools"; '
                      f'ExternalSize: {size}; Hash: "{digest}"; Flags: external ignoreversion\n')


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("candidate", type=Path)
    p.add_argument("--compiler", type=Path, required=True)
    p.add_argument("--public", action="store_true", help="Omit player and tools, test direct upstream downloads")
    p.add_argument("--manual", type=Path, help="Verified refreshed HTML and PDF for the public build")
    p.add_argument("--output", type=Path, help="New output directory")
    args = p.parse_args()
    if args.manual and not args.public:
        p.error("--manual requires --public")
    compiler = args.compiler.resolve(strict=True)
    if kit.digest(compiler) != ISCC:
        raise ValueError("Use the verified Inno Setup 7.1.1 x64 compiler")
    candidate = args.candidate.resolve(strict=True)
    out = args.output or candidate / ("public-setup" if args.public else "setup")
    if out.exists():
        raise FileExistsError(out)
    with tempfile.TemporaryDirectory(prefix="RipStreamSetup-") as path:
        work = Path(path)
        pins = payload(candidate, work / "payload", public=args.public, manual=args.manual)
        shutil.copyfile(HERE / "RipStream.iss", work / "RipStream.iss")
        shutil.copyfile(candidate / "obj/RipStream.ico", work / "RipStream.ico")
        env = os.environ.copy()
        env.pop("PSMODULEPATH", None)
        subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File",
                        HERE / "setup-art.ps1", work / "art.png"], check=True, env=env)
        with (work / "payload.iss").open("w", encoding="ascii") as inc:
            if args.public:
                prepare_online(work, pins, inc)
            for name in sorted(pins):
                if args.public and name in {"tools/" + tool for tool in kit.PROGRAMS}:
                    continue
                src = str(Path("payload") / name)
                sub = str(Path(name).parent)
                dest = "{app}" if sub == "." else "{app}\\" + sub
                inc.write(f'Source: "{src}"; DestDir: "{dest}"; Flags: ignoreversion\n')
        trial_install(compile_setup(compiler, work, work / "test", True, args.public), pins, args.public)
        package = compile_setup(compiler, work, work / "setup", public=args.public)
        if args.public and package.stat().st_size > 20_000_000:
            raise ValueError("Unexpected public installer size")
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
