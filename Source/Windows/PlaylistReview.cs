using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Cutroom
{
    internal class ReviewMetadata
    {
        public string Title { get; set; }
        public string Artist { get; set; }
        public int? DurationSeconds { get; set; }
    }

    internal sealed class ReviewCandidate : ReviewMetadata
    {
        public string WatchUrl { get; set; }
    }

    internal sealed class ReviewTrack : ReviewMetadata
    {
        public string Id { get; set; }
        public string LocalPath { get; set; }
        public bool VideoLookupDone { get; set; }
        public List<ReviewCandidate> Candidates { get; set; }
        public string Status { get; set; }
        public int? AcceptedIndex { get; set; }
    }

    internal static class PlaylistReview
    {
        public const int MaxImportCharacters = 1024 * 1024;
        internal const int MaxTracks = 2000, MaxCandidates = 50;
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        static readonly string[] Versions = {
            "live", "cover", "remix", "acoustic", "instrumental", "karaoke", "demo", "remastered",
            "clean", "explicit", "slowed", "sped up", "radio edit"
        };

        public static int? ParseDuration(string input)
        {
            if (String.IsNullOrWhiteSpace(input)) return null;
            string[] parts = input.Trim().Split(':');
            int first, seconds;
            if (Int32.TryParse(parts[0], NumberStyles.None, Invariant, out first))
            {
                if (parts.Length == 1 && first > 0 && first <= 86400) return first;
                if (parts.Length == 2 && first <= 1440 && parts[1].Length == 2 &&
                    Int32.TryParse(parts[1], NumberStyles.None, Invariant, out seconds) && seconds < 60)
                {
                    int total = first * 60 + seconds;
                    if (total > 0 && total <= 86400) return total;
                }
            }
            throw new FormatException("Enter a length like 3:20 or 200, up to 24 hours.");
        }

        public static string FormatDuration(int? seconds)
        {
            return seconds.HasValue
                ? String.Format(Invariant, "{0}:{1:00}", seconds.Value / 60, seconds.Value % 60)
                : "";
        }

        public static string CanonicalWatchUrl(string input)
        {
            if (String.IsNullOrWhiteSpace(input)) return "";
            string link = input.Length > 4096 ? null : MediaNames.YouTube(input);
            if (link == null) throw new FormatException("Enter a YouTube video link or leave this field blank.");
            return link;
        }

        static string MetadataText(string value, string label)
        {
            value = (value ?? "").Trim();
            if (value.Length == 0 || value.Length > 300 || value.Any(Char.IsControl))
                throw new FormatException(label + " must contain 1–300 characters on one line.");
            return value;
        }

        internal static void ValidateMetadata(ReviewMetadata item)
        {
            if (item == null) throw new FormatException("A track or match is missing.");
            item.Title = MetadataText(item.Title, "Title");
            item.Artist = MetadataText(item.Artist, "Artist");
            if (item.DurationSeconds <= 0 || item.DurationSeconds > 86400)
                throw new FormatException("Length must be between 1 second and 24 hours.");
        }

        internal static ReviewCandidate Candidate(ReviewCandidate input)
        {
            if (input == null) throw new FormatException("Choose a match.");
            var result = new ReviewCandidate { Title = input.Title, Artist = input.Artist,
                DurationSeconds = input.DurationSeconds, WatchUrl = CanonicalWatchUrl(input.WatchUrl) };
            ValidateMetadata(result);
            return result;
        }

        internal static List<ReviewTrack> ParseTracks(string text)
        {
            if (text == null || text.Length > MaxImportCharacters)
                throw new FormatException("This track list is too long. Try importing it in smaller parts.");
            var tracks = new List<ReviewTrack>();
            using (var reader = new StringReader(text.TrimStart('\uFEFF')))
            {
                string line;
                int number = 0;
                while ((line = reader.ReadLine()) != null)
                {
                    number++;
                    if (String.IsNullOrWhiteSpace(line)) continue;
                    string[] fields = line.Split('\t');
                    try
                    {
                        if (fields[0] == "@candidate")
                        {
                            if (fields.Length < 3 || fields.Length > 5)
                                throw new FormatException("Enter the title and artist for this match. Length and YouTube link are optional.");
                            if (tracks.Count == 0) throw new FormatException("Place the match below its track.");
                            var list = tracks[tracks.Count - 1].Candidates;
                            if (list.Count >= MaxCandidates) throw new FormatException("A track can have up to 50 matches.");
                            list.Add(Candidate(new ReviewCandidate { Title = fields[1], Artist = fields[2],
                                DurationSeconds = fields.Length > 3 ? ParseDuration(fields[3]) : null,
                                WatchUrl = fields.Length > 4 ? fields[4] : "" }));
                            continue;
                        }
                        if (fields.Length != 2 && fields.Length != 3)
                            throw new FormatException("Separate the title, artist and optional length with tabs.");
                        if (tracks.Count >= MaxTracks) throw new FormatException("A playlist can have up to 2,000 tracks.");
                        var track = new ReviewTrack { Id = Guid.NewGuid().ToString("D"), Title = fields[0], Artist = fields[1],
                            DurationSeconds = fields.Length == 3 ? ParseDuration(fields[2]) : null,
                            Status = "Pending", Candidates = new List<ReviewCandidate>() };
                        ValidateMetadata(track);
                        tracks.Add(track);
                    }
                    catch (FormatException error)
                    {
                        throw new FormatException("Line " + number.ToString(Invariant) + ". " + error.Message, error);
                    }
                }
            }
            if (tracks.Count == 0) throw new FormatException("Enter at least one track.");
            return tracks;
        }

        static string Words(string value)
        {
            string folded = value.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
            return Regex.Replace(folded, @"[^\p{L}\p{M}\p{N}]+", " ").Trim();
        }

        static bool HasPhrase(string title, string phrase)
        {
            return (" " + title + " ").Contains(" " + phrase + " ");
        }

        static string RecordingTitle(string title)
        {
            // Only strip presentation labels when they follow the song title.
            string normalized = Words(title);
            return Regex.Replace(normalized, @"(?<=\S) (?:official )?(?:lyrics?|lyric video|lyrics video|audio|music video|video)$", "");
        }

        static bool LyricVideo(string title)
        {
            return Regex.IsMatch(Words(title), @"\blyrics?\b");
        }

        static IEnumerable<string> VersionDifferences(string title, string other)
        {
            return Versions.Where(version => HasPhrase(title, version) != HasPhrase(other, version));
        }

        public static string MatchNotes(ReviewTrack track, ReviewCandidate candidate)
        {
            var notes = new List<string>();
            string wanted = RecordingTitle(track.Title), found = RecordingTitle(candidate.Title);
            if (Words(track.Artist) != Words(candidate.Artist)) notes.Add("Different artist");
            foreach (string version in VersionDifferences(wanted, found))
                notes.Add(HasPhrase(found, version) ? "Check " + version + " version" : "Missing “" + version + "”");
            if (wanted != found && notes.Count == 0) notes.Add("Check title");
            if (track.DurationSeconds.HasValue && candidate.DurationSeconds.HasValue) {
                int gap = Math.Abs(track.DurationSeconds.Value - candidate.DurationSeconds.Value);
                if (gap > 10) notes.Add("Duration differs by " + FormatDuration(gap));
            }
            return String.Join("  ·  ", notes);
        }

        public static string SearchUrl(ReviewTrack track, bool preferLyrics)
        {
            string query = track.Artist + " " + track.Title + (preferLyrics ? " lyrics" : "");
            return "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(query);
        }

        static int Score(ReviewTrack track, ReviewCandidate candidate)
        {
            string title = RecordingTitle(track.Title), other = RecordingTitle(candidate.Title);
            var wanted = new HashSet<string>(title.Split(' '));
            var found = new HashSet<string>(other.Split(' '));
            int overlap = wanted.Count(word => found.Contains(word));
            int score = 40 * overlap / (wanted.Count + found.Count - overlap);
            if (title == other) score += 20;
            if (Words(track.Artist) == Words(candidate.Artist)) score += 50;
            // "Live" matters in both directions. A requested performance should outrank the studio cut.
            if (VersionDifferences(title, other).Any()) score -= 30;
            if (track.DurationSeconds.HasValue && candidate.DurationSeconds.HasValue)
            {
                int difference = Math.Abs(track.DurationSeconds.Value - candidate.DurationSeconds.Value);
                score += difference <= 3 ? 8 : difference <= 10 ? 4 : difference > 30 ? -8 : 0;
            }
            return score;
        }

        public static List<int> RankedIndices(ReviewTrack track, bool preferLyrics = false)
        {
            // OrderByDescending is stable. Ranking never changes the candidate IDs or accepts a result.
            return Enumerable.Range(0, track.Candidates.Count)
                .OrderByDescending(index => Score(track, track.Candidates[index]))
                .ThenByDescending(index => preferLyrics && LyricVideo(track.Candidates[index].Title))
                .ToList();
        }
    }
}
