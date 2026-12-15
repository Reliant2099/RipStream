using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Cutroom
{
    // The watch-only tool retains search results for the open review only.
    internal sealed class MatchRow
    {
        public int Position { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Time { get; set; }
        public List<VideoHit> Hits;
        public VideoHit Choice;
        public bool Skipped;
        public string State {
            get {
                if (Skipped) return "Skipped";
                if (Choice != null) return "Accepted";
                if (Hits == null) return "Pending";
                return Hits.Count == 0 ? "No results" : "Review";
            }
        }
    }

    internal sealed class MatchQueue
    {
        readonly List<MatchRow> rows;
        public IList<MatchRow> Rows { get { return rows.AsReadOnly(); } }
        public const int BatchSize = 10;
        public int Remaining { get { return rows.Count(row => !row.Skipped && row.Hits == null); } }

        public MatchQueue(MusicPlaylist playlist)
        {
            if (playlist.Error != null) throw new FormatException(playlist.Error);
            rows = PlaylistReview.ParseTracks(playlist.Tsv).Select((song, i) => new MatchRow {
                Position = i + 1, Title = song.Title, Artist = song.Artist,
                Time = PlaylistReview.FormatDuration(song.DurationSeconds)
            }).ToList();
        }

        public async Task<int> SearchAsync(ApiHttp api, string key, bool lyrics, CancellationToken cancel, Action changed)
        {
            int searches = 0;
            foreach (var row in rows)
            {
                cancel.ThrowIfCancellationRequested();
                if (row.Skipped || row.Hits != null) continue;
                var hits = await VideoSearch.FindAsync(row.Artist, row.Title, lyrics, key, api, cancel);
                cancel.ThrowIfCancellationRequested();
                // One request per distinct query. Duplicate playlist entries keep separate decisions.
                foreach (var same in rows.Where(x => !x.Skipped && x.Hits == null &&
                    x.Artist == row.Artist && x.Title == row.Title))
                    same.Hits = hits;
                changed();
                if (++searches == BatchSize) break;
            }
            return searches;
        }
    }
}
