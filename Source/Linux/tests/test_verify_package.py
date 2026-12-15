"""Exercise the actual verification CLI on a freshly assembled disposable DEB."""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
import unittest

LINUX = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(LINUX))
import build_deb
from deb_control import package_control


class VerifyPackageTests(unittest.TestCase):
    @unittest.skipUnless(os.name == "nt" or (sys.platform == "linux" and os.geteuid() != 0),
                         "Run as a regular user on Ubuntu or Windows")
    def test_offline_package_cli(self):
        tools = ["ffprobe", "ffmpeg"] + (["tar.exe"] if os.name == "nt" else ["dpkg-deb", "desktop-file-validate"])
        if not all(shutil.which(tool) for tool in tools):
            self.skipTest("Missing package or media tools")
        with TemporaryDirectory() as tmp:
            control = package_control(build_deb.VERSION, None, stable=False)
            deb = build_deb.build(Path(tmp), control, cross=True)
            digest = hashlib.sha256(deb.read_bytes()).hexdigest()
            command = [sys.executable, "-I", "-B", LINUX / "verify_package.py", deb, "--engine-only", "--sha256"]
            wrong = subprocess.run([*command, "0" * 64], cwd=tmp, capture_output=True, text=True, timeout=15)
            self.assertNotEqual(wrong.returncode, 0)
            self.assertIn("SHA-256 mismatch", wrong.stderr)
            result = subprocess.run([*command, digest], cwd=tmp, capture_output=True, text=True, timeout=60)
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertIn("PASS isolated offline package verification", result.stdout)
            self.assertEqual(list(Path(tmp).iterdir()), [deb])
