"""Black-box offline checks. Run python -m unittest discover -s tests -v."""

import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import unittest


TESTS = Path(__file__).resolve().parent
SCRIPT = TESTS.parent / "ripstream.py"
DOUBLE = TESTS / "fake_ytdlp.py"
CHANNEL = "https://www.youtube.com/@Example"
WATCH = "https://www.youtube.com/watch?v="
OLD = "clip0000001"
RECENT = "clip0000002"
NEXT = "clip0000003"
LIVE = "clip0000004"
EXTRA = "clip0000005"


def clip(media_id, title="An example", status="not_live", **metadata):
    return dict(id=media_id, title=title, live_status=status, **metadata)


class SubscriberTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(prefix="ripstream test ", dir=os.environ.get("RIPSTREAM_TEST_TMP"))
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name).resolve()
        self.config = self.root / "subscriptions.json"
        self.state = self.root / "state"
        self.library = self.root / "library"
        self.journal = self.root / "requests.jsonl"
        self.env = dict(os.environ, RIPSTREAM_YTDLP=str(DOUBLE), RIPSTREAM_TEST_ROOT=str(self.root),
                        PYTHONDONTWRITEBYTECODE="1", PYTHONUTF8="1", PYTHONIOENCODING="utf-8",
                        TMPDIR=str(self.root), TEMP=str(self.root), TMP=str(self.root))
        self.configure()

    def configure(self, *, url=CHANNEL, folder="Example", backfill=0):
        self.config.write_text(json.dumps({
            "interval_minutes": 30,
            "channels": [{"url": url, "folder": folder, "backfill": backfill}],
        }), encoding="utf-8")

    def poll(self, entries, *, fail=(), scan_failure=False, invalid=False):
        fixture = dict(entries=entries, fail=fail, scan_failure=scan_failure)
        (self.root / "fixture.json").write_text(json.dumps(fixture), encoding="utf-8")
        self.journal.write_text("", encoding="utf-8")
        # Every poll starts a fresh process, so repeats also exercise persistent state.
        result = subprocess.run(
            [sys.executable, str(SCRIPT), "--once", "--config", str(self.config),
             "--state", str(self.state), "--library", str(self.library)],
            cwd=self.root, env=self.env, capture_output=True, encoding="utf-8",
            errors="replace", timeout=30,
        )
        calls = [json.loads(line) for line in self.journal.read_text(encoding="utf-8").splitlines()]
        self.detail = f"exit={result.returncode}\n{result.stdout}\n{result.stderr}\n{calls}"
        if invalid:
            self.assertNotEqual(result.returncode, 0, self.detail)
            self.assertEqual(calls, [], self.detail)
            self.assertEqual(self.files(), [])
            return []
        if not fail and not scan_failure:
            self.assertEqual(result.returncode, 0, self.detail)
        self.assertTrue(any("--flat-playlist" in call for call in calls), self.detail)
        downloads = [call for call in calls if "--flat-playlist" not in call]
        for call in downloads:
            self.assertRegex(call[-1], r"^https://www\.youtube\.com/watch\?v=[A-Za-z0-9_-]{11}$")
        return [call[-1][len(WATCH):] for call in downloads]

    def files(self):
        return sorted(self.library.rglob("*.mkv"))

    def saved(self, *ids):
        files = self.files()
        self.assertEqual(len(files), len(ids), self.detail)
        actual = []
        for file in files:
            self.assertTrue(file.resolve().is_relative_to(self.library / "Example"), file)
            match = re.search(r"\[([A-Za-z0-9_-]{11})\]\.mkv$", file.name)
            self.assertIsNotNone(match, file)
            media_id = match.group(1)
            self.assertEqual(file.read_bytes(), (media_id + "\n").encode("ascii") * 1024, file)
            actual.append(media_id)
        self.assertCountEqual(actual, ids, self.detail)

    def test_start_with_future_uploads_then_restart(self):
        baseline = [clip(RECENT), clip(OLD)]
        self.assertEqual(self.poll(baseline), [])
        self.saved()
        self.assertEqual(self.poll([clip(NEXT, "First new video")] + baseline), [NEXT], self.detail)
        self.saved(NEXT)
        original = self.files()[0]
        self.assertIn("First new video", original.name)
        self.assertEqual(self.poll([clip(NEXT, "Edited title"), clip(RECENT)]), [])
        self.assertEqual(self.files(), [original])

    def test_backfill_latest_only_and_new_uploads(self):
        self.configure(backfill=2)
        feed = [clip(NEXT), clip(RECENT), clip(OLD)]
        self.assertCountEqual(self.poll(feed), [NEXT, RECENT], self.detail)
        self.saved(NEXT, RECENT)
        self.assertEqual(self.poll(feed), [])
        self.assertEqual(self.poll([clip(EXTRA)] + feed), [EXTRA])
        self.saved(NEXT, RECENT, EXTRA)

    def test_failed_first_listing_does_not_consume_initial_backfill(self):
        self.configure(backfill=1)
        feed = [clip(RECENT), clip(OLD)]
        self.assertEqual(self.poll(feed, scan_failure=True), [])
        self.saved()
        self.assertEqual(self.poll(feed), [RECENT], self.detail)
        self.saved(RECENT)
        self.assertEqual(self.poll(feed), [])

    def test_failed_transfer_is_retried_without_duplicate(self):
        self.poll([clip(OLD)])
        feed = [clip(NEXT), clip(RECENT), clip(OLD)]
        first = self.poll(feed, fail=[NEXT])
        self.assertIn(NEXT, first, self.detail)
        completed = [value for value in first if value != NEXT]
        self.saved(*completed)
        self.assertCountEqual(self.poll(feed), [NEXT] + ([] if RECENT in completed else [RECENT]))
        self.saved(NEXT, RECENT)
        self.assertEqual(self.poll(feed), [])

    def test_scheduled_and_live_recording_becomes_available(self):
        # A stream listed on the very first poll is still new once it finishes.
        for stage in ("is_upcoming", "is_live", "post_live"):
            self.assertEqual(self.poll([clip(LIVE, status=stage), clip(OLD)]), [], stage)
        complete = [clip(LIVE, "Finished stream", "was_live"), clip(OLD)]
        self.assertEqual(self.poll(complete), [LIVE], self.detail)
        self.assertEqual(self.poll(complete), [])
        self.saved(LIVE)

    def test_duplicate_rows_and_same_title_are_distinct_by_id(self):
        self.poll([clip(OLD)])
        feed = [clip(NEXT, "Same title"), clip(NEXT, "Another title"), clip(RECENT, "Same title"), clip(OLD)]
        self.assertCountEqual(self.poll(feed), [NEXT, RECENT], self.detail)
        self.saved(NEXT, RECENT)
        for file in self.files():
            self.assertNotEqual(file.parent, self.library)
        self.assertEqual(self.poll(feed), [])

    def test_untrusted_metadata_cannot_change_address_or_destination(self):
        self.poll([clip(OLD)])
        valid = "abc-D_Ef9z0"
        hostile = "../../outside\\name:*?\"<>|\n café / 📹"
        feed = [clip("../bad/path"), clip("tiny"), clip("123456789012"),
                clip("bad/0000000"), clip(valid, hostile, url="https://unrelated.invalid/watch"),
                clip(OLD)]
        self.assertEqual(self.poll(feed), [valid], self.detail)
        self.saved(valid)
        self.assertNotRegex(self.files()[0].name, r'[\x00-\x1f\\/:*?"<>|]')
        self.assertEqual(list(self.root.rglob("*.mkv")), self.files())

    def test_bad_channel_addresses(self):
        for address in ("https://www.youtube.com.example.invalid/@Example", "file:///etc/hosts",
                        "https://www.youtube.com@other.invalid/@Example", "https://localhost/@Example",
                        "--exec command"):
            with self.subTest(address=address):
                self.configure(url=address, backfill=1)
                self.poll([clip(NEXT)], invalid=True)

    def test_folder_must_stay_in_library(self):
        for folder in ("../escape", r"..\escape", ".", "..", str(self.root / "elsewhere")):
            with self.subTest(folder=folder):
                self.configure(folder=folder, backfill=1)
                self.poll([clip(NEXT)], invalid=True)
                self.assertFalse((self.root / "escape").exists())
                self.assertFalse((self.root / "elsewhere").exists())


if __name__ == "__main__":
    unittest.main()
