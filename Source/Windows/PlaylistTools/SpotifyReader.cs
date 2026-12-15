using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace Cutroom
{
    // Only invoked by the user's explicit export action. No refresh token,
    // persistent session, client secret, or third-party redirect target.
    internal static class SpotifyReader
    {
        const string Accounts = "https://accounts.spotify.com/";
        const string Api = "https://api.spotify.com/v1/";

        public static async Task<MusicPlaylist> ReadAsync(MusicPlaylistLink link, string clientId, ApiHttp api, CancellationToken cancel)
        {
            var parsed = MusicPlaylist.ParseLink(link == null ? null : link.Url);
            if (parsed == null || parsed.Provider != "Spotify" || parsed.Provider != link.Provider || parsed.Id != link.Id)
                throw new InvalidOperationException("Choose a Spotify playlist link.");
            if (!Regex.IsMatch(clientId ?? "", @"\A[a-zA-Z0-9]{32}\z"))
                throw new InvalidOperationException("Enter the 32-character Spotify app client ID.");
            cancel.ThrowIfCancellationRequested();
            using (var timer = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                timer.CancelAfter(TimeSpan.FromMinutes(3));
                try
                {
                    string verifier = Nonce(), state = Nonce(), redirect, code;
                    var listener = new TcpListener(IPAddress.Loopback, 0) { ExclusiveAddressUse = true };
                    try
                    {
                        listener.Start(4);
                        redirect = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/callback";
                        string url = Accounts + "authorize?response_type=code&scope=playlist-read-private&client_id=" +
                            clientId + "&redirect_uri=" + Uri.EscapeDataString(redirect) + "&state=" + state +
                            "&code_challenge_method=S256&code_challenge=" + Challenge(verifier);
                        using (Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })) { }
                        using (timer.Token.Register(listener.Stop))
                            code = await ListenAsync(listener, redirect, state, timer.Token).ConfigureAwait(false);
                    }
                    finally { listener.Stop(); }
                    return await ExchangeAsync(parsed.Id, clientId, redirect, verifier, code, api, timer.Token).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (timer.IsCancellationRequested) throw new InvalidOperationException("Spotify sign-in or import timed out. Try again.");
                    throw;
                }
            }
        }

        static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        static string Nonce()
        {
            var bytes = new byte[32];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return Base64Url(bytes);
        }

        internal static string Challenge(string verifier)
        {
            using (var hash = SHA256.Create()) return Base64Url(hash.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
        }

        internal static string Callback(string request, string redirect, string state)
        {
            string[] lines = request.Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] first = lines[0].Split(' ');
            if (first.Length != 3 || first[0] != "GET" || !first[1].StartsWith("/callback?", StringComparison.Ordinal) ||
                first[2] != "HTTP/1.1" || first[1].Contains("#")) return null;
            int hosts = 0;
            foreach (string line in lines)
                if (line.StartsWith("Host:", StringComparison.OrdinalIgnoreCase))
                {
                    if (line.Substring(5).Trim() != new Uri(redirect).Authority) return null;
                    hosts++;
                }
            if (hosts != 1) return null;
            var args = new Dictionary<string, string>();
            foreach (string pair in first[1].Substring("/callback?".Length).Split('&'))
            {
                int split = pair.IndexOf('=');
                if (split < 1) return null;
                string key = WebUtility.UrlDecode(pair.Substring(0, split));
                if (args.ContainsKey(key)) return null;
                args.Add(key, WebUtility.UrlDecode(pair.Substring(split + 1)));
            }
            if (!args.ContainsKey("state") || args["state"] != state) return null;
            if (args.ContainsKey("error")) return "";
            return args.ContainsKey("code") && !String.IsNullOrWhiteSpace(args["code"]) ? args["code"] : null;
        }

        static async Task<string> ListenAsync(TcpListener listener, string redirect, string state, CancellationToken cancel)
        {
            while (true)
            {
                cancel.ThrowIfCancellationRequested();
                using (var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false))
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                using (timeout.Token.Register(client.Close))
                {
                    timeout.CancelAfter(3000);
                    string code = null;
                    try
                    {
                        var stream = client.GetStream();
                        var buffer = new byte[16384];
                        int size = 0;
                        while (size < buffer.Length)
                        {
                            int n = await stream.ReadAsync(buffer, size, buffer.Length - size).ConfigureAwait(false);
                            if (n == 0) break;
                            size += n;
                            string request = Encoding.ASCII.GetString(buffer, 0, size);
                            int end = request.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                            if (end < 0) continue;
                            code = Callback(request.Substring(0, end), redirect, state);
                            string message = String.IsNullOrEmpty(code) ? "Sign-in not completed." : "Return to RipStream. You can close this tab.";
                            byte[] response = Encoding.ASCII.GetBytes("HTTP/1.1 " + (code == null ? "400 Bad Request" : "200 OK") +
                                "\r\nContent-Type: text/plain\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n" + message);
                            await stream.WriteAsync(response, 0, response.Length).ConfigureAwait(false);
                            break;
                        }
                    }
                    catch (IOException) { } // A browser may open a speculative connection.
                    catch (ObjectDisposedException) { }
                    cancel.ThrowIfCancellationRequested();
                    if (code == "") throw new InvalidOperationException("Spotify sign-in was declined.");
                    if (code != null) return code;
                }
            }
        }

        static object Get(Row row, string key)
        {
            object value;
            return row != null && row.TryGetValue(key, out value) ? value : null;
        }

        static Row Parse(string text)
        {
            try
            {
                var row = new JavaScriptSerializer { RecursionLimit = 40 }.DeserializeObject(text) as Row;
                if (row != null) return row;
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            throw new InvalidOperationException("Spotify returned an unreadable response.");
        }

        internal static async Task<MusicPlaylist> ExchangeAsync(string id, string client, string redirect, string verifier,
            string code, ApiHttp api, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            var form = new Dictionary<string, string> {
                { "grant_type", "authorization_code" }, { "client_id", client }, { "redirect_uri", redirect },
                { "code_verifier", verifier }, { "code", code }
            };
            var token = Get(Parse(await api.PostAsync(Accounts + "api/token", form, cancel).ConfigureAwait(false)), "access_token") as string;
            if (String.IsNullOrWhiteSpace(token) || Regex.IsMatch(token, @"[\s\p{Cc}]"))
                throw new InvalidOperationException("Spotify sign-in failed.");
            string user = Get(Parse(await api.GetAsync(Api + "me", token, cancel).ConfigureAwait(false)), "id") as string;
            string url = Api + "playlists/" + id;
            string details = url + "?fields=name,owner(id),snapshot_id";
            var list = Parse(await api.GetAsync(details, token, cancel).ConfigureAwait(false));
            if (String.IsNullOrWhiteSpace(user) || user != Get(Get(list, "owner") as Row, "id") as string)
                throw new InvalidOperationException("Choose a playlist you own on the signed-in Spotify account.");
            var snapshot = Get(list, "snapshot_id") as string;
            if (String.IsNullOrEmpty(snapshot)) throw new InvalidOperationException("Could not verify the Spotify playlist version.");
            var tracks = new List<object>();
            int total = -1;
            do
            {
                cancel.ThrowIfCancellationRequested();
                string pageUrl = url + "/items?limit=100&offset=" + tracks.Count +
                    "&fields=total,offset,items(item(type,name,artists(name),duration_ms))";
                var page = Parse(await api.GetAsync(pageUrl, token, cancel).ConfigureAwait(false));
                var rows = Get(page, "items") as object[];
                if (total < 0 && Get(page, "total") is int) total = (int)page["total"];
                if (total > PlaylistReview.MaxTracks) throw new FormatException("Choose a playlist of up to 2,000 songs.");
                if (rows == null || rows.Length == 0 || rows.Length > 100 || tracks.Count + rows.Length > total ||
                    !tracks.Count.Equals(Get(page, "offset")) || !total.Equals(Get(page, "total")))
                    throw new InvalidOperationException("The Spotify playlist was empty, incomplete or changed. Try again.");
                tracks.AddRange(rows);
            } while (tracks.Count < total);
            var check = Parse(await api.GetAsync(details, token, cancel).ConfigureAwait(false));
            if (snapshot != Get(check, "snapshot_id") as string || user != Get(Get(check, "owner") as Row, "id") as string)
                throw new InvalidOperationException("Spotify playlist changed during import. Try again.");
            cancel.ThrowIfCancellationRequested();
            var json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
            return MusicPlaylist.Parse(json.Serialize(new { name = Get(list, "name"), items = tracks }))[0];
        }
    }
}
