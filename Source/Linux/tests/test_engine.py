import errno
import json
import math
import os
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import threading
import unittest
from unittest.mock import patch
import wave

LINUX = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(LINUX))
from engine import Cancelled, ExportError, _rename_new, export


def streams(path):
    return json.loads(subprocess.check_output([
        "ffprobe", "-v", "error", "-of", "json", "-show_entries",
        "stream=codec_name,bit_rate,duration", str(path)]))["streams"]


class TestExport(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        self.cancel = threading.Event()
        self.events = []
        self.source = self.root / "-test & $(echo 'tone') [1].wav"
        self.target = self.root / "Beyoncé & 100%.MP3"
        with wave.open(str(self.source), "wb") as audio:
            audio.setparams((1, 2, 44100, 0, "NONE", ""))
            audio.writeframes(struct.pack("<44100h", *(
                int(8000 * math.sin(i * 440 * math.tau / 44100))
                for i in range(44100))))

    def tearDown(self):
        self.assertEqual(list(self.root.glob(".ripstream-*")), [])

    def test_mp3(self):
        original = self.source.read_bytes()
        export(self.source, self.target, self.cancel, self.events.append)
        [audio] = streams(self.target)
        self.assertEqual(audio["codec_name"], "mp3")
        self.assertEqual(int(audio["bit_rate"]), 192000)
        self.assertAlmostEqual(float(audio["duration"]), 1, delta=0.1)
        self.assertEqual(self.source.read_bytes(), original)
        self.assertEqual(self.events, sorted(self.events))
        self.assertEqual(self.events[0], 0)
        self.assertTrue(any(0 < n < 1 for n in self.events))
        self.assertEqual(self.events[-1], 1)

    def test_sample_video(self):
        target = self.root / "clip.mp4"
        export(LINUX.parent / "Manual" / "sample.mp4", target,
               self.cancel, self.events.append)
        video, audio = streams(target)
        self.assertEqual(video["codec_name"], "h264")
        self.assertEqual(audio["codec_name"], "aac")
        self.assertAlmostEqual(float(video["duration"]), 5, delta=0.2)

    def test_invalid_paths(self):
        with patch("engine.subprocess.Popen") as launch:
            for source, target in [
                (self.root, self.target),
                (self.root / "missing", self.target),
                (Path("https://example.invalid/a.mp4"), self.target),
                (self.source, self.root / "missing" / "out.mp3"),
                (self.source, self.root / "out.m3u8"),
            ]:
                with self.subTest(source=source, target=target):
                    with self.assertRaises(ExportError):
                        export(source, target, self.cancel, self.events.append)
            launch.assert_not_called()

    def test_renamed_playlist(self):
        self.source.write_text("#EXTM3U\n#EXT-X-TARGETDURATION:5\n"
                               "#EXTINF:5,\nmissing.ts\n#EXT-X-ENDLIST\n")
        with self.assertRaisesRegex(ExportError, "supported local"):
            export(self.source, self.target, self.cancel, self.events.append)
        self.assertFalse(self.target.exists())

    def test_audio_cannot_make_video(self):
        target = self.root / "clip.mp4"
        with self.assertRaises(ExportError):
            export(self.source, target, self.cancel, self.events.append)
        self.assertFalse(target.exists())

    def test_collision(self):
        self.target.write_bytes(b"original")
        with self.assertRaisesRegex(ExportError, "already exists"):
            export(self.source, self.target, self.cancel, self.events.append)
        self.assertEqual(self.target.read_bytes(), b"original")

    def test_collision_at_publication(self):
        link = os.link

        def concurrent_save(src, dst):
            if dst == self.target:
                dst.write_bytes(b"another export")
            link(src, dst)

        with patch("engine.os.link", concurrent_save):
            with self.assertRaisesRegex(ExportError, "already exists"):
                export(self.source, self.target, self.cancel, self.events.append)
        self.assertEqual(self.target.read_bytes(), b"another export")
        self.assertNotIn(1, self.events)

    def test_drive_without_hard_links(self):
        with patch("engine.os.link", side_effect=OSError(errno.EOPNOTSUPP, "Unsupported")):
            export(self.source, self.target, self.cancel, self.events.append)
        self.assertEqual(streams(self.target)[0]["codec_name"], "mp3")
        self.assertEqual(self.events[-1], 1)

    def test_collision_during_no_replace_rename(self):
        def concurrent_save(src, dst):
            if dst == self.target:
                dst.write_bytes(b"another export")
            _rename_new(src, dst)

        with patch("engine.os.link", side_effect=OSError(errno.EPERM, "Links disabled")), \
                patch("engine._rename_new", concurrent_save):
            with self.assertRaisesRegex(ExportError, "already exists"):
                export(self.source, self.target, self.cancel, self.events.append)
        self.assertEqual(self.target.read_bytes(), b"another export")
        self.assertNotIn(1, self.events)

    def test_linux_no_replace_flag_and_collision_error(self):
        with patch("engine.os", wraps=os) as platform_os, patch("engine.sys") as platform, \
                patch("engine.ctypes.CDLL") as libc, patch("engine.ctypes.get_errno", return_value=errno.EEXIST):
            platform_os.name = "posix"
            platform.platform = "linux"
            rename = libc.return_value.renameat2
            rename.return_value = -1
            with self.assertRaises(FileExistsError):
                _rename_new(self.source, self.target)
            rename.assert_called_once_with(-100, os.fsencode(self.source), -100, os.fsencode(self.target), 1)

    def test_unsupported_drive_stops_before_encoding(self):
        with patch("engine.os.link", side_effect=OSError(errno.ENOTSUP, "Unsupported")), \
                patch("engine._rename_new", side_effect=OSError(errno.EINVAL, "Unsupported")), \
                patch("engine.subprocess.Popen") as launch:
            with self.assertRaisesRegex(ExportError, "home folder"):
                export(self.source, self.target, self.cancel, self.events.append)
            launch.assert_not_called()
        self.assertFalse(self.target.exists())
        self.assertNotIn(1, self.events)

    def test_full_drive_preserves_input_and_reports_recovery(self):
        original = self.source.read_bytes()
        with patch("engine.os.link", side_effect=OSError(errno.ENOSPC, "Full")), \
                patch("engine._rename_new") as rename:
            with self.assertRaisesRegex(ExportError, "Free some space"):
                export(self.source, self.target, self.cancel, self.events.append)
            rename.assert_not_called()
        self.assertEqual(original, self.source.read_bytes())
        self.assertFalse(self.target.exists())
        self.assertNotIn(1, self.events)

    def test_cancel_before_start(self):
        self.cancel.set()
        with self.assertRaises(Cancelled):
            export(self.source, self.target, self.cancel, self.events.append)
        self.assertFalse(self.target.exists())

    def test_cancel_after_encoding_starts(self):
        def stop(fraction):
            if fraction > 0:
                self.cancel.set()

        with self.assertRaises(Cancelled):
            export(self.source, self.target, self.cancel, stop)
        self.assertFalse(self.target.exists())


if __name__ == "__main__":
    unittest.main()
