"""Create a standalone Open in RipStream archive using only runtime files."""

import argparse
import hashlib
import json
import re
from pathlib import Path
from zipfile import ZipFile, ZipInfo

ROOT = Path(__file__).resolve().parent
FILES = (
    "manifest.json", "links.js", "popup.js", "popup.html", "popup.css",
    "icons/16.png", "icons/32.png", "icons/48.png", "icons/128.png",
)


def runtime():
    contents = {}
    versions = set()
    for folder in ("Brave", "Firefox"):
        for name in FILES:
            path = ROOT / folder / name
            if path.resolve() != path:
                raise SystemExit(f"Unexpected redirected file: {path}")
            contents[f"{folder}/{name}"] = path.read_bytes()
        versions.add(json.loads(contents[f"{folder}/manifest.json"])["version"])
    if len(versions) != 1 or not re.fullmatch(r"\d+\.\d+\.\d+", version := versions.pop()):
        raise SystemExit("Expected matching three-part manifest versions")

    readme = (ROOT / "README.md").read_text(encoding="utf-8")
    title = f"Open in RipStream {version}"
    steps = readme.split("## Install or update\n", 1)[1].split("\n## ", 1)[0]
    if not readme.startswith(f"# {title}\n") or "\n1. " not in steps:
        raise SystemExit("Check the README version and installation steps")
    guide = title + "\n\nInstall or update\n\n1. " + steps.split("\n1. ", 1)[1]
    contents["START HERE.txt"] = guide.replace("\n", "\r\n").encode("utf-8")

    return version, contents


def write_zip(target, contents):
    with ZipFile(target, "x") as archive:
        for name, data in contents.items():
            entry = ZipInfo(name)
            entry.create_system = 3
            entry.external_attr = 0o100644 << 16
            archive.writestr(entry, data)
    print(target.name, hashlib.sha256(target.read_bytes()).hexdigest())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=ROOT.parents[1])
    parser.add_argument("--submissions", action="store_true",
                        help="Also prepare unsigned archives with manifest.json at the root")
    options = parser.parse_args()
    version, contents = runtime()
    options.output.mkdir(parents=True, exist_ok=True)
    name = f"RipStream-Browser-{version}"
    archives = {options.output / (name + ".zip"): contents}
    if options.submissions:
        for folder, label in (("Brave", "Chromium"), ("Firefox", "Firefox")):
            archives[options.output / f"{name}-{label}-unsigned.zip"] = {
                file: contents[f"{folder}/{file}"] for file in FILES
            }
    if any(target.exists() for target in archives):
        parser.error("Archive already exists. Choose a new output folder.")
    for target, files in archives.items():
        write_zip(target, files)


if __name__ == "__main__":
    main()
