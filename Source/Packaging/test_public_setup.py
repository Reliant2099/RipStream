"""Build a synthetic inventory to check the public/private setup boundary offline."""
from hashlib import sha256
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile

import setup as wizard
import windows_kit as kit
from upgrade_kit import hashes


class PublicSetupTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.tools = self.root / "tools"
        self.tools.mkdir()
        self.source = self.root / "Source"
        self.source.mkdir()
        patches = patch.multiple(kit, TOOLS=self.tools, SOURCE=self.source)
        patches.start()
        self.addCleanup(patches.stop)
        files = {"RipStream.exe", "RipStream User Manual.html", "RipStream User Manual.pdf",
                 "START HERE.txt", "Privacy.md", "Samples/Sample clip.mp4", *kit.PLAYER,
                 *("Samples/" + name for name in kit.SAMPLES)}
        for name in (*kit.PROGRAMS, *kit.NOTICES, "Components.txt"):
            (self.tools / name).write_bytes(name.encode())
            files.add("tools/" + name)
        (self.source / "Components.txt").write_text(
            "".join(f"{name}  {kit.digest(self.tools / name)}\n" for name in kit.PROGRAMS))
        bundle = self.root / "RipStream-Windows-x64-1.6.3-local.zip"
        with ZipFile(bundle, "x") as archive:
            rows = []
            for name in files:
                value = Path(name).name.encode()
                archive.writestr("RipStream/" + name, value)
                rows.append(f"{sha256(value).hexdigest()}  {name}\n")
            archive.writestr("RipStream/CONTENTS.sha256", "".join(rows))
        (self.root / "SHA256SUMS.txt").write_text(f"{kit.digest(bundle)}  {bundle.name}\n")

    def test_public_payload_excludes_tools_and_player_but_pins_installed_files(self):
        out = self.root / "payload"
        (self.root / "RipStream User Manual.html").write_bytes(b"new HTML")
        (self.root / "proof.pdf").write_bytes(b"new PDF")
        pins = wizard.payload(self.root, out, public=True, manual=self.root)
        inventory = hashes((out / "CONTENTS.sha256").read_bytes())
        self.assertEqual(set(pins), set(inventory) | {"CONTENTS.sha256", "RipStream.install"})
        self.assertEqual({"RipStream.exe"}, {p.name for p in out.rglob("*.exe")})
        self.assertFalse(set(inventory).intersection(kit.PLAYER))
        self.assertEqual(b"new PDF", (out / "RipStream User Manual.pdf").read_bytes())
        self.assertEqual(b"new HTML", (out / "RipStream User Manual.html").read_bytes())
        self.assertIn("directly from the publishers", (out / "START HERE.txt").read_text())
        for name in kit.PROGRAMS:
            self.assertEqual(kit.digest(self.tools / name), inventory["tools/" + name])

    def test_public_payload_rejects_changed_media_tools(self):
        (self.tools / "ffmpeg.exe").write_bytes(b"changed")
        with self.assertRaisesRegex(ValueError, "Candidate tool differs"):
            wizard.payload(self.root, self.root / "payload", public=True)

    def test_local_payload_keeps_player_and_tools(self):
        out = self.root / "private"
        pins = wizard.payload(self.root, out)
        self.assertTrue(set(kit.PLAYER).issubset(pins))
        for name in kit.PROGRAMS:
            self.assertTrue((out / "tools" / name).is_file())
