using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace Cutroom
{
    // Resolve community-maintained links, never request a linked resource.
    internal class MusicBrainzVideos
    {
        const string Endpoint = "https://musicbrainz.org/ws/2/recording";
        const string FreeStreaming = "7e41ef12-a124-4324-afdb-fdbae687a89c";
        const int MaxBytes = 1024 * 1024;
        readonly Func<string, CancellationToken, Task<string>> fetch;

        public MusicBrainzVideos() : this(Download) { }
        internal MusicBrainzVideos(Func<string, CancellationToken, Task<string>> fetch)
        {
            this.fetch = fetch;
        }

        // A shared gate also covers a new search immediately after cancellation.
        static class Network
        {
            static Network()
            {
                // A bare Framework csc build can inherit TLS 1.0 compatibility defaults.
                if ((int)System.Net.ServicePointManager.SecurityProtocol != 0)
                    System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            }

            internal static readonly SemaphoreSlim Gate = new SemaphoreSlim(1);
            internal static readonly Stopwatch Last = new Stopwatch();
            internal static readonly HttpClient Client = new HttpClient(new HttpClientHandler {
                AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false
            }) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = MaxBytes };
        }

        static async Task<string> Download(string url, CancellationToken cancel)
        {
            await Network.Gate.WaitAsync(cancel).ConfigureAwait(false);
            try
            {
                if (Network.Last.IsRunning && Network.Last.ElapsedMilliseconds < 1100)
                    await Task.Delay(Math.Max(1, 1100 - (int)Network.Last.ElapsedMilliseconds), cancel).ConfigureAwait(false);
                for (int attempt = 0; ; attempt++)
                {
                    using (var request = new HttpRequestMessage(HttpMethod.Get, url)) {
                        request.Headers.UserAgent.ParseAdd("RipStream/1.6.3 (personal noncommercial Windows playlist review)");
                        request.Headers.Accept.ParseAdd("application/json");
                        Network.Last.Restart();
                        using (var response = await Network.Client.SendAsync(request, cancel).ConfigureAwait(false)) {
                            if (response.IsSuccessStatusCode && response.Content != null)
                                return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                            if ((int)response.StatusCode != 503 && (int)response.StatusCode != 429)
                                throw new InvalidOperationException("MusicBrainz could not complete this lookup. Try again later.");
                            // MusicBrainz can return 503 with a one-second Retry-After.
                            // Respect longer waits and 429 limits by stopping the batch.
                            if (!TryAgain((int)response.StatusCode, attempt, response.Headers.RetryAfter))
                                throw new InvalidOperationException("MusicBrainz is busy or limiting requests. Wait and try again later.");
                        }
                    }
                    await Task.Delay(3000 * (attempt + 1), cancel).ConfigureAwait(false);
                }
            }
            finally { Network.Gate.Release(); }
        }

        internal static bool TryAgain(int status, int attempt, System.Net.Http.Headers.RetryConditionHeaderValue retry)
        {
            return status == 503 && attempt < 2 && (retry == null ||
                (retry.Delta.HasValue && retry.Delta.Value <= TimeSpan.FromSeconds(3 * (attempt + 1))));
        }

        static string Phrase(string text)
        {
            var value = new StringBuilder("\"");
            foreach (char c in text)
            {
                if ("+-!(){}[]^\"~*?:\\/&|".IndexOf(c) >= 0) value.Append('\\');
                value.Append(c);
            }
            return value.Append('"').ToString();
        }

        static object Get(Row row, string key)
        {
            object value;
            return row != null && row.TryGetValue(key, out value) ? value : null;
        }

        static InvalidOperationException InvalidResponse()
        {
            return new InvalidOperationException("MusicBrainz returned unreadable recording details. Please try again later.");
        }

        async Task<Row> Read(string url, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            string json;
            try { json = await fetch(url, cancel).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                cancel.ThrowIfCancellationRequested();
                throw new InvalidOperationException("MusicBrainz timed out. Try again later.");
            }
            catch (HttpRequestException)
            {
                cancel.ThrowIfCancellationRequested();
                throw new InvalidOperationException("Could not reach MusicBrainz. Check your connection and try again.");
            }
            cancel.ThrowIfCancellationRequested();
            if (String.IsNullOrEmpty(json) || json.Length > MaxBytes) throw InvalidResponse();
            try
            {
                var root = new JavaScriptSerializer { RecursionLimit = 40, MaxJsonLength = MaxBytes }.DeserializeObject(json) as Row;
                if (root == null) throw InvalidResponse();
                return root;
            }
            catch (ArgumentException) { throw InvalidResponse(); }
            catch (InvalidOperationException) { throw InvalidResponse(); }
            catch (FormatException) { throw InvalidResponse(); }
            catch (OverflowException) { throw InvalidResponse(); }
        }

        static ReviewCandidate Metadata(Row recording)
        {
            var credits = Get(recording, "artist-credit") as object[];
            var title = Get(recording, "title") as string;
            if (credits == null || String.IsNullOrWhiteSpace(title)) return null;
            var artist = new StringBuilder();
            foreach (var credit in credits.OfType<Row>())
            {
                string name = Get(credit, "name") as string ?? Get(Get(credit, "artist") as Row, "name") as string;
                if (String.IsNullOrWhiteSpace(name)) return null;
                artist.Append(name).Append(Get(credit, "joinphrase") as string);
            }
            string version = Get(recording, "disambiguation") as string;
            if (!String.IsNullOrWhiteSpace(version)) title += " (" + version + ")";
            var candidate = new ReviewCandidate { Title = title, Artist = artist.ToString() };
            int? length = Get(recording, "length") as int?;
            if (length > 0 && length <= 86400000) candidate.DurationSeconds = Math.Max(1, (length.Value + 500) / 1000);
            try { PlaylistReview.ValidateMetadata(candidate); }
            catch (FormatException) { return null; }
            return candidate;
        }

        // MusicBrainz often returns multiple videos with identical relevance,
        // including concert cuts. Spend the three detail requests on likely versions.
        static int Priority(Row recording, string title)
        {
            string comment = Get(recording, "disambiguation") as string ?? "";
            string text = Get(recording, "title") as string + " " + comment;
            const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            int rank = Regex.IsMatch(comment, @"\bofficial (?:music |lyric )?video\b", options) ? 2 : 0;
            foreach (var variant in new[] { @"\blive\b", @"\bcover\b", @"\bremix\b", @"\b(unplugged|acoustic)\b" })
                if (Regex.IsMatch(title, variant, options) != Regex.IsMatch(text, variant, options)) rank -= 4;
            return rank;
        }

        public async Task<List<ReviewCandidate>> FindAsync(ReviewTrack track, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            var wanted = new ReviewMetadata { Artist = track.Artist, Title = track.Title };
            PlaylistReview.ValidateMetadata(wanted);
            string query = "recording:" + Phrase(wanted.Title) + " AND artist:" + Phrase(wanted.Artist) + " AND video:true";
            var search = await Read(Endpoint + "?query=" + Uri.EscapeDataString(query) + "&fmt=json&limit=15", cancel).ConfigureAwait(false);
            var recordings = Get(search, "recordings") as object[];
            if (recordings == null) throw InvalidResponse();
            var result = new List<ReviewCandidate>();
            var links = new HashSet<string>(StringComparer.Ordinal);
            int lookups = 0;
            foreach (var recording in recordings.Take(15).OfType<Row>()
                .Where(r => !Object.Equals(Get(r, "video"), false))
                .GroupBy(r => Get(r, "id") as string, StringComparer.OrdinalIgnoreCase).Select(group => group.First())
                .OrderByDescending(r => Priority(r, wanted.Title)))
            {
                Guid id;
                if (!Guid.TryParseExact(Get(recording, "id") as string, "D", out id)) continue;
                var metadata = Metadata(recording);
                if (metadata == null) continue;
                if (++lookups > 3) break;
                var details = await Read(Endpoint + "/" + id.ToString("D") + "?inc=url-rels&fmt=json", cancel).ConfigureAwait(false);
                var relations = Get(details, "relations") as object[];
                if (!String.Equals(Get(details, "id") as string, id.ToString("D"), StringComparison.OrdinalIgnoreCase) ||
                    relations == null) throw InvalidResponse();
                foreach (var relation in relations.OfType<Row>())
                {
                    if (Get(relation, "type-id") as string != FreeStreaming ||
                        Get(relation, "target-type") as string != "url" || Object.Equals(Get(relation, "ended"), true)) continue;
                    string link;
                    try { link = PlaylistReview.CanonicalWatchUrl(Get(Get(relation, "url") as Row, "resource") as string); }
                    catch (FormatException) { continue; }
                    if (link.Length == 0 || !links.Add(link)) continue;
                    result.Add(new ReviewCandidate { Title = metadata.Title, Artist = metadata.Artist,
                        DurationSeconds = metadata.DurationSeconds, WatchUrl = link });
                    if (result.Count == PlaylistReview.MaxCandidates) return result;
                }
            }
            return result;
        }
    }
}
