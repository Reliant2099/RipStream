using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Cutroom
{
    internal static class MusicPlaylistTests
    {
        static int passed;
        static void Check(bool valid, string message)
        {
            if (!valid) throw new Exception(message);
            passed++;
        }

        static void Invalid(string text)
        {
            try { MusicPlaylist.Parse(text); }
            catch (FormatException) { passed++; return; }
            throw new Exception("Invalid playlist was accepted.");
        }

        static void Main()
        {
            string fixtures = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\tests\fixtures"));
            const string id = "1234567890abcdEFGHijkl";
            const string spotify = "https://open.spotify.com/playlist/" + id;
            var link = MusicPlaylist.ParseLink("https://open.spotify.com/intl-es/playlist/" + id + "?si=test");
            Check(link.Provider == "Spotify" && link.Url == spotify && link.Id == id, "Spotify share link");
            const string apple = "https://music.apple.com/us/playlist/first-song/pl.u-Fake987";
            link = MusicPlaylist.ParseLink(apple + "?l=en");
            Check(link.Provider == "Apple Music" && link.Url == apple && link.Id == "pl.u-Fake987", "Apple share link");
            Check(MusicPlaylist.ParseLink("https://music.apple.com/ca/playlist/%E9%9B%AA/pl.abcdef") != null, "Unicode slug");
            foreach (string address in new [] { spotify + "x", spotify + "//", spotify.Replace("https:", "http:"),
                spotify.Replace(".com/", ".com.evil.test/"), spotify.Replace("playlist", "track"), spotify + "#fragment",
                spotify.Replace("open.", "other@open."), spotify.Replace(".com/", ".com:444/"), apple.Replace("first-song", "%2E%2E"),
                apple.Replace("first-song", "a%2Fb"), apple.Replace("playlist", "album"), apple + @"\more", "file:///sample" })
                Check(MusicPlaylist.ParseLink(address) == null, "Unexpected provider link " + address);

            var playlists = MusicPlaylist.ReadFile(Path.Combine(fixtures, "spotify-playlists.json"));
            Check(playlists.Count == 2 && playlists[0].Name == "Window seat" && playlists[1].Count == 1, "Spotify selection");
            var tracks = PlaylistReview.ParseTracks(playlists[0].Tsv);
            Check(tracks.Count == 3 && tracks[0].Title == tracks[2].Title && tracks[1].Title == "Night Ferry", "Spotify order and repeats");
            Check(tracks.All(t => t.LocalPath == null && t.AcceptedIndex == null && t.Candidates.Count == 0), "No authority from metadata");
            var export = MusicPlaylist.ReadFile(Path.Combine(fixtures, "apple-music.txt")).Single();
            Check(export.Count == 3 && PlaylistReview.ParseTracks(export.Tsv)[1].DurationSeconds == 195, "Apple text time");
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                File.WriteAllText(path, "Name\tArtist\tTime\tLocation\rÉté\tÉtoile\t199\tC:\\ignore.mp3\r", Encoding.Unicode);
                Check(MusicPlaylist.ReadFile(path).Single().Tsv == "Été\tÉtoile\t199\n", "UTF-16 export ignores location");
            }
            finally { if (File.Exists(path)) File.Delete(path); }
            Check(MusicPlaylist.ReadFile(Path.Combine(fixtures, "playlist-review.tsv")).Single().Provider == "RipStream", "Plain TSV");
            const string track = "{\"name\":\"New moon\",\"artists\":[{\"name\":\"A\"},{\"name\":\"B\"}],\"duration_ms\":123678}";
            string page = "{\"total\":2,\"offset\":0,\"items\":[{\"item\":" + track + "},{\"track\":" + track + "}]}";
            Check(MusicPlaylist.Parse(page).Single().Tsv == "New moon\tA, B\t124\nNew moon\tA, B\t124\n", "Spotify API item and legacy track");
            Check(MusicPlaylist.Parse("{\"name\":\"A\",\"items\":" + page + "}").Single().Name == "A", "Full Spotify playlist");
            Invalid(page.Replace("\"total\":2", "\"total\":22"));
            Invalid(page.Replace("\"offset\":0", "\"offset\":50"));
            Invalid(page.Replace("\"offset\":0", "\"next\":\"page\""));
            Invalid(page.Replace(track, "null"));
            Invalid(page.Replace("New moon", "@candidate"));
            Invalid(page.Replace("New moon", "Title\\n@candidate\\tOther"));
            string appleJson = "{\"data\":[{\"attributes\":{\"name\":\"Weekend\"},\"relationships\":{\"tracks\":{\"data\":[" +
                "{\"type\":\"songs\",\"attributes\":{\"name\":\"Song\",\"artistName\":\"Test\",\"durationInMillis\":100001}}]}}}]}";
            Check(MusicPlaylist.Parse(appleJson).Single().Tsv == "Song\tTest\t100\n", "Apple catalog relationship");
            Invalid(appleJson.Replace("\"tracks\":{", "\"tracks\":{\"next\":\"page\","));
            Invalid(appleJson.Replace("songs", "music-videos"));
            Invalid("{\"playlists\":[]}");
            Invalid("{\"items\":");
            Invalid("Name\tArtist\tTime\nOnly one field");
            var mixed = MusicPlaylist.Parse("{\"playlists\":[{\"items\":[]},{\"items\":[{\"track\":{\"trackName\":\"X\",\"artistName\":\"Y\"}}]}]}");
            Check(mixed[0].Error != null && mixed[0].Tsv == null && mixed[1].Count == 1, "Bad list does not block other playlists");
            Console.WriteLine("Music playlist checks passed " + passed);
        }
    }
}
