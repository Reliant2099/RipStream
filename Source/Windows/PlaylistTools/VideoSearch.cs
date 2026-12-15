using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Xml;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace Cutroom
{
    internal sealed class VideoHit
    {
        public string Title { get; set; }
        public string Channel { get; set; }
        public string WatchUrl { get; set; }
        public string Duration { get; set; }
    }

    internal static class VideoSearch
    {
        const string Endpoint = "https://youtube.googleapis.com/youtube/v3/";
        const string Watch = "https://www.youtube.com/watch?v=";
        const int Limit = 5;

        public static async Task<List<VideoHit>> FindAsync(string artist, string title, bool lyrics,
            string apiKey, ApiHttp api, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            if (String.IsNullOrWhiteSpace(apiKey) || Regex.IsMatch(apiKey, @"\s"))
                throw new InvalidOperationException("Enter a YouTube Data API key without spaces.");
            if (String.IsNullOrWhiteSpace(artist) || String.IsNullOrWhiteSpace(title))
                throw new InvalidOperationException("Select a track with an artist and title.");

            string query = artist + " " + title + (lyrics ? " lyrics" : "");
            string url = Endpoint + "search?part=snippet&type=video&order=relevance&maxResults=" +
                Limit + "&q=" + Uri.EscapeDataString(query);
            var items = await GetItems(url, apiKey, api, cancel).ConfigureAwait(false);
            var hits = new List<VideoHit>();
            var ids = new List<string>();
            foreach (object item in items)
            {
                var row = item as Row;
                string id = Field(Field(row, "id") as Row, "videoId") as string;
                var snippet = Field(row, "snippet") as Row;
                string name = Field(snippet, "title") as string;
                string channel = Field(snippet, "channelTitle") as string;
                if (id == null || !Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{11}\z") ||
                    String.IsNullOrWhiteSpace(name) || String.IsNullOrWhiteSpace(channel)) continue;

                ids.Add(id);
                hits.Add(new VideoHit {
                    Title = WebUtility.HtmlDecode(name), Channel = WebUtility.HtmlDecode(channel),
                    WatchUrl = Watch + id, Duration = ""
                });
            }
            if (hits.Count == 0) return hits;

            // Details can arrive in a different order or omit unavailable videos.
            // Match by ID and keep the search order intact.
            string details = Endpoint + "videos?part=contentDetails&id=" + String.Join(",", ids);
            var videos = await GetItems(details, apiKey, api, cancel).ConfigureAwait(false);
            foreach (object item in videos)
            {
                var row = item as Row;
                int index = ids.IndexOf(Field(row, "id") as string);
                if (index < 0) continue;
                var content = Field(row, "contentDetails") as Row;
                hits[index].Duration = FormatDuration(Field(content, "duration") as string);
            }
            return hits;
        }

        static object Field(Row row, string name)
        {
            object value;
            return row != null && row.TryGetValue(name, out value) ? value : null;
        }

        static async Task<object[]> GetItems(string url, string key, ApiHttp api, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            string result = await api.YouTubeAsync(url, key, cancel).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            // Never surface a raw response or serializer exception to the UI.
            const string error = "YouTube returned unexpected search data. Please try again.";
            Row root;
            try { root = new JavaScriptSerializer { RecursionLimit = 32 }.DeserializeObject(result) as Row; }
            catch (ArgumentException) { throw new InvalidOperationException(error); }
            catch (InvalidOperationException) { throw new InvalidOperationException(error); }
            catch (FormatException) { throw new InvalidOperationException(error); }
            var items = Field(root, "items") as object[];
            if (items == null || items.Length > Limit || Field(root, "error") != null)
                throw new InvalidOperationException(error);
            return items;
        }

        static string FormatDuration(string input)
        {
            if (String.IsNullOrWhiteSpace(input) || input.Length > 64) return "";
            TimeSpan time;
            try { time = XmlConvert.ToTimeSpan(input); }
            catch (FormatException) { return ""; }
            catch (OverflowException) { return ""; }
            return time <= TimeSpan.Zero ? "" :
                String.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", time.Ticks / TimeSpan.TicksPerMinute, time.Seconds);
        }
    }
}
