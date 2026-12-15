"""Create a standalone Open in RipStream archive using only runtime files."""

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


def main():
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

    target = ROOT.parents[1] / f"RipStream-Browser-{version}.zip"
    with ZipFile(target, "x") as archive:
        for name, data in contents.items():
            entry = ZipInfo(name)
            entry.create_system = 3
            entry.external_attr = 0o100644 << 16
            archive.writestr(entry, data)
    print(target.name, hashlib.sha256(target.read_bytes()).hexdigest())


if __name__ == "__main__":
    main()
