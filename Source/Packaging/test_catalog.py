"""Offline release checks. No private keys, media files, or GitHub account required."""
import hashlib
import json
import re
from pathlib import Path
import tempfile
import unittest

import catalog


class CatalogTests(unittest.TestCase):
    def setUp(self):
        self.data = catalog.read(catalog.INDEX / "catalog.json")

    def test_separate_feeds(self):
        catalog.validate(self.data)
        for channel, source in (("preview", "versions.json"), ("stable", "stable.json")):
            catalog.verify_feed(catalog.read(catalog.INDEX / source), self.data[channel])
        self.assertEqual({"schema": 1}, catalog.version_list({}))

    def test_wrong_feed_number_types(self):
        records = self.data["preview"]
        feed = catalog.version_list(records)
        with self.assertRaises(ValueError):
            catalog.verify_feed(dict(feed, schema=True), records)
        feed["android"]["build"] = float(feed["android"]["build"])
        with self.assertRaises(ValueError):
            catalog.verify_feed(feed, records)

    def template(self, folder):
        cards = []
        for key, row in self.data["preview"].items():
            if "filename" not in row:
                cards.append({"id": key, "guide": catalog.source_guide(key)})
            else:
                cards.append({"id": key, "filename": row["filename"], "version": "1 · OS · 1 KB",
                              "format": Path(row["filename"]).suffix[1:].upper(),
                              "steps": ["Install ./" + row["filename"]]})
        for file in (*catalog.STATIC, "index.html"):
            (folder / file).touch()
        (folder / "site.js").write_text("const builds = " + json.dumps(cards) +
                                       '; const url = build.guide || release + build.tag + "/" + build.filename;')

    def test_site_includes_the_linked_manual_and_pdf(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            self.template(folder)
            files = {"manual.html": b"<article>Guide</article>", "RipStream-User-Manual.pdf": b"%PDF-"}
            html = "".join(f'<a href="{name}">Guide</a>' for name in files)
            (folder / "index.html").write_text(html, encoding="utf-8")
            for name, content in files.items():
                (folder / name).write_bytes(content)
            out = folder / "preview"
            catalog.render_site(folder, self.data["preview"], out)
            for name, content in files.items():
                self.assertEqual((out / name).read_bytes(), content)

    def test_public_output_and_partial_rollout(self):
        records = self.data["preview"]
        for key in ("windows", "android"):
            for field in catalog.ASSET_FIELDS:
                records[key].pop(field, None)
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            self.template(folder)
            old = records["linux"]["filename"]
            records["linux"].update(version="1.2.3", tag="linux-1.2.3",
                                    filename="RipStream-Linux-1.2.3-amd64.deb")
            catalog.validate(self.data)
            out = folder / "out"
            catalog.render(self.data, out, folder)
            js = (out / "site/site.js").read_text(encoding="utf-8")
            self.assertNotIn(old, js)
            self.assertIn("Install ./RipStream-Linux-1.2.3-amd64.deb", js)
            links = (out / "preview/downloads.md").read_text(encoding="utf-8")
            sums = (out / "preview/SHA256SUMS.txt").read_text()
            self.assertEqual(3, len(sums.splitlines()))
            for key in ("windows", "android"):
                self.assertIn(catalog.source_guide(key), links)
                self.assertIn(catalog.source_guide(key), js)
            for key in ("linux", "macos", "extension"):
                record = records[key]
                self.assertIn("/releases/download/" + record["tag"] + "/" + record["filename"], links)
                self.assertIn(record["sha256"] + "  " + record["filename"], sums)
            self.assertNotRegex(links + sums + js, r"(?i)RipStream-Testers|\.apk|RipStream-Windows-")
            catalog.verify_feed(catalog.read(out / "preview/versions.json"), records)

    def desktop_and_phone(self):
        records = self.data["preview"]
        records["windows"] = dict(version="1.6.3", tag="windows-2026.12.15", build=5,
                                  filename="RipStream-Setup-1.6.3-x64.exe", bytes=5818970, sha256="a"*64)
        records["android"] = dict(version="0.5.1", tag="android-0.5.1", build=6,
                                  filename="RipStream-Android-0.5.1-arm64.apk", bytes=42310000, sha256="b"*64)
        records["extension"] = dict(version="1.1.1", tag="browser-1.1.1",
                                    filename="RipStream-Browser-1.1.1.zip", bytes=50000, sha256="c"*64)
        return records

    def test_windows_setup_and_optional_phone_download(self):
        for apk in (False, True):
            with self.subTest(apk=apk), tempfile.TemporaryDirectory() as tmp:
                records = self.desktop_and_phone()
                if not apk:
                    for field in catalog.ASSET_FIELDS:
                        del records["android"][field]
                folder = Path(tmp)
                self.template(folder)
                catalog.validate(self.data)
                out = folder / "out"
                catalog.render(self.data, out, folder)
                links = (out / "preview/downloads.md").read_text()
                js = (out / "site/site.js").read_text(encoding="utf-8")
                sums = (out / "preview/SHA256SUMS.txt").read_text()
                self.assertEqual(5 if apk else 4, len(sums.splitlines()))
                self.assertIn("1.6.3 · OS · 5.8 MB", js)
                self.assertIn("/windows-2026.12.15/RipStream-Setup-1.6.3-x64.exe", links)
                self.assertIn("/browser-1.1.1/RipStream-Browser-1.1.1.zip", links)
                self.assertEqual(apk, "/android-0.5.1/RipStream-Android-0.5.1-arm64.apk" in links)
                self.assertEqual(not apk, catalog.source_guide("android") in links)
                self.assertNotIn(catalog.source_guide("windows"), js + links)
                catalog.verify_feed(catalog.read(out / "preview/versions.json"), records)

    def test_reject_partial_packages_and_wrong_filenames(self):
        for key in ("windows", "android"):
            for field in catalog.ASSET_FIELDS:
                with self.subTest(platform=key, missing=field):
                    del self.desktop_and_phone()[key][field]
                    with self.assertRaisesRegex(ValueError, "Unexpected fields"):
                        catalog.validate(self.data)
        for key, invalid in (("windows", "RipStream-Windows-x64-1.6.3-local.zip"),
                             ("windows", "RipStream-Setup-1.6.1-x64.exe"),
                             ("android", "RipStream-Android-0.5.1-unsigned-arm64.apk")):
            with self.subTest(platform=key, invalid=invalid):
                self.desktop_and_phone()[key]["filename"] = invalid
                with self.assertRaisesRegex(ValueError, "filename"):
                    catalog.validate(self.data)

    def test_reject_legacy_site_and_download_on_source_tab(self):
        records = self.desktop_and_phone()
        for field in catalog.ASSET_FIELDS:
            del records["android"][field]
        for original, replacement in [('build.tag + "/" + ', ''),
                                      ('"id": "android"', '"id": "android", "filename": "bad.apk"'),
                                      ('"format": "EXE"', '"format": "ZIP"'),
                                      ('"id": "windows"', '"id": "windows", "guide": "old"'),
                                      ('const url', '/* RipStream-Testers */ const url')]:
            with self.subTest(original=original), tempfile.TemporaryDirectory() as tmp:
                folder = Path(tmp)
                self.template(folder)
                script = folder / "site.js"
                script.write_text(script.read_text().replace(original, replacement))
                with self.assertRaises(ValueError):
                    catalog.render(self.data, folder / "out", folder)

    def test_verify_only_public_assets(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            for key, record in self.desktop_and_phone().items():
                data = key.encode()
                record.update(bytes=len(data), sha256=hashlib.sha256(data).hexdigest())
                (folder / record["filename"]).write_bytes(data)
            catalog.validate(self.data)
            catalog.verify_files(self.data, [folder])
            for key in ("linux", "windows", "android"):
                file = folder / self.data["preview"][key]["filename"]
                file.write_bytes(b"x" * len(key))
                with self.assertRaisesRegex(ValueError, "Checksum mismatch"):
                    catalog.verify_files(self.data, [folder])
                file.write_bytes(key.encode())

    def test_partial_promotion(self):
        self.data["stable"] = {"macos": dict(self.data["preview"]["macos"])}
        catalog.validate(self.data)
        with tempfile.TemporaryDirectory() as tmp:
            out = Path(tmp) / "generated"
            catalog.render(self.data, out)
            self.assertEqual({"macos", "schema"}, set(catalog.read(out / "stable/versions.json")))
            links = (out / "stable/downloads.md").read_text()
            self.assertIn(self.data["stable"]["macos"]["tag"], links)
            self.assertNotIn("linux-", links)
            with self.assertRaises(FileExistsError):
                catalog.render(self.data, out)

    def test_unsafe_records(self):
        for field, value in (("tag", "windows-12"), ("version", "2.0"), ("release", "../test"),
                             ("release", "stable-1"), ("url", "https://example.invalid/"),
                             ("sha256", "g" * 64), ("bytes", -1), ("filename", "RipStream-Android-0.4-unsigned-arm64.apk"),
                             ("filename", "RipStream-../test"), ("build", True), ("build", 2**31)):
            with self.subTest(field=field, value=value):
                edited = json.loads(json.dumps(self.data))
                edited["preview"]["android"][field] = value
                with self.assertRaises(ValueError):
                    catalog.validate(edited)
        with self.assertRaises(ValueError):
            catalog.unique([("example", 1), ("example", 2)])

    def test_tampered_asset(self):
        with tempfile.TemporaryDirectory() as tmp:
            record = {"filename": "sample", "bytes": 3, "sha256": "0" * 64}
            folder = Path(tmp)
            (folder / "sample").write_bytes(b"abc")
            with self.assertRaisesRegex(ValueError, "Checksum mismatch"):
                catalog.verify_files({"preview": {"linux": record}}, [folder])

    def test_public_update_destinations(self):
        for platform, path in {
            "windows": "Windows/ReleaseCheck.cs",
            "macos": "macOS/Sources/RipStreamCore/MacUpdates.swift",
            "android": "Android/project/app/src/main/java/app/cutroom/phone/AppUpdates.java",
        }.items():
            src = (catalog.ROOT / "Source" / path).read_text(encoding="utf-8")
            releases = "https://github.com/Reliant2099/RipStream/releases"
            if platform == "windows":
                self.assertIn("https://reliant2099.github.io/RipStream-Site/#windows", src)
                self.assertNotIn(releases, src)
            else:
                # These clients open the validated GitHub release tag directly.
                self.assertIn(releases, src)
                route = ('releases.appendingPathComponent("tag").appendingPathComponent(tag)'
                         if platform == "macos" else 'RELEASES+"/tag/"+tag')
                self.assertIn(route, src)
            self.assertIn("RipStream-Updates/main/versions.json", src)

    def test_windows_identity(self):
        src = catalog.ROOT / "Source/Windows"
        assembly = (src / "Cutroom.cs").read_text(encoding="utf-8")
        version = re.search(r'AssemblyVersion\("([0-9.]+)\.0"\)', assembly).group(1)
        self.assertIn(f'version="{version}.0"', (src / "app.manifest").read_text())
        self.assertIn("RipStream " + version, (src / "Components.txt").read_text(encoding="utf-8"))

    def test_only_desktop_mobile_and_browser(self):
        self.assertEqual(set(self.data["preview"]), {"windows", "linux", "macos", "extension", "android"})
        self.data["preview"]["service"] = {}
        with self.assertRaises(ValueError):
            catalog.validate(self.data)


if __name__ == "__main__":
    unittest.main()
