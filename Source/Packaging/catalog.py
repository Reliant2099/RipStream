"""Validate release metadata and render an offline preview. Does not upload files."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil

ROOT = Path(__file__).resolve().parents[2]
INDEX = ROOT / "updates"
APPS = ("windows", "android", "macos")
NAMES = {
    "windows": "Setup-{version}-x64.exe", "android": "Android-{version}-arm64.apk",
    "macos": "macOS-{version}-universal.dmg", "extension": "Browser-{version}.zip",
    "linux": "Linux-{version}-amd64.deb",
}
PUBLIC = "https://github.com/Reliant2099/RipStream"
SOURCE_GUIDES = {"windows": "Windows", "android": "Android"}
ASSET_FIELDS = {"filename", "bytes", "sha256"}
STATIC = ("style.css", "logo.png", "android.png", "linux.png", "popup.png", "windows.png")


def unique(pairs):
    obj = {}
    for key, value in pairs:
        if key in obj:
            raise ValueError(f"Repeated field {key}")
        obj[key] = value
    return obj


def read(path):
    return json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=unique)


def source_only(platform, record):
    return platform in SOURCE_GUIDES and ASSET_FIELDS.isdisjoint(record)


def validate(catalog):
    if not isinstance(catalog, dict) or set(catalog) != {"preview", "stable"}:
        raise ValueError("Expected preview and stable channels")
    for channel, records in catalog.items():
        if not isinstance(records, dict) or set(records) - NAMES.keys():
            raise ValueError(f"Unknown platform in {channel}")
        if channel == "preview" and set(records) != NAMES.keys():
            raise ValueError("The product page must have an entry for each tab")
        for platform, record in records.items():
            if not isinstance(record, dict):
                raise ValueError(f"Expected an object in {platform}")
            keys = {"version", "tag"}
            if not source_only(platform, record):
                keys.update(ASSET_FIELDS)
            if platform in APPS:
                keys.add("build")
            if set(record) != keys:
                raise ValueError(f"Unexpected fields in {platform}")
            for key in ("build", "bytes"):
                if key in record and (type(record[key]) is not int or not 0 < record[key] < 2**31):
                    raise ValueError(f"Bad {key} in {platform}")
            prefix = "browser" if platform == "extension" else platform
            formats = {
                "version": r"[0-9]{1,4}(?:\.[0-9]{1,4}){1,3}",
                "tag": prefix + r"-[0-9][a-z0-9.-]{0,62}",
                "sha256": r"[a-f0-9]{64}",
                "filename": r"RipStream-[a-zA-Z0-9.-]{1,110}",
            }
            for key in formats.keys() & keys:
                pattern = formats[key]
                value = record[key]
                if (not isinstance(value, str) or ".." in value or value.endswith(".")
                        or not re.fullmatch(pattern, value)):
                    raise ValueError(f"Invalid {platform} {key}")
            if platform == "windows":
                if not re.fullmatch(r"windows-[0-9]{4}\.[0-9]{2}\.[0-9]{2}(?:-r[1-9][0-9]*)?", record["tag"]):
                    raise ValueError("Expected a dated Windows tag")
            elif record["tag"] != prefix + "-" + record["version"]:
                raise ValueError(f"{platform} version mismatch")
            if source_only(platform, record):
                continue
            expected = NAMES[platform].format(version=record["version"])
            if record["filename"] != "RipStream-" + expected:
                raise ValueError(f"Unexpected {channel} filename for {platform}")


def version_list(records):
    return {"schema": 1, **{
        platform: {key: records[platform][key] for key in ("build", "version", "tag")}
        for platform in APPS if platform in records
    }}


def verify_feed(data, records):
    # Python equates True, 1.0 and 1. Clients require an integer in the JSON.
    if json.dumps(data, sort_keys=True) != json.dumps(version_list(records), sort_keys=True):
        raise ValueError("Feed differs from the release catalog")


def verify_files(catalog, folders):
    for channel, records in catalog.items():
        for platform, record in records.items():
            if source_only(platform, record):
                continue
            name = record["filename"]
            matches = [folder / name for folder in folders if (folder / name).is_file()]
            if len(matches) != 1 or matches[0].stat().st_size != record["bytes"]:
                raise ValueError(f"Expected one matching {channel} file of the recorded size: {name}")
            with matches[0].open("rb") as stream:
                if hashlib.file_digest(stream, "sha256").hexdigest() != record["sha256"]:
                    raise ValueError(f"Checksum mismatch: {name}")


def source_guide(platform):
    return f"{PUBLIC}/blob/master/Source/{SOURCE_GUIDES[platform]}/README.md"


def render_site(template, records, out):
    # Reuse the independently maintained product page. Only its presentation
    # text is kept. Each tab has its own tag so a partial rollout is safe.
    js = (template / "site.js").read_text(encoding="utf-8")
    _, rest = js.split("const builds = ", 1)
    cards, index = json.JSONDecoder().raw_decode(rest)
    footer = rest[index:]
    public = 'release + build.tag + "/" + build.filename' in footer
    if not public:
        raise ValueError("Expected the public site template")
    if (len(cards) != len(records) or {card["id"] for card in cards} != set(records)):
        raise ValueError("Product page format changed. Review the template.")
    for card in cards:
        record = records[card["id"]]
        if source_only(card["id"], record):
            guide = source_guide(card["id"])
            if card.get("guide") != guide or (ASSET_FIELDS | {"download"}) & card.keys():
                raise ValueError("Expected a source-only build guide")
            continue
        if "guide" in card or "download" in card:
            raise ValueError("Unexpected source-only tab")
        if card.get("format") != Path(record["filename"]).suffix[1:].upper():
            raise ValueError("Download label does not match package type")
        size = record["bytes"]
        label = f"{size / 1_000_000:.1f} MB" if size >= 1_000_000 else f"{round(size / 1024)} KB"
        parts = card["version"].split(" · ")
        if len(parts) < 3:
            raise ValueError("Missing platform requirements or size")
        card["steps"] = [line.replace(card["filename"], record["filename"]) for line in card["steps"]]
        card.update(version=" · ".join([record["version"], *parts[1:-1], label]),
                    filename=record["filename"], sha256=record["sha256"])
        card["tag"] = record["tag"]
    js = '"use strict";\n'
    js += f'const release = "{PUBLIC}/releases/download/";\n'
    js += "const builds = " + json.dumps(cards, indent=2, ensure_ascii=False)
    js += footer
    html = (template / "index.html").read_text(encoding="utf-8")
    if "ripstream-testers" in (js + html).lower():
        raise ValueError("Private tester link in public page")
    html = html.replace("The update button currently opens the developer’s private release page.",
                        "If an older app opens a private developer page, return here and choose your device.")
    out.mkdir()
    for name in STATIC:
        shutil.copyfile(template / name, out / name)
    # Older templates predate the wave, social preview and offline manuals.
    for name in ("wave.webp", "ripstream.png", "manual.html", "RipStream-User-Manual.pdf"):
        if name in html:
            shutil.copyfile(template / name, out / name)
    (out / "index.html").write_text(html, encoding="utf-8")
    (out / "site.js").write_text(js, encoding="utf-8")
    (out / ".nojekyll").touch()


def render(catalog, out, template=None):
    out.mkdir(parents=True, exist_ok=False)
    if template:
        render_site(template, catalog["preview"], out / "site")
    for channel, records in catalog.items():
        folder = out / channel
        folder.mkdir()
        (folder / "versions.json").write_text(json.dumps(version_list(records), indent=2) + "\n",
                                              encoding="utf-8")
        sums, links = [], [f"# RipStream {channel} downloads\n"]
        for platform, record in records.items():
            if source_only(platform, record):
                links.append(f"- [{SOURCE_GUIDES[platform]} source guide]({source_guide(platform)})\n")
                continue
            filename = record["filename"]
            sums.append(record["sha256"] + "  " + filename + "\n")
            url = PUBLIC + "/releases/download/" + record["tag"] + "/" + filename
            links.append(f"- [{platform} {record['version']}]({url})\n")
        (folder / "SHA256SUMS.txt").write_text("".join(sums), encoding="ascii")
        (folder / "downloads.md").write_text("".join(links), encoding="utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--assets", type=Path, nargs="+", help="Directories containing actual packages")
    parser.add_argument("--site", type=Path, help="Reviewed RipStream-Site checkout")
    parser.add_argument("--output", type=Path, help="New local preview directory")
    args = parser.parse_args()
    catalog = read(INDEX / "catalog.json")
    validate(catalog)
    if args.site and not args.output:
        parser.error("--site requires --output")
    if args.assets:
        verify_files(catalog, args.assets)
        print("Verified package sizes and SHA-256 against catalog.")
    if args.output:
        if not args.assets:
            parser.error("Rendering requires --assets for checksum verification")
        render(catalog, args.output, args.site)
        print("Generated local release files. No remote changes.")
    else:
        for key, file in (("preview", "versions.json"), ("stable", "stable.json")):
            verify_feed(read(INDEX / file), catalog[key])
        print("Preview and stable feeds match catalog.")


if __name__ == "__main__":
    main()
