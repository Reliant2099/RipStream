"""Exercise the scheduler, single-video path and optional cleanup together."""
import json
import os
import sys
import tempfile
import unittest
from argparse import Namespace
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import ripstream as app


class WorkflowTests(unittest.TestCase):
    def setUp(self):
        root = Path(self.enterContext(tempfile.TemporaryDirectory(dir=os.getenv("RIPSTREAM_TEST_TMP")))).resolve()
        self.library = root / "library"
        self.state = root / "state"
        self.state.mkdir()
        self.library.mkdir()
        self.db = self.enterContext(app.worker(self.state))
        self.config = root / "subscriptions.json"
        key = root / "jellyfin.key"
        key.write_text("fake-key")
        self.enterContext(patch.dict(os.environ, RIPSTREAM_JELLYFIN_KEY_FILE=str(key)))
        self.feed = [{"title": "Temporary title", "id": "vid00000001", "live_status": "not_live"}]
        self.count = 0
        self.enterContext(patch.object(app, "fetch", side_effect=self.fetch))

    def fetch(self, args, timeout):
        if "--flat-playlist" in args:
            return json.dumps({"entries": self.feed})
        if "--dump-single-json" in args:
            return json.dumps(self.feed[0])
        f = Path(args[args.index("-o")+1]).with_name("media.mkv")
        f.write_bytes(b"fake media")
        self.count += 1
        return str(f)

    def test_watch_once_and_repeat(self):
        self.config.write_text(json.dumps({
            "channels": [{"url": "https://youtube.com/@Demo/streams", "folder": "Demo",
                          "backfill": 1, "temporary": True}], "reserve_mb": 0,
            "watch_once": {"mode": "delete", "server": "http://jellyfin:8096", "user_id": "a"*32,
                           "library_path": "/media/ripstream", "grace_hours": 1}
        }))
        opts = app.settings(self.config)
        relative = "Watch Once/Demo/Temporary title [vid00000001].mkv"
        file = self.library / relative
        def get(server, key, endpoint, **kwargs):
            if endpoint == "Sessions":
                return []
            return {"TotalRecordCount": 1, "Items": [{
                "Id": "b"*32, "Path": "/media/ripstream/" + relative,
                "UserData": {"Played": True, "IsFavorite": False}}]}
        with patch.object(app.watch_once, "_get", side_effect=get):
            with patch.object(app.watch_once.time, "time", return_value=1700000000):
                self.assertEqual(app.cycle(opts, self.db, self.state, self.library), 0)
                self.assertTrue(file.is_file())
            with patch.object(app.watch_once.time, "time", return_value=1700003700):
                self.assertEqual(app.cycle(opts, self.db, self.state, self.library), 0)
                self.assertFalse(file.exists())
                self.assertEqual(app.cycle(opts, self.db, self.state, self.library), 0)
                self.assertEqual(self.count, 1)

    def test_manual_one_video(self):
        args = Namespace(video="https://youtu.be/vid00000001?t=4", temporary=True)
        for _ in range(2):
            app.manual(args, self.db, self.state, self.library, 0)
        self.assertEqual(self.count, 1)
        self.assertTrue((self.library / "Watch Once/Requests/Temporary title [vid00000001].mkv").exists())
        for link in ["http://youtube.com/watch?v=vid00000001", "https://youtu.be.attacker.test/vid00000001",
                     "file:///tmp/title", "https://www.youtube.com/@a"]:
            with self.assertRaises(ValueError):
                app.video_id(link)

    def test_unmanaged_existing_file_never_adopted(self):
        f = self.library / "Watch Once" / "Requests" / "My video [vid00000001].mkv"
        f.parent.mkdir(parents=True)
        f.write_bytes(b"original")
        app.manual(Namespace(video="https://www.youtube.com/watch?v=vid00000001", temporary=True),
                   self.db, self.state, self.library, 0)
        self.assertEqual(self.db.execute("SELECT status,digest FROM videos").fetchone(), ("existing", None))
        self.assertEqual(f.read_bytes(), b"original")
        self.assertEqual(self.count, 0)

    def test_no_clobber(self):
        source = self.state / "new"
        source.write_bytes(b"new")
        f = self.library / "existing.mkv"
        f.write_bytes(b"original")
        with self.assertRaises(FileExistsError):
            app.publish(source, f, 0)
        self.assertEqual(f.read_bytes(), b"original")
        self.assertEqual([f], list(self.library.iterdir()))

    def test_exclusive_worker(self):
        with self.assertRaises(app.sqlite3.OperationalError):
            with app.worker(self.state):
                self.fail("Second worker acquired the same database")

