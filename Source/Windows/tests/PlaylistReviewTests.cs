using System;
using System.IO;
using System.Linq;

namespace Cutroom
{
    internal static class PlaylistReviewTests
    {
        static int count;
        static void Check(bool value, string label)
        {
            if (!value) throw new Exception(label);
            count++;
        }

        static void Reject<T>(Action action, string label) where T : Exception
        {
            try { action(); } catch (T) { count++; return; }
            throw new Exception("Expected rejection: " + label);
        }

        static ReviewCandidate Make(string title, string artist, int? duration, string watch)
        {
            return new ReviewCandidate { Title = title, Artist = artist, DurationSeconds = duration, WatchUrl = watch };
        }

        static int Main(string[] args)
        {
            string fixture = args.Length > 0 ? args[0] : Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                @"..\..\tests\fixtures\playlist-review.tsv");
            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "review-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try {
                Run(folder, File.ReadAllText(fixture));
                LinkedCopies(Path.Combine(folder, "linked"));
                CheckVariants(Path.Combine(Path.GetDirectoryName(fixture), "ten-songs.tsv"));
            }
            finally { Directory.Delete(folder, true); }
            Console.WriteLine("Playlist review checks passed " + count);
            return 0;
        }

        static void LinkedCopies(string folder)
        {
            const string apple = "Apple Music", id = "pl.u-Test987", spotify = "1234567890abcdEFGHijkl";
            using (var store = new PlaylistReviewStore(folder)) {
                Check(store.LatestCopy(null, null) == -1, "unlinked reviews are never link matches");
                Reject<FormatException>(() => store.NewPlaylist("Bad", "Test\tBand", apple, id + "?si=test"), "tracking query in ID");
                Reject<FormatException>(() => store.NewPlaylist("Bad", "Test\tBand", "Spotify", id), "provider mismatch");
                Reject<FormatException>(() => store.NewPlaylist("Bad", "Test\tBand", apple, null), "incomplete source");
                store.NewPlaylist("Copy", "One\tBand", apple, id);
                store.Skip(0);
                store.NewPlaylist("Copy", "Two\tBand", apple, id);
                store.SetCandidate(0, -1, Make("Two", "Band", null, ""));
                store.Accept(0, 0);
                store.NewPlaylist("Copy", "Three\tBand", "Spotify", spotify);
                store.OpenPlaylist(1);
            }
            using (var store = new PlaylistReviewStore(folder)) {
                Check(store.Tracks.Single().Status == "Skipped", "earlier linked review survives a new import");
                Check(store.LatestCopy(apple, id) == 2 && store.LatestCopy("Spotify", spotify) == 3,
                    "link recalls newest import independently of active playlist");
                Check(store.LatestCopy(apple, id.ToLowerInvariant()) == -1, "playlist IDs are case sensitive");
                store.OpenPlaylist(store.LatestCopy(apple, id));
                Check(store.Tracks.Single().Status == "Accepted" && store.Name == "Copy (2)", "link and decision survive edits");
            }
        }

        static void CheckVariants(string path)
        {
            var tracks = PlaylistReview.ParseTracks(File.ReadAllText(path));
            Check(tracks.Count == 10 && tracks.All(t => t.Status == "Pending"), "ten tracks await explicit review");
            Check(PlaylistReview.RankedIndices(tracks[0])[0] == 3, "studio first by default");
            Check(PlaylistReview.RankedIndices(tracks[0], true)[0] == 4, "lyric preference breaks a close tie");
            Check(PlaylistReview.MatchNotes(tracks[0], tracks[0].Candidates[4]) == "", "lyric label does not flag a different version");
            Check(PlaylistReview.MatchNotes(tracks[0], tracks[0].Candidates[1]).Contains("cover"), "flag cover");
            Check(PlaylistReview.MatchNotes(tracks[1], tracks[1].Candidates[0]).Contains("Different artist"), "flag namesake");
            string[] warnings = { "live", "clean", "slowed", "sped up", "radio edit", "acoustic", "Duration" };
            for (int i = 0; i < warnings.Length; i++) {
                var track = tracks[i + 2];
                Check(PlaylistReview.MatchNotes(track, track.Candidates[0]).Contains(warnings[i]), warnings[i]);
                if (track.Candidates.Count == 2)
                    Check(PlaylistReview.RankedIndices(track, true)[0] == 1, "prefer requested recording " + track.Title);
            }
            Check(tracks[9].Candidates.Count == 0, "unmatched recording retained");
            var title = new ReviewTrack { Title = "1 + 2 & 3", Artist = "A/B" };
            Check(PlaylistReview.SearchUrl(title, true) == "https://www.youtube.com/results?search_query=A%2FB%201%20%2B%202%20%26%203%20lyrics",
                "search encodes track fields into one query");
        }

        static void Run(string folder, string fixture)
        {
            string history = Path.Combine(folder, ".cutroom-batch-v1.tsv");
            File.WriteAllText(history, "preexisting batch history");
            string sample = Path.Combine(folder, "local-export.mp4");
            File.WriteAllText(sample, "synthetic attachment");
            string canonical = "https://www.youtube.com/watch?v=Example0001";
            string id;
            string state = Path.Combine(folder, PlaylistReviewStore.FileName);
            using (var store = new PlaylistReviewStore(folder))
            {
                Check(!File.Exists(state), "Opening an unused review queue has no state side effect");
                Reject<IOException>(() => { using (new PlaylistReviewStore(folder)) {} }, "concurrent session");
                Check(store.Import(fixture) == 3, "fixture track count");
                ReviewTrack first = store.Tracks[0];
                id = first.Id;
                Check(first.Title == "Harbor Lights" && first.Artist == "North Lantern" &&
                    store.Tracks[1].Title == "Night Ferry" && store.Tracks[2].Title == first.Title, "ordered duplicates");
                Check(store.Tracks.Select(row => row.Id).Distinct().Count() == 3, "unique persistent IDs");
                Check(store.Tracks.All(row => row.Status == "Pending" && !row.AcceptedIndex.HasValue && row.LocalPath == null),
                    "import only supplies metadata");
                Check(first.DurationSeconds == 200 && !store.Tracks[1].DurationSeconds.HasValue, "optional duration");

                var ranked = PlaylistReview.RankedIndices(first);
                Check(ranked[0] == 3 && ranked.IndexOf(0) > 0, "studio beats live recording");
                Check(ranked.IndexOf(2) > ranked.IndexOf(3), "studio beats cover");
                Check(ranked.IndexOf(1) > ranked.IndexOf(3), "same title by different artist");
                Check(first.Candidates[0].Title.EndsWith("(Live)") && !first.AcceptedIndex.HasValue, "ranking is advisory");
                store.SetCandidate(0, -1, Make("Harbor Lights", "North Lantern", 250, null));
                Check(PlaylistReview.RankedIndices(store.Tracks[0])[0] == 3, "similar duration beats distant cut");
                store.SetCandidate(0, -1, Make("Harbor Lights", "North Lantern", 201, ""));
                Check(PlaylistReview.RankedIndices(store.Tracks[0])[0] == 3, "stable candidate ties");

                string saved = File.ReadAllText(state);
                Reject<FormatException>(() => store.Import("Good\tArtist\nBad row"), "partial import");
                Reject<FormatException>(() => store.Import("@candidate\tT\tA"), "candidate without track");
                Reject<FormatException>(() => store.Import("T\tA\n@candidate\tT\tA\t1\t" + sample), "file in metadata");
                Reject<FormatException>(() => store.Import("T\tA\t1\t" + sample), "attached source in track row");
                Reject<FormatException>(() => store.Import("T\tA\nbad\t\t1"), "missing artist");
                Reject<FormatException>(() => store.Import(new string('x', PlaylistReview.MaxImportCharacters + 1)), "oversized input");
                foreach (string duration in new [] { "-1", "3:75", "2:3", "86401", "999999999999999:00" })
                    Reject<FormatException>(() => PlaylistReview.ParseDuration(duration), duration);
                Reject<FormatException>(() => store.SetCandidate(0, -1, Make("T", "A", 0, "")), "invalid duration");
                Reject<FormatException>(() => store.SetCandidate(0, 0, Make("T", "A", 1, "https://youtube.com.evil.test/watch?v=Example0001")), "lookalike host");
                Check(File.ReadAllText(state) == saved && store.Tracks.Count == 3, "failed edits preserve queue file and view");
                Check(PlaylistReview.CanonicalWatchUrl("https://youtu.be/Example0001?t=8") == canonical, "watch URL canonicalization");
                Reject<InvalidOperationException>(() => store.AttachLocalFile(0, sample), "file before acceptance");
                Reject<ArgumentException>(() => store.Accept(2, 0), "accept absent candidate");
                store.Accept(0, 3);
                Reject<ArgumentException>(() => store.AttachLocalFile(0, canonical), "watch URL as source");
                Reject<ArgumentException>(() => store.AttachLocalFile(0, @"\\server\share\a.mp3"), "UNC source");
                Reject<ArgumentException>(() => store.AttachLocalFile(0, @"\\.\COM1"), "device source");
                Reject<ArgumentException>(() => store.AttachLocalFile(0, "C:partial.mp3"), "relative drive path");
                Reject<IOException>(() => store.AttachLocalFile(0, sample + ".missing"), "missing source");
                store.AttachLocalFile(0, sample);
                store.Accept(0, 3);
                Check(store.Tracks[0].LocalPath == sample && store.Tracks[0].Candidates[3].WatchUrl == canonical,
                    "same acceptance keeps the distinct local attachment");
                // Equivalent display input is canonicalized before comparison and must not require a disk write.
                using (var reader = new FileStream(state, FileMode.Open, FileAccess.Read, FileShare.Read))
                    store.SetCandidate(0, 3, Make(" Harbor Lights ", "North Lantern", 201, "https://youtu.be/Example0001?t=2"));
                Check(store.Tracks[0].Status == "Accepted" && store.Tracks[0].LocalPath == sample,
                    "unchanged accepted candidate keeps the file");
                store.SetCandidate(0, 1, Make("Harbor Lights", "Signal House (revised)", 200, ""));
                Check(store.Tracks[0].AcceptedIndex == 3 && store.Tracks[0].LocalPath == sample,
                    "editing a different candidate keeps the file");
                store.SetCandidate(0, -1, Make("Harbor Lights", "Another Artist", 203, ""));
                Check(store.Tracks[0].AcceptedIndex == 3 && store.Tracks[0].LocalPath == sample,
                    "adding an alternative keeps the file");
                store.Skip(1);
                store.SetCandidate(1, 0, Make("Night Ferry (Edit)", "Signal House", 90, ""));
                store.SetCandidate(1, -1, Make("Night Ferry", "Signal House", 110, ""));
                Check(store.Tracks[1].Status == "Skipped" && !store.Tracks[1].AcceptedIndex.HasValue,
                    "a skipped track stays skipped when its alternatives change");
            }
            File.Delete(sample);
            using (var resumed = new PlaylistReviewStore(folder))
            {
                Check(resumed.Tracks[0].Id == id && resumed.Tracks[0].Status == "Accepted" &&
                    resumed.Tracks[0].AcceptedIndex == 3 && resumed.Tracks[0].LocalPath == sample,
                    "decision, missing attachment and stable ID survive restart");
                Check(resumed.Tracks[1].Status == "Skipped", "skip survives restart");
                Check(resumed.Tracks[0].Candidates[1].Artist == "Signal House (revised)" &&
                    resumed.Tracks[0].Candidates[6].Artist == "Another Artist", "unrelated edits survive restart");
                resumed.Accept(0, 0);
                Check(resumed.Tracks[0].LocalPath == null, "new candidate loses old attachment");
                File.WriteAllText(sample, "synthetic");
                resumed.AttachLocalFile(0, sample);
                resumed.SetCandidate(0, 0, Make("Corrected", "Artist", null, ""));
                Check(resumed.Tracks[0].Status == "Pending" && resumed.Tracks[0].LocalPath == null &&
                    !resumed.Tracks[0].AcceptedIndex.HasValue, "editor requires fresh decision");
                resumed.Accept(0, 0);
                resumed.AttachLocalFile(0, sample);
                resumed.Skip(0);
                Check(resumed.Tracks[0].Status == "Skipped" && !resumed.Tracks[0].AcceptedIndex.HasValue &&
                    resumed.Tracks[0].LocalPath == null, "skip clears previous acceptance and source");
                resumed.Import("One more\tArtist");
                Check(resumed.Tracks.Count == 4 && resumed.Tracks[3].Title == "One more" && resumed.Tracks[0].Id == id,
                    "a later import appends after existing rows");
                // A reader withholding DELETE sharing prevents atomic replacement.
                using (var block = new FileStream(state, FileMode.Open, FileAccess.Read, FileShare.Read))
                    Reject<IOException>(() => resumed.Accept(0, 1), "interrupted save");
                Check(resumed.Tracks[0].Status == "Skipped", "failed save leaves in-memory state intact");
            }
            using (var reopened = new PlaylistReviewStore(folder))
                Check(reopened.Tracks[0].Status == "Skipped" && reopened.Tracks[0].Candidates[0].Title == "Corrected",
                    "failed replacement leaves durable prior edits intact");

            using (var lists = new PlaylistReviewStore(folder)) {
                lists.NewPlaylist("Second list", fixture);
                Check(lists.Tracks.Count == 3 && lists.Name == "Second list", "separate playlist with fresh positions");
                lists.Skip(1);
                lists.NewPlaylist("Second list");
                Check(lists.Name == "Second list (2)" && lists.Tracks.Count == 0, "repeated playlist name preserves both");
                Reject<FormatException>(() => lists.NewPlaylist("Broken", "Bad row"), "reject new playlist atomically");
                Check(lists.Names.Count() == 3, "failed playlist not saved");
                lists.OpenPlaylist(1);
            }
            using (var lists = new PlaylistReviewStore(folder)) {
                Check(lists.Active == 1 && lists.Tracks[1].Status == "Skipped", "active playlist and decisions reload");
                lists.OpenPlaylist(0);
                Check(lists.Tracks.Count == 4 && lists.Tracks[0].Id == id, "original list contents and history intact");
            }
            string legacy = "{\"Version\":1,\"Tracks\":[{\"Id\":\"" + id +
                "\",\"Title\":\"Earlier\",\"Artist\":\"Studio\",\"Status\":\"Skipped\",\"Candidates\":[]}]}";
            File.WriteAllText(state, legacy);
            using (var older = new PlaylistReviewStore(folder)) {
                Check(older.Tracks.Single().Id == id && File.ReadAllText(state) == legacy, "legacy state loads without rewrite");
                older.NewPlaylist("Another");
            }
            using (var upgraded = new PlaylistReviewStore(folder)) {
                upgraded.OpenPlaylist(0);
                Check(upgraded.Tracks.Single().Status == "Skipped", "legacy decision survives upgrade");
            }
            string damaged = "{\"Version\":2,\"Tracks\":[]}";
            File.WriteAllText(state, damaged);
            Reject<InvalidDataException>(() => { using (new PlaylistReviewStore(folder)) {} }, "unknown review version");
            Check(File.ReadAllText(state) == damaged && File.ReadAllText(history) == "preexisting batch history",
                "prior review and batch files preserved on read error");
        }
    }
}
