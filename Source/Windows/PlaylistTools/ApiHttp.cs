using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Cutroom
{
    // Request-specific credentials. Never follow a server-supplied redirect or use browser cookies.
    internal class ApiHttp
    {
        static ApiHttp()
        {
            if ((int)ServicePointManager.SecurityProtocol != 0)
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        }

        static readonly HttpClient Client = new HttpClient(new HttpClientHandler {
            AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        }) { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 16 * 1024 * 1024 };

        static void Require(bool allowed)
        {
            if (!allowed) throw new InvalidOperationException("Invalid API destination or credential format.");
        }

#if READER
        public virtual Task<string> GetAsync(string url, string bearer, CancellationToken cancel)
        {
            Require(Regex.IsMatch(url, @"\Ahttps://(?:api\.spotify\.com/v1/(?:me|playlists/[A-Za-z0-9]{22}(?:/items)?)|api\.music\.apple\.com/v1/catalog/[a-z]{2}/playlists/pl\.[A-Za-z0-9_-]+(?:/tracks)?)(?:\?[^#\s]*)?\z"));
            Require(!String.IsNullOrEmpty(bearer) && !Regex.IsMatch(bearer, @"[\s\p{Cc}]"));
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            return Send(request, cancel);
        }

        public virtual Task<string> PostAsync(string url, Dictionary<string, string> form, CancellationToken cancel)
        {
            Require(url == "https://accounts.spotify.com/api/token");
            return Send(new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) }, cancel);
        }
#endif
#if MATCHES
        public virtual Task<string> YouTubeAsync(string url, string apiKey, CancellationToken cancel)
        {
            Require(Regex.IsMatch(url, @"\Ahttps://youtube\.googleapis\.com/youtube/v3/(?:search|videos)\?[^#\s]+\z"));
            Require(Regex.IsMatch(apiKey ?? "", @"\A[A-Za-z0-9_-]{15,256}\z"));
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("X-Goog-Api-Key", apiKey);
            return Send(request, cancel);
        }
#endif
        static async Task<string> Send(HttpRequestMessage request, CancellationToken cancel)
        {
            using (request)
            {
                try
                {
                    cancel.ThrowIfCancellationRequested();
                    using (var response = await Client.SendAsync(request, cancel).ConfigureAwait(false))
                    {
                        cancel.ThrowIfCancellationRequested();
                        if (!response.IsSuccessStatusCode)
                            throw new InvalidOperationException(Error((int)response.StatusCode));
                        return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) {
                    cancel.ThrowIfCancellationRequested();
                    throw new InvalidOperationException("Request timed out. Try again.");
                }
                catch (HttpRequestException) {
                    cancel.ThrowIfCancellationRequested();
                    throw new InvalidOperationException("Couldn’t read the provider response. Check your connection and try again.");
                }
            }
        }

        internal static string Error(int status)
        {
            switch (status)
            {
                case 400: return "Request declined. Check your link and API settings.";
                case 401: return "Authorization expired or invalid. Sign in again or check the token.";
                case 403: return "Access denied. Check API access, key restrictions and daily quota.";
                case 404: return "Playlist unavailable. Check its visibility or use a local track list.";
                case 429: return "Request limit reached. Wait before trying again.";
                default: return "Provider request failed (HTTP " + status + "). Try again later.";
            }
        }
    }
}
