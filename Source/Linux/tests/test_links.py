"""Exercise manual public links without making network requests."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
from threading import Event
import unittest
from unittest.mock import patch

LINUX = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(LINUX))
import engine
from links import video_link


class LinkTests(unittest.TestCase):
    def test_one_video_canonicalization(self):
        for text, site, canonical in (
            ("youtu.be/aBcdefg-1_2?si=abc", "YouTube", "www.youtube.com/watch?v=aBcdefg-1_2"),
            ("youtube.com/watch?v=aBcdefg-1_2&list=xx", "YouTube", "www.youtube.com/watch?v=aBcdefg-1_2"),
            ("m.youtube.com/shorts/aBcdefg-1_2/", "YouTube", "www.youtube.com/watch?v=aBcdefg-1_2"),
            ("music.youtube.com/watch?v=aBcdefg-1_2", "YouTube", "www.youtube.com/watch?v=aBcdefg-1_2"),
            ("www.instagram.com/user/reels/ab-12/?igsh=a", "Instagram", "www.instagram.com/reel/ab-12/"),
            ("www.instagram.com/p/abc123/", "Instagram", "www.instagram.com/p/abc123/"),
            ("twitter.com/user/status/123/video/1?ref=s", "X", "x.com/user/status/123/video/1"),
            ("www.x.com/i/web/status/123", "X", "x.com/i/web/status/123"),
            ("m.tiktok.com/@demo/video/123?lang=en", "TikTok", "www.tiktok.com/@demo/video/123"),
            ("player.vimeo.com/video/123", "Vimeo", "vimeo.com/123"),
            ("facebook.com/watch/?v=123&ref=foo", "Facebook", "www.facebook.com/watch/?v=123"),
            ("m.facebook.com/reel/123/", "Facebook", "www.facebook.com/reel/123"),
            ("facebook.com/host/videos/123/", "Facebook", "www.facebook.com/host/videos/123"),
        ):
            with self.subTest(text=text):
                video = video_link("https://" + text)
                self.assertEqual(video.site, site)
                self.assertEqual(video.url, "https://" + canonical)
                self.assertEqual(video_link(video.url), video)

    def test_invalid_or_ambiguous_links_never_launch_tools(self):
        bad = ("", "--exec test", "http://vimeo.com/123", "https://vimeo.com:443/123",
               "file:///video.mp4", "https://127.0.0.1/clip", "https://vimeo.com.example.invalid/123",
               "https://vimeo.com@other.invalid/123", "https://name@vimeo.com/123",
               "https://vimeo.com/1\n23", "https://vimeo.com/123\\abc", "https://vimeo.com/../123",
               "https://youtube.com/watch?v=vid00000001&v=vid00000002", "https://youtu.be/no",
               "https://www.youtube.com/playlist?list=x", "https://youtube.com/@host/videos",
               "https://youtube.com/watch?v=vid00000001%0a", "https://youtube.com//watch?v=vid00000001",
               "https://tiktok.com/@demo", "https://vm.tiktok.com/abc", "https://instagram.com/reels/audio",
               "https://facebook.com/watch?v=1&v=2", "https://x.com/user/status/123?x=" + "0" * 4096)
        with patch("engine.subprocess.Popen") as launch:
            for text in bad:
                with self.subTest(text=text[:80]):
                    self.assertIsNone(video_link(text))
                    with self.assertRaises(engine.ExportError):
                        engine.export(text, Path("out.mp3"), Event(), lambda value: None)
            launch.assert_not_called()


class DownloadTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(TemporaryDirectory())).resolve()
        self.cancel = Event()
        self.events = []
        self.source = "https://youtu.be/vid00000001?si=private-tracker"
        self.target = self.root / "export.mp4"

    def tearDown(self):
        self.assertFalse(list(self.root.glob(".ripstream-*")))

    def run_export(self):
        engine.export(self.source, self.target, self.cancel, self.events.append)

    def test_missing_dependency_cannot_start_network_or_publish(self):
        with patch("engine.shutil.which", return_value=None), patch("engine.subprocess.Popen") as launch:
            with self.assertRaisesRegex(engine.ExportError, "Install yt-dlp"):
                self.run_export()
            launch.assert_not_called()
        self.assertFalse(self.target.exists())

    def test_collision_prevents_download(self):
        self.target.write_bytes(b"original")
        with patch("engine._run") as run, self.assertRaisesRegex(engine.ExportError, "already exists"):
            self.run_export()
        run.assert_not_called()
        self.assertEqual(self.target.read_bytes(), b"original")

    def test_signed_out_download_then_real_conversion(self):
        run = engine._run
        calls = []

        def fake(command, work, cancel, on_line, *, download=False):
            if not download:
                self.assertNotIn("https", " ".join(command))
                return run(command, work, cancel, on_line)
            calls.append(command)
            self.assertEqual(command[-2:], ["--", "https://www.youtube.com/watch?v=vid00000001"])
            for option in ("--ignore-config", "--no-plugin-dirs", "--no-cookies", "--no-cookies-from-browser",
                           "--no-playlist", "--no-cache-dir", "--abort-on-unavailable-fragments"):
                self.assertIn(option, command)
            self.assertEqual(command[command.index("--playlist-items") + 1], "1")
            shutil.copyfile(LINUX.parent / "Manual/sample.mp4", work / "source.mp4")

        with patch("engine._run", side_effect=fake), patch("engine.shutil.which", return_value="yt-dlp"):
            for ext, codecs in ((".mp4", ["h264", "aac"]), (".mp3", ["mp3"])):
                self.target = self.target.with_suffix(ext)
                self.run_export()
                data = subprocess.check_output(["ffprobe", "-v", "error", "-show_entries", "stream=codec_name",
                                                "-of", "json", str(self.target)])
                self.assertEqual([stream["codec_name"] for stream in json.loads(data)["streams"]], codecs)
                self.assertEqual(self.events[-1], 1.0)
        self.assertEqual(len(calls), 2)

    @unittest.skipUnless(os.environ.get("RIPSTREAM_TEST_YTDLP"), "Set RIPSTREAM_TEST_YTDLP for offline CLI checks")
    def test_real_downloader_filters_without_network(self):
        tool = Path(os.environ["RIPSTREAM_TEST_YTDLP"]).resolve(strict=True)
        with patch("engine._run") as run, patch("engine.shutil.which", return_value=str(tool)):
            with self.assertRaises(engine.ExportError):
                self.run_export()
        command = run.call_args.args[0]
        self.assertEqual(command[-2:], ["--", "https://www.youtube.com/watch?v=vid00000001"])
        # No URL argument. All extractor data comes from the local fixture.
        info = self.root / "fixture.json"
        for state in (None, "not_live", "is_live", "is_upcoming", "post_live", "was_live"):
            with self.subTest(state=state):
                metadata = {"id": "example", "title": "Test", "webpage_url": "https://example.invalid/test",
                            "ext": "mp4", "url": "https://example.invalid/video.mp4", "acodec": "aac",
                            "vcodec": "h264", "extractor": "Generic", "extractor_key": "Generic"}
                if state is not None:
                    metadata.update(live_status=state, is_live=state == "is_live")
                info.write_text(json.dumps(metadata))
                result = subprocess.run(command[:-2] + ["--simulate", "--load-info-json", str(info), "--print", "id"],
                                        cwd=self.root, timeout=30, capture_output=True, text=True, check=True)
                self.assertEqual(result.stdout.strip(), "example" if state in (None, "not_live", "was_live") else "")

    def test_cancel_after_retrieval_keeps_original_and_cleans_staging(self):
        def cancel(command, work, event, on_line, *, download):
            (work / "source.mp4").write_bytes(b"temporary")
            event.set()

        with patch("engine._run", side_effect=cancel), patch("engine.shutil.which", return_value="yt-dlp"):
            with self.assertRaises(engine.Cancelled):
                self.run_export()
        self.assertFalse(self.target.exists())
        self.assertNotIn(1, self.events)

    def test_incomplete_download_stays_private(self):
        def incomplete(command, work, event, on_line, *, download):
            (work / "source.mp4.part").write_bytes(b"partial")

        with patch("engine._run", side_effect=incomplete), patch("engine.shutil.which", return_value="yt-dlp"):
            with self.assertRaisesRegex(engine.ExportError, "No completed recording"):
                self.run_export()
        self.assertFalse(self.target.exists())

    def test_provider_errors_omit_sensitive_output(self):
        for text, message in (("Private video", "sign-in"), ("429", "limiting"), ("no such option", "Update"),
                              ("unknown error", "Download failed")):
            with self.subTest(text=text), self.assertRaisesRegex(engine.ExportError, message) as error:
                engine._run([sys.executable, "-I", "-c", f"raise SystemExit('{text} secret-url')"],
                            self.root, self.cancel, lambda line: None, download=True)
            self.assertNotIn("secret-url", str(error.exception))
