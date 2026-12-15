"""Build a synthetic inventory to check the public/private setup boundary offline."""
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import setup as wizard
import windows_kit as kit
from upgrade_kit import hashes


class PublicSetupTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.tools = self.root / "tools"
        self.tools.mkdir()
        self.source = self.root / "Source"
        self.source.mkdir()
        patches = patch.multiple(kit, ROOT=self.root, TOOLS=self.tools, SOURCE=self.source)
        patches.start()
        self.addCleanup(patches.stop)
        for name in (*kit.PROGRAMS, *kit.NOTICES):
            (self.tools / name).write_bytes(name.encode())
        (self.source / "Components.txt").write_text(
            "RipStream 1.6.3 test\n" +
            "".join(f"{name}  {kit.digest(self.tools / name)}\n" for name in kit.PROGRAMS))
        for name in ("RipStream User Manual.html", "proof.pdf", "PRIVACY.md",
                     "Packaging/windows-start.txt", "Source/Manual/sample.mp4",
                     "bin/RipStream.exe", *("bin/" + f for f in kit.PLAYER)):
            file = self.root / name
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_bytes(name.encode())
        kit.build(self.root, "1.6.3", player=True, pdf=True)
        bundle = self.root / "RipStream-Windows-x64-1.6.3-local.zip"
        (self.root / "SHA256SUMS.txt").write_text(f"{kit.digest(bundle)}  {bundle.name}\n")

    def test_only_sample_is_the_conversion_clip(self):
        samples = self.root / "installed/RipStream/Samples"
        self.assertEqual([samples / "Sample clip.mp4"], list(samples.iterdir()))

    def test_public_payload_excludes_tools_and_player_but_pins_installed_files(self):
        out = self.root / "payload"
        (self.root / "RipStream User Manual.html").write_bytes(b"new HTML")
        (self.root / "proof.pdf").write_bytes(b"new PDF")
        (self.root / "PRIVACY.md").write_bytes(b"new privacy guide")
        pins = wizard.payload(self.root, out, public=True, manual=self.root)
        inventory = hashes((out / "CONTENTS.sha256").read_bytes())
        self.assertEqual(set(pins), set(inventory) | {"CONTENTS.sha256", "RipStream.install"})
        self.assertEqual({"RipStream.exe"}, {p.name for p in out.rglob("*.exe")})
        self.assertFalse(set(inventory).intersection(kit.PLAYER))
        self.assertEqual(b"new PDF", (out / "RipStream User Manual.pdf").read_bytes())
        self.assertEqual(b"new HTML", (out / "RipStream User Manual.html").read_bytes())
        self.assertEqual(b"new privacy guide", (out / "Privacy.md").read_bytes())
        for document in ("RipStream User Manual.html", "RipStream User Manual.pdf", "Privacy.md", "START HERE.txt"):
            self.assertEqual(kit.digest(out / document), inventory[document])
        self.assertIn("directly from the publishers", (out / "START HERE.txt").read_text())
        self.assertIn("RipStream user manual (PDF)", (out / "START HERE.txt").read_text())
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
