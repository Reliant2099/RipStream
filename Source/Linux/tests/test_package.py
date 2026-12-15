"""Offline DEB metadata checks. No package tools or email delivery required."""
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from deb_control import package_control
import build_deb


class TestPackage(unittest.TestCase):
    def test_preview_contact_and_project_links(self):
        control = package_control("0.1.0", None, stable=False)
        self.assertIn("Maintainer: RipStream <ripstream@example.invalid>\n", control)
        self.assertIn("Homepage: https://reliant2099.github.io/RipStream-Site/\n", control)
        self.assertIn("Bugs: https://github.com/Reliant2099/RipStream/issues\n", control)

    def test_stable_requires_contact_and_rejects_extra_fields(self):
        for address in (None, "", "wrong", "ripstream@example.invalid", "support@example.com",
                        "test@support.internal\nDepends: extra", "Name <a@support.internal>"):
            with self.subTest(address=address), self.assertRaisesRegex(ValueError, "RIPSTREAM_MAINTAINER_EMAIL"):
                package_control("0.1.0", address, stable=True)

    def test_explicit_contact_replaces_placeholder(self):
        control = package_control("0.1.0", "test+support@project.internal", stable=True)
        self.assertIn("Maintainer: RipStream <test+support@project.internal>\n", control)
        self.assertNotIn("example.invalid", control)

    def test_portable_package_payload_and_corruption(self):
        with TemporaryDirectory() as tmp:
            folder = Path(tmp)
            control = package_control(build_deb.VERSION, None, stable=False)
            package = build_deb.build(folder, control, cross=True)
            first = package.read_bytes()
            self.assertEqual(build_deb.build(folder, control, cross=True).read_bytes(), first)
            metadata, payload = build_deb.payload(folder, control)
            self.assertEqual(payload["usr/bin/ripstream"][0], 0o755)
            self.assertNotIn(b"\r", payload["usr/bin/ripstream"][1])
            self.assertIn("usr/lib/ripstream/links.pyc", payload)
            self.assertIn("usr/lib/ripstream/ripstream.pyc", payload)
            self.assertFalse(any(name.endswith(".py") for name in payload))
            self.assertNotIn(str(build_deb.HERE).encode(), payload["usr/lib/ripstream/engine.pyc"][1])
            package.write_bytes(first[:-50])
            with self.assertRaisesRegex(ValueError, "Truncated"):
                build_deb.verify(package, metadata, payload)

    def test_stable_build_fails_before_packaging_without_contact(self):
        with TemporaryDirectory() as tmp:
            import os
            env = {k: v for k, v in os.environ.items() if k != "RIPSTREAM_MAINTAINER_EMAIL"}
            result = subprocess.run(
                [sys.executable, "-B", build_deb.__file__, "--stable", "--portable", "--output", tmp],
                capture_output=True, text=True, env=env, timeout=20)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("RIPSTREAM_MAINTAINER_EMAIL", result.stderr)
            self.assertEqual(list(Path(tmp).iterdir()), [])
