using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using JsonObject = System.Collections.Generic.Dictionary<string, object>;

namespace Cutroom
{
    internal sealed class MusicPlaylistLink
    {
        public string Provider { get; set; }
        public string Url { get; set; }
        public string Id { get; set; }
    }

    // Provider exports are untrusted metadata. Project only the fields used by
    // review, ignoring media locations, preview links and any provider sessions.
    internal sealed class MusicPlaylist
    {
        const int MaxFileBytes = 16 * 1024 * 1024;
        const string Spotify = "Spotify", Apple = "Apple Music";
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public string Provider { get; private set; }
        public string Name { get; private set; }
        public string Tsv { get; private set; }
        public string Error { get; private set; }
        public int Count { get; private set; }

        public override string ToString()
        {
            return Name + " · " + (Error != null ? "Unavailable" : Count + (Count == 1 ? " track" : " tracks"));
        }

        public static MusicPlaylistLink ParseLink(string input)
        {
            if (String.IsNullOrWhiteSpace(input) || input.Length > 4096) return null;
            string raw = input.Trim();
            if (Regex.IsMatch(raw, @"[\s\\#""<>\p{Cc}]")) return null;
            // Match the original path, before Uri can collapse dot segments.
            string path = raw.Split('?')[0];
            if (path.EndsWith("/", StringComparison.Ordinal)) path = path.Substring(0, path.Length - 1);
            const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            var spotify = Regex.Match(path, @"\Ahttps://open\.spotify\.com/(?:intl-[a-z]{2}/)?playlist/([a-z0-9]{22})\z", options);
            if (spotify.Success)
            {
                string id = spotify.Groups[1].Value;
                return new MusicPlaylistLink { Provider = Spotify, Id = id, Url = "https://open.spotify.com/playlist/" + id };
            }
            var apple = Regex.Match(path,
                @"\Ahttps://music\.apple\.com/([a-z]{2})/playlist/(?:([^/]{1,512})/)?(pl\.[a-z0-9_-]{4,128}|p\.[a-z0-9_-]{4,128})\z", options);
            if (!apple.Success) return null;
            string slug = apple.Groups[2].Value;
            if (slug.Length > 0)
            {
                if (Regex.IsMatch(slug, @"%(?![0-9a-fA-F]{2})")) return null;
                slug = Uri.UnescapeDataString(slug);
                if (slug == "." || slug == ".." || Regex.IsMatch(slug, @"[/\\?#%\p{Cc}]")) return null;
                slug = Uri.EscapeDataString(slug) + "/";
            }
            string appleId = apple.Groups[3].Value;
            return new MusicPlaylistLink { Provider = Apple, Id = appleId,
                Url = "https://music.apple.com/" + apple.Groups[1].Value.ToLowerInvariant() + "/playlist/" + slug + appleId };
        }

        public static List<MusicPlaylist> ReadFile(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > MaxFileBytes) throw new InvalidDataException("Choose a playlist file of 16 MiB or less.");
                using (var reader = new StreamReader(stream, new UTF8Encoding(false, true), true))
                    return Parse(reader.ReadToEnd());
            }
        }

        public static List<MusicPlaylist> Parse(string text)
        {
            if (String.IsNullOrWhiteSpace(text)) throw new FormatException("Enter at least one track.");
            if (text.Length > MaxFileBytes) throw new FormatException("This playlist export is too large.");
            text = text.TrimStart('\uFEFF');
            using (var reader = new StringReader(text))
            {
                string line;
                do { line = reader.ReadLine(); } while (line != null && String.IsNullOrWhiteSpace(line));
                if (line == null) throw new FormatException("Enter at least one track.");
                if (line.TrimStart().StartsWith("{") && !line.TrimStart().Contains("\t")) return ParseJson(text);
                var headers = line.Split('\t').Select(field => field.Trim().ToLowerInvariant()).ToList();
                if (headers.Contains("name") && headers.Contains("artist"))
                    return new List<MusicPlaylist> { AppleText(reader, headers) };
            }
            int count = PlaylistReview.ParseTracks(text).Count;
            return new List<MusicPlaylist> { new MusicPlaylist { Provider = "RipStream", Name = "Track list", Tsv = text, Count = count } };
        }

        static MusicPlaylist AppleText(StringReader reader, List<string> columns)
        {
            int title = columns.IndexOf("name"), artist = columns.IndexOf("artist"), time = columns.IndexOf("time");
            var output = new StringBuilder();
            string line;
            int count = 0;
            while ((line = reader.ReadLine()) != null)
            {
                if (String.IsNullOrWhiteSpace(line)) continue;
                var fields = line.Split('\t');
                if (fields.Length <= Math.Max(title, artist))
                    throw new FormatException("Missing title or artist at track " + (count + 1) + ".");
                int? duration = time < 0 || time >= fields.Length ? null : PlaylistReview.ParseDuration(fields[time]);
                Add(output, ++count, fields[title], fields[artist], duration);
            }
            return Complete(Apple, "Apple Music text export", output, count);
        }

        static void Add(StringBuilder output, int position, string title, string artist, int? duration)
        {
            if (position > PlaylistReview.MaxTracks) throw new FormatException("The queue holds up to 2000 tracks.");
            var metadata = new ReviewMetadata { Title = title, Artist = artist, DurationSeconds = duration };
            try { PlaylistReview.ValidateMetadata(metadata); }
            catch (FormatException ex) { throw new FormatException("Track " + position + ". " + ex.Message, ex); }
            if (metadata.Title == "@candidate")
                throw new FormatException("Track " + position + " uses a reserved title. Rename it before importing.");
            output.Append(metadata.Title).Append('\t').Append(metadata.Artist);
            if (duration.HasValue) output.Append('\t').Append(duration.Value.ToString(Invariant));
            output.Append('\n');
            if (output.Length > PlaylistReview.MaxImportCharacters) throw new FormatException("Import a shorter playlist.");
        }

        static MusicPlaylist Complete(string provider, string name, StringBuilder output, int count)
        {
            if (count == 0) throw new FormatException("This playlist is empty.");
            return new MusicPlaylist { Provider = provider, Name = name, Tsv = output.ToString(), Count = count };
        }

        static object Field(JsonObject row, string key)
        {
            object value;
            return row != null && row.TryGetValue(key, out value) ? value : null;
        }

        static int? Seconds(object value)
        {
            if (value == null) return null;
            if (!(value is int) || (int)value < 0 || (int)value > 86400000)
                throw new FormatException("Invalid track duration in the playlist export.");
            return (int)value == 0 ? (int?)null : Math.Max(1, ((int)value + 500) / 1000);
        }

        static List<MusicPlaylist> ParseJson(string text)
        {
            JsonObject root;
            try
            {
                var json = new JavaScriptSerializer { MaxJsonLength = MaxFileBytes, RecursionLimit = 40 };
                root = json.DeserializeObject(text) as JsonObject;
            }
            catch (ArgumentException ex)
            {
                throw new FormatException("Couldn’t read the playlist JSON. Choose a complete export.", ex);
            }
            catch (InvalidOperationException ex)
            {
                throw new FormatException("Couldn’t read the playlist JSON. Choose a complete export.", ex);
            }
            var result = new List<MusicPlaylist>();
            var archive = Field(root, "playlists") as object[];
            if (archive != null)
            {
                foreach (object value in archive)
                {
                    var list = value as JsonObject;
                    string name = Field(list, "name") as string ?? "Spotify playlist " + (result.Count + 1);
                    // A Spotify archive may include empty lists or podcasts.
                    // Keep the other playlists selectable without dropping rows.
                    try { result.Add(SpotifyItems(name, list, true)); }
                    catch (FormatException ex) { result.Add(new MusicPlaylist { Provider = Spotify, Name = name, Error = ex.Message }); }
                }
            }
            else if (Field(root, "data") is object[]) result.Add(AppleItems(root));
            else
            {
                var page = Field(root, "items") as JsonObject ?? Field(root, "tracks") as JsonObject ?? root;
                result.Add(SpotifyItems(Field(root, "name") as string ?? "Spotify playlist", page, false));
            }
            if (result.Count == 0) throw new FormatException("No playlists in this export.");
            if (result.Count == 1 && result[0].Error != null) throw new FormatException(result[0].Error);
            return result;
        }

        static object[] CompletePage(JsonObject page, string field)
        {
            var rows = Field(page, field) as object[];
            if (rows == null) throw new FormatException("Choose a playlist export that includes the tracks.");
            object total = Field(page, "total") ?? Field(Field(page, "meta") as JsonObject, "total");
            object offset = Field(page, "offset");
            if (Field(page, "next") != null || Field(page, "previous") != null ||
                (offset != null && !offset.Equals(0)) || (total != null && !total.Equals(rows.Length)))
                throw new FormatException("This export contains a partial playlist. Choose a complete list or paste all tracks.");
            return rows;
        }

        static MusicPlaylist SpotifyItems(string name, JsonObject list, bool archive)
        {
            var output = new StringBuilder();
            int count = 0;
            foreach (object value in CompletePage(list, "items"))
            {
                count++;
                var row = value as JsonObject;
                var track = Field(row, "item") as JsonObject ?? Field(row, "track") as JsonObject;
                if (track == null || (Field(track, "type") != null && Field(track, "type") as string != "track"))
                    throw new FormatException("Track " + count + " is unavailable or isn’t a song. Paste the corrected track list.");
                string title = Field(track, archive ? "trackName" : "name") as string;
                string artist = Field(track, "artistName") as string;
                if (!archive)
                {
                    var artists = Field(track, "artists") as object[];
                    if (artists != null)
                        artist = String.Join(", ", artists.Select(a => Field(a as JsonObject, "name") as string));
                }
                Add(output, count, title, artist, Seconds(Field(track, "duration_ms")));
            }
            return Complete(Spotify, name, output, count);
        }

        static MusicPlaylist AppleItems(JsonObject root)
        {
            object[] lists = CompletePage(root, "data");
            if (lists.Length != 1) throw new FormatException("Choose one complete Apple Music playlist.");
            var list = lists[0] as JsonObject;
            var page = Field(Field(list, "relationships") as JsonObject, "tracks") as JsonObject;
            var output = new StringBuilder();
            int count = 0;
            foreach (object value in CompletePage(page, "data"))
            {
                var row = value as JsonObject;
                string type = Field(row, "type") as string;
                if (type != "songs" && type != "library-songs")
                    throw new FormatException("Track " + (count + 1) + " is unavailable or isn’t a song. Paste the corrected track list.");
                var info = Field(row, "attributes") as JsonObject;
                Add(output, ++count, Field(info, "name") as string, Field(info, "artistName") as string,
                    Seconds(Field(info, "durationInMillis")));
            }
            string name = Field(Field(list, "attributes") as JsonObject, "name") as string ?? "Apple Music playlist";
            return Complete(Apple, name, output, count);
        }
    }
}
