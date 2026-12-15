using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Cutroom
{
    internal static class VideoSearchTests
    {
        const string Key = "example-for-fake-transport";
        const string Empty = "{\"items\":[]}";
        const string Search = @"{""items"":[
            {""id"":{""videoId"":""_a-Z1234567""},""snippet"":{""title"":""A &amp; B"",""channelTitle"":""Rock &#39;n&#39; Roll""}},
            {""id"":{""videoId"":""1234567890&""},""snippet"":{""title"":""Invalid"",""channelTitle"":""Other""}},
            {""id"":{""videoId"":""abcdEFGhijk""},""snippet"":{""title"":""Official"",""channelTitle"":""Example""}},
            {""id"":{""videoId"":""9876543210X""},""snippet"":{""title"":""Live"",""channelTitle"":""Band""}},
            {""id"":{""videoId"":""9876543210Y""},""snippet"":{""title"":""Song"",""channelTitle"":""Band""}}
        ]}";
        const string Details = @"{""items"":[
            {""id"":""abcdEFGhijk"",""contentDetails"":{""duration"":""PT1H1M5S""}},
            {""id"":""_a-Z1234567"",""contentDetails"":{""duration"":""PT3M""}},
            {""id"":""9876543210X"",""contentDetails"":{""duration"":""bad""}}
        ]}";

        sealed class Fake : ApiHttp
        {
            public List<string> Calls = new List<string>();
            public string First = Search;
            public CancellationTokenSource Stop;

            public override Task<string> YouTubeAsync(string url, string key, CancellationToken cancel)
            {
                Check(key == Key && !url.Contains(key), "key handling");
                Calls.Add(url);
                if (Stop != null) Stop.Cancel();
                return Task.FromResult(Calls.Count == 1 ? First : Details);
            }
        }

        static void Check(bool passed, string name)
        {
            if (!passed) throw new Exception("Video search test failed for " + name);
        }

        public static void Run()
        {
            var api = new Fake();
            var hits = VideoSearch.FindAsync("A & B", "Song #1+?", true, Key, api, CancellationToken.None)
                .GetAwaiter().GetResult();
            Check(api.Calls.Count == 2 && api.Calls[0].StartsWith("https://youtube.googleapis.com/youtube/v3/search?") &&
                api.Calls[0].Contains("type=video") && api.Calls[0].Contains("maxResults=5") &&
                api.Calls[0].EndsWith("q=A%20%26%20B%20Song%20%231%2B%3F%20lyrics"), "query");
            Check(api.Calls[1] == "https://youtube.googleapis.com/youtube/v3/videos?part=contentDetails&id=_a-Z1234567,abcdEFGhijk,9876543210X,9876543210Y", "validated IDs");
            Check(hits.Count == 4 && hits[0].Title == "A & B" && hits[0].Channel == "Rock 'n' Roll" &&
                hits[0].WatchUrl == "https://www.youtube.com/watch?v=_a-Z1234567", "presentation");
            Check(hits[0].Duration == "3:00" && hits[1].Duration == "61:05" &&
                hits[2].Duration == "" && hits[3].Duration == "", "duration mapping");

            api = new Fake { First = Empty };
            Check(VideoSearch.FindAsync("A", "B", false, Key, api, CancellationToken.None)
                .GetAwaiter().GetResult().Count == 0 && api.Calls.Count == 1 && api.Calls[0].EndsWith("q=A%20B"), "empty");
            foreach (string body in new[] { "{bad " + Key, "{}", "{\"error\":{},\"items\":[]}" })
            {
                try
                {
                    VideoSearch.FindAsync("A", "B", false, Key, new Fake { First = body }, CancellationToken.None)
                        .GetAwaiter().GetResult();
                    throw new Exception("Expected invalid response failure.");
                }
                catch (InvalidOperationException ex) { Check(!ex.ToString().Contains(Key), "sanitized error"); }
            }
            using (var cancel = new CancellationTokenSource())
            {
                api = new Fake { Stop = cancel };
                try
                {
                    VideoSearch.FindAsync("A", "B", false, Key, api, cancel.Token).GetAwaiter().GetResult();
                    throw new Exception("Expected cancellation.");
                }
                catch (OperationCanceledException) { Check(api.Calls.Count == 1, "cancel before details"); }
            }
            api = new Fake();
            try
            {
                VideoSearch.FindAsync("A", "B", false, " ", api, CancellationToken.None).GetAwaiter().GetResult();
                throw new Exception("Expected key validation failure.");
            }
            catch (InvalidOperationException) { Check(api.Calls.Count == 0, "missing key"); }
        }
    }
}
