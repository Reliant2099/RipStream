using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Cutroom
{
    internal static class MusicBrainzVideoTests
    {
        const string Root = "https://musicbrainz.org/ws/2/recording";
        const string Id = "aaaabbbb-1234-5678-abcd-012345678901";
        const string Streaming = "7e41ef12-a124-4324-afdb-fdbae687a89c";
        const string Search = @"{""recordings"":[
            {""id"":""../../elsewhere"",""artist-credit"":[{""name"":""A""}],""title"":""B""},
            {""id"":""aaaabbbb-1234-5678-abcd-012345678901"",""title"":""Song"",""video"":true,
            ""length"":123600,""disambiguation"":""live"",
            ""artist-credit"":[{""name"":""A."",""artist"":{""name"":""Anne""},""joinphrase"":"" & ""},{""artist"":{""name"":""B""}}]},
            {""id"":""aaaabbbb-1234-5678-abcd-012345678901"",""artist-credit"":[{""name"":""A""}],""title"":""Song""},
            {""id"":""aaaabbbb-1234-5678-abcd-012345678902"",""video"":false,""artist-credit"":[{""name"":""A""}],""title"":""Song""}
        ]}";
        static int checks;

        static string Relation(string url, string type = Streaming, bool ended = false)
        {
            return "{\"target-type\":\"url\",\"type-id\":\"" + type + "\",\"ended\":" +
                (ended ? "true" : "false") + ",\"url\":{\"resource\":\"" + url + "\"}}";
        }

        static void Check(bool pass, string message)
        {
            if (!pass) throw new Exception(message);
            checks++;
        }

        static void ExpectError(ReviewTrack track, Func<string, CancellationToken, Task<string>> fetch, string expected)
        {
            try
            {
                new MusicBrainzVideos(fetch).FindAsync(track, CancellationToken.None).GetAwaiter().GetResult();
                throw new Exception("Expected failure");
            }
            catch (InvalidOperationException error)
            {
                Check(error.Message.Contains(expected) && !error.ToString().Contains("PRIVATE"), "Sanitized lookup error");
            }
        }

        public static void Main()
        {
            var track = new ReviewTrack { Title = "Song\" OR *:*", Artist = "A & B", LocalPath = "PRIVATE",
                Status = "Pending", Id = "PRIVATE", DurationSeconds = 321, Candidates = new List<ReviewCandidate>() };
            var calls = new List<string>();
            string details = "{\"id\":\"" + Id + "\",\"relations\":[" + String.Join(",", new[] {
                Relation("https://youtu.be/abCD1234_-5?si=PRIVATE"),
                Relation("https://www.youtube.com/watch?v=abCD1234_-5"),
                Relation("https://www.youtube.com/watch?v=abCD1234_-7", "other"),
                Relation("https://www.youtube.com/watch?v=abCD1234_-8", Streaming, true),
                Relation("https://www.youtube.com.other.test/watch?v=abCD1234_-9"),
                Relation("file:///C:/PRIVATE"), Relation("https://youtube.com/watch?v=bad"),
                Relation("https://www.youtube.com/watch?v=abCD1234_-6")
            }) + "]}";
            var client = new MusicBrainzVideos((url, cancel) => {
                calls.Add(url);
                return Task.FromResult(calls.Count == 1 ? Search : details);
            });
            var results = client.FindAsync(track, CancellationToken.None).GetAwaiter().GetResult();
            Check(calls.Count == 2, "Only two MusicBrainz requests");
            Check(calls[0] == Root + "?query=" + Uri.EscapeDataString(
                "recording:\"Song\\\" OR \\*\\:\\*\" AND artist:\"A \\& B\" AND video:true") + "&fmt=json&limit=15",
                "Send only escaped title and artist");
            Check(calls[1] == Root + "/" + Id + "?inc=url-rels&fmt=json", "Fixed relationship lookup");
            Check(results.Count == 2, "Filter wrong types, ended, unsafe and duplicate links");
            Check(results[0].WatchUrl == "https://www.youtube.com/watch?v=abCD1234_-5", "Canonical video URL");
            Check(results[1].WatchUrl == "https://www.youtube.com/watch?v=abCD1234_-6", "Second independent video");
            Check(results[0].Artist == "A. & B", "Use credited names");
            Check(results[0].Title == "Song (live)", "Version preserved");
            Check(results[0].DurationSeconds == 124, "Duration rounding");
            Check(track.Status == "Pending" && track.Candidates.Count == 0, "No automatic decision");

            var entries = new List<string>();
            for (int i = 1; i <= 5; i++) {
                string version = i < 4 ? "live" : "official music video";
                entries.Add(@"{""id"":""" + Id.Substring(0, 35) + i + @""",""title"":""Song"",""video"":true,
                    ""artist-credit"":[{""name"":""B""}],""disambiguation"":""" + version + @"""}");
            }
            calls.Clear();
            client = new MusicBrainzVideos((url, cancel) => {
                if (url.Contains("query=")) return Task.FromResult("{\"recordings\":[" + String.Join(",", entries) + "]}");
                string id = url.Substring(Root.Length + 1, 36);
                calls.Add(id);
                return Task.FromResult(details.Replace(Id, id));
            });
            client.FindAsync(track, CancellationToken.None).GetAwaiter().GetResult();
            Check(calls.Count == 3 && calls[0].EndsWith("4") && calls[1].EndsWith("5"), "Look beyond the first three concert cuts");
            calls.Clear();
            client.FindAsync(new ReviewTrack { Title = "Song (Live)", Artist = "B" }, CancellationToken.None).GetAwaiter().GetResult();
            Check(calls.Count == 3 && calls[0].EndsWith("1"), "Prefer concert cuts when requested");

            client = new MusicBrainzVideos((url, cancel) => Task.FromResult("{\"recordings\":[]}"));
            Check(client.FindAsync(track, CancellationToken.None).GetAwaiter().GetResult().Count == 0, "No match");
            ExpectError(track, (url, cancel) => Task.FromResult("{PRIVATE"), "unreadable");
            ExpectError(track, (url, cancel) => Task.FromResult(new string('x', 1048577)), "unreadable");
            ExpectError(track, (url, cancel) => Task.FromResult(url.Contains("query=") ? Search : details.Replace(Id, "PRIVATE")), "unreadable");
            ExpectError(track, (url, cancel) => { throw new HttpRequestException("PRIVATE"); }, "connection");
            ExpectError(track, (url, cancel) => { throw new TaskCanceledException("PRIVATE"); }, "timed out");
            using (var stop = new CancellationTokenSource())
            {
                int requests = 0;
                client = new MusicBrainzVideos((url, cancel) => {
                    requests++;
                    stop.Cancel();
                    return Task.FromResult(Search);
                });
                try
                {
                    client.FindAsync(track, stop.Token).GetAwaiter().GetResult();
                    throw new Exception("Cancellation was lost");
                }
                catch (OperationCanceledException) { Check(requests == 1, "No requests after cancellation"); }
            }
            var brief = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
            var later = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMinutes(1));
            Check(MusicBrainzVideos.TryAgain(503, 0, brief), "Wait and retry a short busy response");
            Check(!MusicBrainzVideos.TryAgain(429, 0, brief), "Stop on rate limit");
            Check(!MusicBrainzVideos.TryAgain(503, 0, later), "Respect longer backoff");
            Check(!MusicBrainzVideos.TryAgain(503, 2, brief), "Bound retries");
            Console.WriteLine("PASS {0} MusicBrainz video checks", checks);
        }
    }
}
