using System;
using System.Threading;
using System.Threading.Tasks;

namespace Cutroom
{
    internal static class AppleReaderTests
    {
        const string Token = "test.test.test";
        const string Web = "https://music.apple.com/gb/playlist/demo/pl.u-test?i=discard";
        const string Path = "/v1/catalog/gb/playlists/pl.u-test";
        const string Next = Path + "/tracks?offset=1";
        const string Song = @"{""type"":""songs"",""attributes"":{""name"":""A"",""artistName"":""B"",""durationInMillis"":123400,""url"":""ignored""}}";
        const string First = @"{""data"":[{""id"":""pl.u-test"",""type"":""playlists"",
            ""attributes"":{""name"":""Trial"",""playlistType"":""user-shared""},
            ""relationships"":{""tracks"":{""data"":[" + Song + @"],""meta"":{""total"":2},""next"":""" + Next + @"""}}}]}";
        const string Last = @"{""data"":[" + Song + "]}";

        sealed class Fake : ApiHttp
        {
            public string Start = First, End = Last;
            public int Calls;
            public CancellationTokenSource Stop;

            public override Task<string> GetAsync(string url, string bearer, CancellationToken cancel)
            {
                string target = Calls == 0 ? Path + "?include=tracks" : Next;
                Check(++Calls <= 2 && url == "https://api.music.apple.com" + target && bearer == Token);
                if (Stop != null) Stop.Cancel();
                return Task.FromResult(Calls == 1 ? Start : End);
            }
        }

        static void Check(bool ok)
        {
            if (!ok) throw new Exception("Apple Music reader assertion failed.");
        }

        static void Reject(string first, int calls = 1, string last = Last, string web = Web, string token = Token)
        {
            var fake = new Fake { Start = first, End = last };
            try
            {
                AppleReader.ReadAsync(MusicPlaylist.ParseLink(web), token, fake, CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (FormatException ex)
            {
                Check(fake.Calls == calls && !ex.Message.Contains(token));
                return;
            }
            throw new Exception("An invalid Apple Music import succeeded.");
        }

        public static void Run()
        {
            var fake = new Fake { Start = First.Replace(Next, Next + "&limit=100") };
            var link = MusicPlaylist.ParseLink(Web);
            var list = AppleReader.ReadAsync(link, Token, fake, CancellationToken.None).GetAwaiter().GetResult();
            Check(fake.Calls == 2 && list.Name == "Trial" && list.Count == 2 && list.Provider == "Apple Music");
            Check(list.Tsv == "A\tB\t123\nA\tB\t123\n");
            Reject(First, 0, web: Web.Replace("pl.u-test", "p.test"));
            Reject(First, 0, web: Web.Replace("music.apple.com", "music.apple.com.example.org"));
            Reject(First, 0, token: "-----BEGIN PRIVATE KEY-----");
            Reject(First, 0, token: Token + "\r\nX-Extra: header");
            Reject("broken");
            Reject(First.Replace("user-shared", "editorial"));
            Reject(First.Replace("pl.u-test", "pl.other"));
            Reject(First.Replace("songs", "music-videos"));
            Reject(First.Replace(Next, "https://example.org" + Next));
            Reject(First.Replace(Next, Next.Replace("pl.u-test", "pl.other")));
            Reject(First.Replace(Next, Next.Replace("offset=1", "offset=0")));
            Reject(First.Replace(Next, Next.Replace("offset=1", "offset=2")));
            Reject(First.Replace("total\":2", "total\":2001"));
            Reject(First.Replace("total\":2", "total\":3"), 2);
            Reject(First, 2, @"{""data"":[]}");
            Reject(First, 2, Last.Replace("artistName", "missing"));
            using (var stop = new CancellationTokenSource())
            {
                var canceled = new Fake { Stop = stop };
                try { AppleReader.ReadAsync(link, Token, canceled, stop.Token).GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { Check(canceled.Calls == 1); return; }
                throw new Exception("Cancellation between Apple Music pages was ignored.");
            }
        }
    }
}
