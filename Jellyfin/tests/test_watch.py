"""No network access. Only synthetic files in a private temporary library."""
import hashlib
import http.client
import json
import os
from pathlib import Path
import sqlite3
import stat
import tempfile
import unittest
from unittest.mock import patch
from urllib.parse import parse_qs, urlsplit

import sys
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import watch_once as watch


class WatchTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(dir=os.getenv("RIPSTREAM_TEST_TMP", Path(__file__).parent))
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.library = self.root / "library"
        self.relative = "Watch Once/Example/A video [clip0000001].mkv"
        self.file = self.library / self.relative
        self.file.parent.mkdir(parents=True)
        self.file.write_bytes(b"original")
        self.db = sqlite3.connect(":memory:")
        self.addCleanup(self.db.close)
        self.db.execute("CREATE TABLE videos(source TEXT,id TEXT,title TEXT,status TEXT,path TEXT,digest TEXT,"
                        "watched REAL,PRIMARY KEY(source,id))")
        self.db.execute("INSERT INTO videos VALUES('sample','clip0000001','A video','saved',?,?,NULL)",
                        (self.relative, hashlib.sha256(b"original").hexdigest()))
        self.db.commit()
        self.server = "http://jellyfin:8096/prefix"
        self.user = "a" * 32
        self.options = dict(server=self.server, mode="delete", user_id=self.user, library_path="/media/ripstream")
        self.config = {"watch_once": self.options}
        self.clock = 1700000000
        self.item = {"Id": "b"*32, "Path": "/media/ripstream/" + self.relative,
                     "UserData": {"Played": True, "IsFavorite": False}}
        self.items = [self.item]
        self.sessions = []
        self.key = self.root / "jellyfin.key"
        self.key.write_text("dummy-key\n")
        self.enterContext(patch.dict(os.environ, RIPSTREAM_JELLYFIN_KEY_FILE=str(self.key)))
        self.enterContext(patch.object(watch, "_LOG"))
        self.enterContext(patch.object(watch.time, "time", side_effect=lambda: self.clock))
        self.http = self.enterContext(patch.object(http.client, "HTTPConnection"))
        self.tls = self.enterContext(patch.object(http.client, "HTTPSConnection"))
        self.client = self.http.return_value
        self.reply = self.client.getresponse.return_value
        self.reply.status = 200
        self.reply.read.side_effect = self.answer
        self.requests = []
        self.recheck = None

    def answer(self, size):
        args, kwargs = self.client.request.call_args
        method, route = args
        self.assertEqual(method, "GET")
        self.assertEqual(kwargs["headers"]["Authorization"], 'MediaBrowser Token="dummy-key"')
        self.assertNotIn("dummy-key", route)
        url = urlsplit(route)
        self.requests.append(url)
        if url.path == "/prefix/Sessions":
            return json.dumps(self.sessions).encode()
        self.assertEqual(url.path, "/prefix/Items")
        query = parse_qs(url.query)
        self.assertEqual(query["UserId"], [self.options["user_id"]])
        self.assertEqual(query["Fields"], ["Path"])
        if "Ids" in query and self.recheck:
            self.recheck()
        start = int(query["StartIndex"][0])
        limit = int(query["Limit"][0])
        return json.dumps(dict(Items=self.items[start:start+limit], StartIndex=start,
                               TotalRecordCount=len(self.items))).encode()

    def poll(self):
        return watch.cleanup(self.db, self.library, self.config)

    def state(self):
        return self.db.execute("SELECT status,watched FROM videos").fetchone()

    def test_off_without_network(self):
        for config in ({}, {"watch_once": {}}, {"watch_once": {"mode": "off"}}):
            self.assertEqual(watch.cleanup(self.db, self.library, config), 0)
        self.http.assert_not_called()
        self.tls.assert_not_called()

    def test_default_grace_and_removal_mark(self):
        self.assertEqual(self.poll(), 0)
        first = self.clock
        self.assertEqual(self.state(), ("saved", first))
        self.clock += 86399
        self.assertEqual(self.poll(), 0)
        self.assertTrue(self.file.exists())
        self.clock += 1
        self.assertEqual(self.poll(), 1)
        self.assertFalse(self.file.exists())
        self.assertEqual(self.state(), ("removed", first))
        self.file.write_bytes(b"original")
        self.assertEqual(self.poll(), 0)
        self.assertTrue(self.file.is_file())
        self.http.assert_called_with("jellyfin", 8096, timeout=15)

    def test_minimum_grace_and_dry_run(self):
        self.options.update(grace_hours=1, mode="dry_run")
        self.poll()
        self.clock += 3600
        self.assertEqual(self.poll(), 1)
        self.assertTrue(self.file.exists())
        self.assertEqual(self.state()[0], "saved")
        self.assertIn("would remove", str(watch._LOG.warning.call_args))

    def test_grace_reset_on_protected_item(self):
        for data in ({}, {"Played": True}, {"Played": 1, "IsFavorite": False},
                     {"Played": False, "IsFavorite": False}, {"Played": True, "IsFavorite": True},
                     {"Played": True, "IsFavorite": False, "PlaybackPositionTicks": 100}):
            self.item["UserData"] = dict(Played=True, IsFavorite=False)
            self.poll()
            self.clock += 86400
            self.item["UserData"] = data
            self.assertEqual(self.poll(), 0)
            self.assertEqual(self.state(), ("saved", None))
            self.assertTrue(self.file.exists())

    def test_session_protection_including_different_user_and_paused(self):
        for session in ({"NowPlayingItem":{"Id": "B"*32}, "UserId":"other"},
                        {"PlayState":{"IsPaused": True}, "NowPlayingItem":{"Id":"other", "Path":self.item["Path"]}},
                        {"NowPlayingItem":{}}, {}):
            self.db.execute("UPDATE videos SET watched=NULL")
            self.sessions = []
            self.poll()
            self.clock += 86400
            self.sessions = [session]
            self.assertEqual(self.poll(), 0)
            self.assertTrue(self.file.exists())

    def test_changed_file_and_hard_link(self):
        self.poll()
        self.clock += 86400
        self.file.write_bytes(b"modified")
        self.assertEqual(self.poll(), 0)
        self.assertEqual(self.file.read_bytes(), b"modified")
        self.file.write_bytes(b"original")
        self.poll()
        self.clock += 86400
        other = self.root / "hardlink"
        try:
            other.hardlink_to(self.file)
        except OSError:
            info = list(self.file.stat())
            info[3] = 2
            with self.assertRaises(ValueError):
                watch._signature(os.stat_result(info))
            return
        self.assertEqual(self.poll(), 0)
        self.assertTrue(self.file.exists())
        self.assertTrue(other.exists())

    def test_filename_and_folder_constraints(self):
        for path in (self.relative, "Other/Example/A video [clip0000001].mkv",
                     "Watch Once/../A video [clip0000001].mkv", "/etc/passwd",
                     "Watch Once/Example/A video [clip0000002].mkv", self.relative + ".bak",
                     "Watch Once/Example/extra/A video [clip0000001].mkv", r"Watch Once/..\x/file.mkv"):
            self.assertEqual(bool(watch._valid(path, "clip0000001", "a"*64)), path == self.relative)
        self.db.execute("UPDATE videos SET path='Archive/a/test.mkv'")
        self.poll()
        self.assertTrue(self.file.exists())
        self.http.assert_not_called()

    def test_exact_path_and_single_match(self):
        self.poll()
        self.clock += 86400
        self.item["Path"] = "/elsewhere/" + self.relative
        self.assertEqual(self.poll(), 0)
        self.assertTrue(self.file.exists())
        self.item["Path"] = "/media/ripstream/" + self.relative
        self.items.append(dict(self.item, Id="other"))
        self.poll()
        self.assertEqual(self.state(), ("saved", None))

    def test_redirect_and_bad_responses_fail_closed(self):
        self.poll()
        self.clock += 86400
        self.client.reset_mock()
        self.reply.status = 302
        self.reply.headers = {"Location":"https://unrelated.invalid/"}
        self.assertEqual(self.poll(), 0)
        self.assertEqual(self.client.request.call_count, 1)
        self.tls.assert_not_called()
        self.reply.status = 200
        for body in (b"broken", b'{"Items":[],"TotalRecordCount":1}', b'{"Items":[{}]}'):
            self.reply.read.side_effect = lambda size: body
            self.assertEqual(self.poll(), 0)
        self.reply.read.side_effect = OSError("dummy-key")
        self.assertEqual(self.poll(), 0)
        self.assertNotIn("dummy-key", str(watch._LOG.warning.call_args_list))
        self.assertTrue(self.file.exists())

    def test_reject_invalid_config(self):
        for updates in ({"grace_hours":0}, {"grace_hours":True}, {"grace_hours":.9}, {"grace_hours":"1"},
                        {"mode":"Delete"}, {"library_path":"../media"}, {"user_id":""},
                        {"server":"http://user:pass@host"}, {"server":"file:///tmp/"},
                        {"server":"https://host/?token=test"}):
            self.assertEqual(watch.cleanup(self.db, self.library, {"watch_once": self.options | updates}), 0)
        self.key.unlink()
        self.assertEqual(self.poll(), 0)
        self.http.assert_not_called()
        self.tls.assert_not_called()

    def test_new_viewer_must_wait_for_grace_again(self):
        self.poll()
        self.clock += 86401
        self.options["user_id"] = "c"*32
        self.assertEqual(self.poll(), 0)
        self.assertEqual(self.state(), ("saved", self.clock))

    def test_paged_listing(self):
        self.items = [dict(Id=str(i),Path=f"/other/{i}") for i in range(233)] + [self.item]
        self.poll()
        self.assertEqual(len(self.requests), 3)
        self.assertEqual(self.state(), ("saved", self.clock))

    def test_favorite_changed_during_hash(self):
        self.poll()
        self.clock += 86400
        self.recheck = lambda: self.item["UserData"].update(IsFavorite=True)
        self.assertEqual(self.poll(), 0)
        self.assertTrue(self.file.exists())

    def test_playback_started_during_hash(self):
        self.poll()
        self.clock += 86400
        self.recheck = lambda: self.sessions.append({"NowPlayingItem": self.item})
        self.assertEqual(self.poll(), 0)
        self.assertTrue(self.file.exists())

    def test_file_swapped_after_hash(self):
        self.poll()
        self.clock += 86400
        self.recheck = lambda: self.file.write_bytes(b"changed")
        self.assertEqual(self.poll(), 0)
        self.assertEqual(self.file.read_bytes(), b"changed")

    def test_linked_parent(self):
        self.poll()
        self.clock += 86400
        old = self.file.parent
        moved = self.root / "protected"
        old.rename(moved)
        try:
            old.symlink_to(moved, target_is_directory=True)
        except OSError:
            # Standard Windows users may be unable to create symlinks. Verify
            # identical rejection of a synthetic linked-directory stat result.
            info = list(moved.stat())
            info[0] = stat.S_IFLNK | 0o777
            with self.assertRaises(ValueError):
                watch._signature(os.stat_result(info), True)
            self.assertTrue((moved / self.file.name).exists())
            return
        self.assertEqual(self.poll(), 0)
        self.assertTrue((moved / self.file.name).exists())


if __name__ == "__main__":
    unittest.main()

