"""Exercise the GTK window under xvfb-run or a Linux desktop display."""

import os
from pathlib import Path
import shutil
from tempfile import TemporaryDirectory
import time
import unittest
from unittest.mock import patch
import wave

try:
    import gi
except ImportError:
    raise unittest.SkipTest("PyGObject is unavailable")

gi.require_version("Gtk", "3.0")
from gi.repository import Gtk

if not Gtk.init_check()[0]:
    raise unittest.SkipTest("Run under xvfb-run -a or a graphical session")

import ripstream as ui


def pump_until(condition, timeout=5):
    deadline = time.monotonic() + timeout
    while not condition():
        if time.monotonic() > deadline:
            raise AssertionError("Timed out waiting for the GTK window")
        ui.GLib.MainContext.default().iteration(False)
        time.sleep(0.005)


class WindowTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        ui.install_style()

    def setUp(self):
        self.app = ui.Converter()
        self.addCleanup(self.app.destroy)
        self.app.show_all()

    def test_idle_and_format(self):
        app = self.app
        self.assertFalse(app.action.get_sensitive())
        self.assertFalse(app.reveal.get_visible())
        if target := os.environ.get("RIPSTREAM_SCREENSHOT"):
            drawn = []
            clock = app.get_frame_clock()
            handler = clock.connect("after-paint", lambda *_: drawn.append(True))
            app.queue_draw()
            pump_until(lambda: drawn)
            clock.disconnect(handler)
            window = app.get_window()
            image = ui.Gdk.pixbuf_get_from_window(
                window, 0, 0, window.get_width(), window.get_height()
            )
            self.assertTrue(image.savev(target, "png", [], []))
        app.select_source(Path("/tmp/sample.mp4"))
        self.assertEqual(app.destination.name, "sample (converted).mp4")
        app.mp3.clicked()
        self.assertEqual(app.destination.name, "sample (converted).mp3")
        self.assertEqual(app.action.get_label(), "Convert to MP3")

    @patch("ripstream.export", side_effect=ui.ExportError("File exists"))
    def test_error(self, export):
        app = self.app
        app.select_source(Path("/tmp/sample.mp4"))
        app.action.clicked()
        pump_until(lambda: app.cancel_event is None)
        self.assertEqual(app.status.get_text(), "File exists")
        self.assertFalse(app.reveal.get_visible())
        self.assertTrue(app.action.get_sensitive())

    @patch("ripstream.export")
    def test_public_link_is_opt_in_and_keeps_local_selection(self, export):
        app = self.app
        app.select_source(Path("/tmp/example.mp4"))
        app.online.clicked()
        self.assertFalse(app.action.get_sensitive())
        app.link.set_text("https://example.invalid/unsupported")
        self.assertFalse(app.action.get_sensitive())
        app.link.set_text("https://youtu.be/vid00000001?si=tracking")
        self.assertTrue(app.action.get_sensitive())
        app.mp3.clicked()
        self.assertEqual(app.destination.name, "YouTube vid00000001.mp3")
        app.local.clicked()
        self.assertEqual(app.source, Path("/tmp/example.mp4"))
        self.assertEqual(app.destination.name, "example (converted).mp3")
        app.online.clicked()
        export.assert_not_called()
        self.assertEqual(app.action.get_label(), "Download MP3")
        app.action.clicked()
        pump_until(lambda: app.cancel_event is None)
        self.assertEqual(export.call_args.args[0], "https://www.youtube.com/watch?v=vid00000001")
        self.assertTrue(app.reveal.get_visible())

    @patch("ripstream.export")
    def test_cancel_and_close(self, export):
        def wait_for_cancel(source, destination, event, progress):
            progress(0.5)
            if event.wait(5):
                raise ui.Cancelled()

        export.side_effect = wait_for_cancel
        app = self.app
        app.select_source(Path("/tmp/sample.mp4"))
        app.action.clicked()
        pump_until(lambda: app.bar.get_fraction() == 0.5)
        self.assertFalse(app.form.get_sensitive())
        app.action.clicked()
        pump_until(lambda: app.cancel_event is None)
        self.assertTrue(app.form.get_sensitive())
        self.assertFalse(app.reveal.get_visible())
        self.assertIn("cancelled", app.status.get_text())
        app.action.clicked()
        event = app.cancel_event
        app.close()
        pump_until(lambda: not app.get_visible())
        self.assertTrue(event.is_set())
        self.assertIsNone(app.cancel_event)

    @unittest.skipUnless(shutil.which("ffmpeg") and shutil.which("ffprobe"), "Missing FFmpeg")
    def test_local_mp3(self):
        with TemporaryDirectory() as folder:
            source = Path(folder) / "silence.wav"
            with wave.open(str(source), "wb") as audio:
                audio.setparams((1, 2, 44100, 0, "NONE", ""))
                audio.writeframes(bytes(44100))
            app = self.app
            app.select_source(source)
            app.mp3.clicked()
            app.action.clicked()
            pump_until(lambda: app.cancel_event is None, timeout=15)
            self.assertTrue(app.reveal.get_visible(), app.status.get_text())
            self.assertEqual(app.bar.get_fraction(), 1)
            self.assertGreater(app.destination.stat().st_size, 0)
