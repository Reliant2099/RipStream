"""Offline checks. Run with the candidate directory after building its upgrade ZIP."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
from tempfile import TemporaryDirectory
from zipfile import ZipFile

import upgrade_kit as kit


def check_helper(app, previous, expected_error=None):
    shell = Path(os.environ["WINDIR"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
    # Isolated, template-verified local script only. No machine or user policy changes.
    result = subprocess.run([shell, "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass",
                             "-File", app / "Copy-Tools.ps1", "-PreviousFolder", previous],
                            capture_output=True, timeout=120)
    if expected_error is None:
        if result.returncode:
            raise RuntimeError(result.stderr.decode(errors="replace"))
    elif not result.returncode or expected_error.encode() not in result.stderr:
        raise AssertionError(result.stderr.decode(errors="replace"))
    if list(app.glob(".tools-*")):
        raise AssertionError("Unexpected staging files")


def verify(candidate, temp, previous_zip=None, previous_sha256=None):
    out = candidate / "upgrade"
    package, = out.glob("*.zip")
    if kit.hashes((out / "SHA256SUMS.txt").read_bytes()) != {package.name: kit.digest(package)}:
        raise AssertionError("Upgrade checksum mismatch")
    with ZipFile(package) as archive:
        allowed = {*kit.FILES, "CONTENTS.sha256", "Copy-Tools.ps1", "START HERE.txt"}
        if (candidate / "installed/RipStream" / kit.PDF).exists():
            allowed.add(kit.PDF)
        if sorted(archive.namelist()) != sorted("RipStream/" + name for name in allowed):
            raise AssertionError("Unapproved upgrade contents")
        archive.extractall(temp)
    app = temp / "RipStream"
    original = kit.hashes((candidate / "installed/RipStream/CONTENTS.sha256").read_bytes())
    if (app / "Copy-Tools.ps1").read_bytes() != kit.helper(original):
        raise AssertionError("Unexpected helper script")
    inventory = kit.hashes((app / "CONTENTS.sha256").read_bytes())
    if inventory != {name: kit.digest(app / name) for name in allowed - {"CONTENTS.sha256"}}:
        raise AssertionError("Inner checksum mismatch")

    bad = temp / "bad candidate"
    bad.mkdir()
    name = "RipStream-Windows-x64-1.0.0-local.zip"
    (bad / name).write_bytes(b"bad digest")
    (bad / "SHA256SUMS.txt").write_text("0" * 64 + "  " + name, encoding="ascii")
    try:
        kit.build(bad)
    except ValueError as exc:
        if "Candidate ZIP checksum mismatch" not in str(exc):
            raise
    else:
        raise AssertionError("Corrupt source accepted")

    old = temp / "previous copy"
    tools = old / "tools"
    tools.mkdir(parents=True)
    if previous_zip:
        root = kit.HERE.parents[1]
        if not previous_sha256 or kit.digest(previous_zip) != previous_sha256.lower():
            raise AssertionError("Previous ZIP does not match the supplied SHA-256")
        with ZipFile(previous_zip) as source:
            for name in kit.TOOLS:
                with source.open("RipStream/tools/" + name) as data, (tools / name).open("xb") as target:
                    shutil.copyfileobj(data, target)
    else:
        for name in kit.TOOLS:
            shutil.copyfile(kit.HERE.parents[1] / "Apps/Windows/tools" / name, tools / name)
    (tools / "unrelated.exe").write_bytes(b"test")
    (tools / "history.txt").write_bytes(b"synthetic user history")
    expected = {name: kit.digest(tools / name) for name in kit.TOOLS}
    check_helper(app, old)
    check_helper(app, old, "already exists")
    if expected != {path.name: kit.digest(path) for path in (app / "tools").iterdir()}:
        raise AssertionError("Unexpected files or bytes after upgrade")
    if previous_zip:
        if expected != {name: kit.digest(tools / name) for name in kit.TOOLS}:
            raise AssertionError("Previous installation changed")
        # Run only the app we just built. Never launch the previous ZIP's app.
        if kit.digest(app / "RipStream.exe") != kit.digest(candidate / "bin/RipStream.exe"):
            raise AssertionError("Upgrade executable differs from the local build")
        env = os.environ.copy()
        env.pop("PSMODULEPATH", None)
        subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File",
                        root / "Source/Windows/tests/ui.ps1", "-AppPath", app / "RipStream.exe"],
                       env=env, check=True, timeout=300)
        print("PASS extracted upgrade with tools from", previous_zip.name)
    failed = temp / "other copy"
    failed.mkdir()
    shutil.copyfile(app / "Copy-Tools.ps1", failed / "Copy-Tools.ps1")
    (tools / "yt-dlp.exe").write_bytes(b"invalid tool")
    check_helper(failed, old, "SHA-256 mismatch")
    if (failed / "tools").exists():
        raise AssertionError("Published tools after a digest failure")
    print("PASS ZIP contents, checksums, bad candidate, verified copy, unrelated files, existing target and corrupt tool")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("candidate", type=Path)
    parser.add_argument("--previous-zip", type=Path, help="Check previously verified Windows tools and run the upgrade UI")
    parser.add_argument("--previous-sha256", help="Trusted SHA-256 for the previous Windows ZIP")
    args = parser.parse_args()
    if bool(args.previous_zip) != bool(args.previous_sha256):
        parser.error("Supply --previous-zip and --previous-sha256 together")
    with TemporaryDirectory(prefix="RipStream-upgrade-") as temp:
        verify(args.candidate.resolve(strict=True), Path(temp), args.previous_zip, args.previous_sha256)
