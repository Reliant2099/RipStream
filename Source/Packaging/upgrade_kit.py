"""Build a tools-free Windows upgrade from a previously verified local candidate."""
import argparse
import hashlib
from pathlib import Path
import re
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

from windows_kit import NOTICES, PROGRAMS, digest, plain

HERE = Path(__file__).resolve().parent
FILES = ("RipStream.exe", "Privacy.md", "RipStream User Manual.html", "Samples/Sample clip.mp4")
PDF = "RipStream User Manual.pdf"
TOOLS = sorted([*PROGRAMS, *NOTICES, "Components.txt"])
# The 1.6.1 r3 ZIP carries the original 1.6.0 tool guide. All other files must
# match the verified candidate exactly, regardless of the previous app version.
OLD_GUIDE = "b6f9569edb50455001797f8adaaf4a7437d3e74769d031dd3a1460ff08b28bdc"


def hashes(data):
    entries = {}
    for line in data.decode("ascii").splitlines():
        value, name = line.split("  ", 1)
        if name in entries or not re.fullmatch("[0-9a-f]{64}", value):
            raise ValueError("Invalid checksum inventory")
        entries[name] = value
    return entries


def helper(pins):
    lines = []
    for name in TOOLS:
        values = [pins["tools/" + name]]
        if name == "Components.txt":
            values.append(OLD_GUIDE)
        approved = ", ".join(f"'{value}'" for value in values)
        lines.append(f"    '{name}' = @({approved})")
    template = (HERE / "copy-tools.ps1.in").read_text(encoding="ascii")
    return template.replace("# APPROVED_HASHES", "\n".join(lines)).replace("\n", "\r\n").encode("ascii")


def build(directory):
    candidate = directory.resolve(strict=True)
    sums = hashes(plain(candidate / "SHA256SUMS.txt").read_bytes())
    names = [name for name in sums if re.fullmatch(r"RipStream-Windows-x64-\d+\.\d+\.\d+-local\.zip", name)]
    if len(names) != 1:
        raise ValueError("Expected one verified Windows ZIP")
    name = names[0]
    version = name.split("-")[3]
    installed = candidate / "installed" / "RipStream"
    with plain(candidate / name).open("rb") as stream:
        if hashlib.file_digest(stream, "sha256").hexdigest() != sums[name]:
            raise ValueError("Candidate ZIP checksum mismatch")
        with ZipFile(stream) as archive:
            pins = hashes(archive.read("RipStream/CONTENTS.sha256"))
            files = {}
            for item in (*FILES, PDF):
                if item == PDF and PDF not in pins:
                    continue
                data = plain(installed / item).read_bytes()
                if hashlib.sha256(data).hexdigest() != pins[item] or data != archive.read("RipStream/" + item):
                    raise ValueError(f"Installed copy differs from verified ZIP: {item}")
                files[item] = data
            guide = archive.read("RipStream/tools/Components.txt").decode("utf-8")
            recorded = dict(re.findall(r"^([\w.-]+\.exe) +([a-f0-9]{64})\s*$", guide, re.MULTILINE))
            if recorded != {tool: pins["tools/" + tool] for tool in PROGRAMS}:
                raise ValueError("Tool hashes disagree with the component guide")

    files["Copy-Tools.ps1"] = helper(pins)
    start = (HERE / "upgrade-start.txt").read_text(encoding="ascii").replace("@VERSION@", version)
    files["START HERE.txt"] = start.replace("\n", "\r\n").encode("ascii")
    listing = "".join(f"{hashlib.sha256(data).hexdigest()}  {item}\n" for item, data in sorted(files.items()))
    files["CONTENTS.sha256"] = listing.encode("ascii")
    out = candidate / "upgrade"
    out.mkdir()  # A previous pilot and its checksum must never be replaced.
    target = out / f"RipStream-Windows-Upgrade-x64-{version}-local.zip"
    with ZipFile(target, "x") as archive:
        for item, data in sorted(files.items()):
            archive.writestr(ZipInfo("RipStream/" + item), data, compress_type=ZIP_DEFLATED)
    with ZipFile(target) as archive:
        if len(archive.infolist()) != len(files) or any(
                archive.read("RipStream/" + item) != data for item, data in files.items()):
            raise ValueError("Upgrade ZIP failed verification")
    with (out / "SHA256SUMS.txt").open("x", encoding="ascii") as checks:
        checks.write(f"{digest(target)}  {target.name}\n")
    return target


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("candidate", type=Path, help="Local candidate directory created by prepare.ps1")
    print(build(parser.parse_args().candidate))
