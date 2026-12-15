using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Cutroom
{
    // Separate from preferences and the completed-download journal. Publish a change to the UI
    // only after flushing and atomically replacing the previous complete review document.
    internal sealed class PlaylistReviewStore : IDisposable
    {
        public const string FileName = "playlist-review-v1.json";
        const int MaxStateBytes = 16 * 1024 * 1024;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = MaxStateBytes, RecursionLimit = 16 };
        readonly string path;
        FileStream session;
        List<ReviewTrack> tracks { get { return playlists[Active].Tracks; } }
        List<ReviewList> playlists;
        public int Active { get; private set; }
        public string Name { get { return playlists[Active].Name; } }
        public IEnumerable<string> Names { get { return playlists.Select(p => p.Name); } }

        internal sealed class ReviewList
        {
            public string Name { get; set; }
            public List<ReviewTrack> Tracks { get; set; }
            // Optional on earlier v2 reviews. Share URLs can contain personal tracking tokens.
            public string Provider { get; set; }
            public string PlaylistId { get; set; }
        }

        internal sealed class Document
        {
            public int Version { get; set; }
            public int Active { get; set; }
            public List<ReviewList> Playlists { get; set; }
            // The first single-queue prototype stored tracks at the root.
            public List<ReviewTrack> Tracks { get; set; }
        }

        public IList<ReviewTrack> Tracks { get { return tracks.AsReadOnly(); } }

        public PlaylistReviewStore(string folder)
        {
            if (String.IsNullOrWhiteSpace(folder)) throw new ArgumentException("Choose a review storage folder.");
            path = Path.Combine(Directory.CreateDirectory(folder).FullName, FileName);
            try
            {
                session = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite,
                    FileShare.None, 4096, FileOptions.DeleteOnClose);
            }
            catch (IOException error)
            {
                throw new IOException("Could not lock the playlist review queue. Close any other review window and try again.", error);
            }
            try { Load(); }
            catch { Dispose(); throw; }
        }

        static ReviewList InitialList(List<ReviewTrack> rows)
        {
            return new ReviewList { Name = "My playlist", Tracks = rows };
        }

        void Load()
        {
            if (!File.Exists(path)) {
                playlists = new List<ReviewList> { InitialList(new List<ReviewTrack>()) };
                return;
            }
            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (input.Length > MaxStateBytes) throw new InvalidDataException("Review state exceeds 16 MiB.");
                using (var reader = new StreamReader(input, Utf8, false))
                {
                    var document = json.Deserialize<Document>(reader.ReadToEnd());
                    if (document == null) throw new InvalidDataException("Empty playlist review data.");
                    if (document.Version == 1 && document.Tracks != null && document.Playlists == null)
                        playlists = new List<ReviewList> { InitialList(document.Tracks) };
                    else if (document.Version == 2 && document.Playlists != null && document.Tracks == null &&
                        document.Active >= 0 && document.Active < document.Playlists.Count) {
                        playlists = document.Playlists;
                        Active = document.Active;
                    }
                    else
                        throw new InvalidDataException("Unrecognized playlist review data.");
                    var ids = new HashSet<Guid>();
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var list in playlists) {
                        if (list == null || String.IsNullOrWhiteSpace(list.Name) || !names.Add(list.Name) ||
                            list.Tracks == null || list.Tracks.Count > PlaylistReview.MaxTracks ||
                            !ValidSource(list.Provider, list.PlaylistId))
                            throw new InvalidDataException("Invalid playlist review data.");
                        foreach (var track in list.Tracks) ValidateRow(track, ids);
                    }
                }
            }
        }

        static void ValidateRow(ReviewTrack track, HashSet<Guid> ids)
        {
            PlaylistReview.ValidateMetadata(track);
            Guid id;
            if (!Guid.TryParseExact(track.Id, "D", out id) || id == Guid.Empty || !ids.Add(id) ||
                track.Candidates == null || track.Candidates.Count > PlaylistReview.MaxCandidates)
                throw new InvalidDataException("Invalid playlist review row.");
            for (int i = 0; i < track.Candidates.Count; i++)
                track.Candidates[i] = PlaylistReview.Candidate(track.Candidates[i]);
            if (track.Status == "Accepted")
            {
                if (!track.AcceptedIndex.HasValue || track.AcceptedIndex < 0 || track.AcceptedIndex >= track.Candidates.Count)
                    throw new InvalidDataException("The accepted candidate is missing.");
                if (track.LocalPath != null) track.LocalPath = LocalFile(track.LocalPath, false);
            }
            else if ((track.Status != "Pending" && track.Status != "Skipped") ||
                track.AcceptedIndex.HasValue || track.LocalPath != null)
                throw new InvalidDataException("Invalid playlist review decision.");
        }

        void Save(List<ReviewTrack> next)
        {
            var changed = new List<ReviewList>(playlists);
            var current = playlists[Active];
            changed[Active] = new ReviewList { Name = Name, Tracks = next,
                Provider = current.Provider, PlaylistId = current.PlaylistId };
            SaveLibrary(changed, Active);
        }

        void SaveLibrary(List<ReviewList> next, int active)
        {
            if (session == null) throw new ObjectDisposedException("PlaylistReviewStore");
            byte[] bytes = Utf8.GetBytes(json.Serialize(new Document { Version = 2, Active = active, Playlists = next }));
            if (bytes.Length > MaxStateBytes) throw new IOException("The review queue exceeds 16 MiB.");
            string staging = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (output)
                {
                    output.Write(bytes, 0, bytes.Length);
                    output.Flush(true);
                }
                if (File.Exists(path)) File.Replace(staging, path, null);
                else File.Move(staging, path);
            }
            finally { if (File.Exists(staging)) File.Delete(staging); }
            playlists = next;
            Active = active;
        }

        public void OpenPlaylist(int index)
        {
            if (index < 0 || index >= playlists.Count) throw new ArgumentException("Choose a playlist.");
            if (Active != index) SaveLibrary(playlists, index);
        }

        static bool ValidSource(string provider, string playlistId)
        {
            if (provider == null) return playlistId == null;
            if (playlistId == null) return false;
            if (provider == "Spotify") return Regex.IsMatch(playlistId, @"\A[a-zA-Z0-9]{22}\z");
            return provider == "Apple Music" && Regex.IsMatch(playlistId, @"\A[Pp][Ll]?\.[a-zA-Z0-9_-]{4,128}\z");
        }

        public int LatestCopy(string provider, string playlistId)
        {
            if (provider == null || playlistId == null) return -1;
            return playlists.FindLastIndex(p => p.Provider == provider && p.PlaylistId == playlistId);
        }

        public void NewPlaylist(string name, string initialTracks = null, string provider = null, string playlistId = null)
        {
            if (!ValidSource(provider, playlistId) || (provider != null && initialTracks == null))
                throw new FormatException("Choose a valid playlist link and import its tracks.");
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Length > 120 || name.Any(Char.IsControl))
                throw new FormatException("Enter a playlist name of up to 120 characters.");
            var existing = new HashSet<string>(Names, StringComparer.OrdinalIgnoreCase);
            string label = name;
            for (int suffix = 2; existing.Contains(label); suffix++) label = name + " (" + suffix + ")";
            var rows = initialTracks == null ? new List<ReviewTrack>() : PlaylistReview.ParseTracks(initialTracks);
            var next = new List<ReviewList>(playlists) { new ReviewList { Name = label, Tracks = rows,
                Provider = provider, PlaylistId = playlistId } };
            SaveLibrary(next, next.Count - 1);
        }

        public int Import(string text)
        {
            var incoming = PlaylistReview.ParseTracks(text);
            if (tracks.Count + incoming.Count > PlaylistReview.MaxTracks)
                throw new FormatException("The queue holds up to 2000 tracks.");
            var next = new List<ReviewTrack>(tracks);
            next.AddRange(incoming);
            Save(next);
            return incoming.Count;
        }

        void ChangeTrack(int index, Action<ReviewTrack> update)
        {
            ReviewTrack original = tracks[index];
            var changed = new ReviewTrack { Id = original.Id, Title = original.Title, Artist = original.Artist,
                Status = original.Status, DurationSeconds = original.DurationSeconds, AcceptedIndex = original.AcceptedIndex,
                VideoLookupDone = original.VideoLookupDone,
                LocalPath = original.LocalPath, Candidates = new List<ReviewCandidate>(original.Candidates) };
            update(changed);
            var next = new List<ReviewTrack>(tracks);
            next[index] = changed;
            Save(next);
        }

        public int AddVideoMatches(int index, IEnumerable<ReviewCandidate> results)
        {
            if (tracks[index].Status != "Pending") return 0;
            int count = 0;
            ChangeTrack(index, delegate(ReviewTrack row) {
                foreach (var input in results) {
                    if (row.Candidates.Count == PlaylistReview.MaxCandidates) break;
                    var candidate = PlaylistReview.Candidate(input);
                    if (candidate.WatchUrl == "" || row.Candidates.Any(c => c.WatchUrl == candidate.WatchUrl)) continue;
                    row.Candidates.Add(candidate);
                    count++;
                }
                row.VideoLookupDone = true;
            });
            return count;
        }

        public void SetCandidate(int trackIndex, int candidateIndex, ReviewCandidate input)
        {
            var candidate = PlaylistReview.Candidate(input);
            if (candidateIndex != -1)
            {
                var original = tracks[trackIndex].Candidates[candidateIndex];
                if (original.Title == candidate.Title && original.Artist == candidate.Artist &&
                    original.DurationSeconds == candidate.DurationSeconds && original.WatchUrl == candidate.WatchUrl)
                    return;
            }
            ChangeTrack(trackIndex, delegate(ReviewTrack row) {
                if (candidateIndex == -1)
                {
                    if (row.Candidates.Count >= PlaylistReview.MaxCandidates)
                        throw new FormatException("A track can have up to 50 candidates.");
                    row.Candidates.Add(candidate);
                }
                else row.Candidates[candidateIndex] = candidate;
                // A skip belongs to the track. Only changing the selected match invalidates its acceptance.
                if (row.AcceptedIndex == candidateIndex)
                {
                    row.Status = "Pending";
                    row.AcceptedIndex = null;
                    row.LocalPath = null;
                }
            });
        }

        public void Accept(int trackIndex, int candidateIndex)
        {
            ChangeTrack(trackIndex, delegate(ReviewTrack row) {
                if (candidateIndex < 0 || candidateIndex >= row.Candidates.Count)
                    throw new ArgumentException("Choose a candidate to accept.");
                if (row.AcceptedIndex != candidateIndex) row.LocalPath = null;
                row.Status = "Accepted";
                row.AcceptedIndex = candidateIndex;
            });
        }

        public void Skip(int trackIndex)
        {
            ChangeTrack(trackIndex, delegate(ReviewTrack row) {
                row.Status = "Skipped";
                row.AcceptedIndex = null;
                row.LocalPath = null;
            });
        }

        static string LocalFile(string value, bool mustExist)
        {
            if (String.IsNullOrWhiteSpace(value) || !Regex.IsMatch(value, @"\A[A-Za-z]:[\\/]") ||
                value.Substring(2).IndexOf(':') >= 0)
                throw new ArgumentException("Choose a file on a local drive.");
            string full = Path.GetFullPath(value);
            if (mustExist && (new DriveInfo(Path.GetPathRoot(full)).DriveType == DriveType.Network || !File.Exists(full)))
                throw new IOException("Choose an existing file on a local drive.");
            return full;
        }

        public void AttachLocalFile(int trackIndex, string pathToFile)
        {
            ChangeTrack(trackIndex, delegate(ReviewTrack row) {
                if (row.Status != "Accepted") throw new InvalidOperationException("Accept a candidate before attaching a file.");
                row.LocalPath = LocalFile(pathToFile, true);
            });
        }

        public void Dispose()
        {
            if (session == null) return;
            session.Dispose();
            session = null;
        }
    }
}
