using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace Cutroom
{
    internal static class AppleReader
    {
        const string Origin = "https://api.music.apple.com";
        const string Incomplete = "Apple Music returned an incomplete playlist. Retry or import a complete text export.";

        public static async Task<MusicPlaylist> ReadAsync(MusicPlaylistLink link, string developerToken,
            ApiHttp api, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            var parsed = MusicPlaylist.ParseLink(link == null ? null : link.Url);
            if (parsed == null || parsed.Provider != "Apple Music" || link.Provider != parsed.Provider ||
                link.Id != parsed.Id || !parsed.Id.StartsWith("pl.", StringComparison.Ordinal))
                throw new FormatException("Use a shared Apple Music playlist link. For private playlists, import a text export.");
            // Only Apple can verify the signature. Reject key files and non-token input locally.
            if (String.IsNullOrEmpty(developerToken) || developerToken.Length > 8192 ||
                !Regex.IsMatch(developerToken, @"\A[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\z"))
                throw new FormatException("Enter a signed Apple Music developer token. Keep the private signing key separate.");

            string region = new Uri(parsed.Url).Segments[1].TrimEnd('/');
            string path = "/v1/catalog/" + region + "/playlists/" + parsed.Id;
            var json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024, RecursionLimit = 40 };
            var root = await Fetch(api, json, path + "?include=tracks", developerToken, cancel).ConfigureAwait(false);
            var lists = Field(root, "data") as object[];
            var list = lists != null && lists.Length == 1 ? lists[0] as Row : null;
            if (Field(list, "id") as string != parsed.Id || Field(list, "type") as string != "playlists" ||
                Field(root, "next") != null) throw new FormatException(Incomplete);
            var attributes = Field(list, "attributes") as Row;
            if (Field(attributes, "playlistType") as string != "user-shared")
                throw new FormatException("Choose a playlist you created and shared in Apple Music.");
            string name = Field(attributes, "name") as string;
            if (String.IsNullOrWhiteSpace(name) || name.Length > 1024 || Regex.IsMatch(name, @"\p{Cc}"))
                throw new FormatException(Incomplete);

            var page = Field(Field(list, "relationships") as Row, "tracks") as Row;
            var songs = new List<object>();
            int? total = null;
            while (true)
            {
                cancel.ThrowIfCancellationRequested();
                var data = Field(page, "data") as object[];
                var offset = Field(page, "offset");
                if (data == null || data.Length == 0 || (offset != null && !offset.Equals(songs.Count)))
                    throw new FormatException(Incomplete);
                object count = Field(Field(page, "meta") as Row, "total") ?? Field(page, "total");
                if (count != null)
                {
                    if (!(count is int) || (total.HasValue && total.Value != (int)count))
                        throw new FormatException(Incomplete);
                    total = (int)count;
                }
                if (songs.Count + data.Length > PlaylistReview.MaxTracks || total > PlaylistReview.MaxTracks)
                    throw new FormatException("Choose a playlist with up to 2,000 tracks.");
                foreach (object item in data)
                {
                    var song = item as Row;
                    var info = Field(song, "attributes") as Row;
                    if (Field(song, "type") as string != "songs" || info == null)
                        throw new FormatException("Track " + (songs.Count + 1) + " is unavailable or isn’t a song.");
                    // Exclude artwork, previews, play parameters and unrelated catalog metadata.
                    songs.Add(new { type = "songs", attributes = new {
                        name = Field(info, "name") as string, artistName = Field(info, "artistName") as string,
                        durationInMillis = Field(info, "durationInMillis")
                    } });
                }
                object next = Field(page, "next");
                if (next == null) break;
                if (songs.Count >= total || songs.Count == PlaylistReview.MaxTracks) throw new FormatException(Incomplete);
                // Apple returns a relative cursor. Never send a bearer to a response-provided URL.
                string tracks = path + "/tracks";
                string expected = songs.Count.ToString(CultureInfo.InvariantCulture);
                if (!Regex.IsMatch(next as string ?? "", @"\A" + Regex.Escape(tracks) +
                    @"\?(?:limit=[1-9][0-9]{0,2}&)?offset=" + expected + @"(?:&limit=[1-9][0-9]{0,2})?\z"))
                    throw new FormatException(Incomplete);
                page = await Fetch(api, json, tracks + "?offset=" + expected, developerToken, cancel).ConfigureAwait(false);
            }
            if (total.HasValue && total.Value != songs.Count) throw new FormatException(Incomplete);
            cancel.ThrowIfCancellationRequested();
            var snapshot = new { attributes = new { name }, relationships = new { tracks = new { data = songs } } };
            return MusicPlaylist.Parse(json.Serialize(new { data = new[] { snapshot } }))[0];
        }

        static object Field(Row row, string key)
        {
            object value;
            return row != null && row.TryGetValue(key, out value) ? value : null;
        }

        static async Task<Row> Fetch(ApiHttp api, JavaScriptSerializer json, string path, string token, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            string text = await api.GetAsync(Origin + path, token, cancel).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            Row row;
            try { row = json.DeserializeObject(text) as Row; }
            catch (ArgumentException) { throw new FormatException(Incomplete); }
            catch (InvalidOperationException) { throw new FormatException(Incomplete); }
            if (row == null || Field(row, "errors") != null) throw new FormatException(Incomplete);
            return row;
        }
    }
}
