using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Cutroom
{
    internal static class SpotifyReaderTests
    {
        const string Id = "1234567890123456789012", Redirect = "http://127.0.0.1:49123/callback";
        const string Api = "https://api.spotify.com/v1/";

        static void Check(bool result)
        {
            if (!result) throw new Exception("Spotify reader test failed.");
        }

        sealed class Fake : ApiHttp
        {
            internal int Pages, Details;
            internal string Mode;

            public override Task<string> PostAsync(string url, Dictionary<string,string> form, CancellationToken cancel)
            {
                Check(url == "https://accounts.spotify.com/api/token" && form.Count == 5 &&
                    form["code"] == "code" && form["client_id"] == "client" && form["code_verifier"] == "verifier" &&
                    form["grant_type"] == "authorization_code" && form["redirect_uri"] == Redirect);
                return Task.FromResult(Mode == "broken" ? "invalid-token-json" : "{\"access_token\":\"fake\"}");
            }

            public override Task<string> GetAsync(string url, string bearer, CancellationToken cancel)
            {
                Check(bearer == "fake");
                if (url == Api + "me") return Task.FromResult("{\"id\":\"alice\"}");
                string playlist = Api + "playlists/" + Id;
                var json = new JavaScriptSerializer();
                if (url.StartsWith(playlist + "?fields=", StringComparison.Ordinal))
                {
                    Details++;
                    return Task.FromResult(json.Serialize(new {
                        name = "Test", owner = new { id = Mode == "foreign" ? "bob" : "alice" },
                        snapshot_id = Mode == "changed" && Details > 1 ? "B" : "A"
                    }));
                }
                Check(Pages < 2 && url.StartsWith(playlist + "/items?limit=100&offset=" + Pages + "&fields=", StringComparison.Ordinal));
                int index = Pages++;
                var row = new { item = new { name = "Song", type = Mode == "episode" ? "episode" : "track",
                    duration_ms = 123000, artists = new[] { new { name = "Artist" } } } };
                return Task.FromResult(json.Serialize(new {
                    offset = Mode == "offset" ? 5 : index, total = Mode == "large" ? 2001 : 2,
                    next = index == 0 ? "https://example.invalid/never-follow" : null,
                    items = Mode == "empty" ? new object[0] : new object[] { row }
                }));
            }
        }

        static MusicPlaylist Read(Fake fake, CancellationToken cancel)
        {
            return SpotifyReader.ExchangeAsync(Id, "client", Redirect, "verifier", "code", fake, cancel).GetAwaiter().GetResult();
        }

        public static void Run()
        {
            Check(SpotifyReader.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk") ==
                "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM");
            const string request = "GET /callback?state=ok&code=abc%2B HTTP/1.1\r\nHost: 127.0.0.1:49123";
            Check(SpotifyReader.Callback(request, Redirect, "ok") == "abc+");
            Check(SpotifyReader.Callback(request, Redirect, "other") == null);
            Check(SpotifyReader.Callback(request.Replace("49123", "8080"), Redirect, "ok") == null);
            Check(SpotifyReader.Callback(request.Replace("/callback", "/other"), Redirect, "ok") == null);
            Check(SpotifyReader.Callback(request.Replace("state=", "state=ok&state="), Redirect, "ok") == null);
            Check(SpotifyReader.Callback(request.Replace("code=", "error="), Redirect, "ok") == "");
            var ok = new Fake();
            var data = Read(ok, CancellationToken.None);
            Check(data.Name == "Test" && data.Provider == "Spotify" && data.Count == 2 &&
                data.Tsv == "Song\tArtist\t123\nSong\tArtist\t123\n" && ok.Pages == 2 && ok.Details == 2);
            foreach (string mode in new[] { "foreign", "changed", "broken", "offset", "large", "empty", "episode" })
            {
                var bad = new Fake { Mode = mode };
                try { Read(bad, CancellationToken.None); throw new Exception("Accepted " + mode); }
                catch (InvalidOperationException ex) { Check(!ex.Message.Contains("invalid-token-json")); }
                catch (FormatException) { Check(mode == "episode" || mode == "large"); }
                if (mode == "foreign") Check(bad.Pages == 0);
            }
            try { Read(new Fake(), new CancellationToken(true)); throw new Exception("Ignored cancellation."); }
            catch (OperationCanceledException) { }
        }
    }
}
