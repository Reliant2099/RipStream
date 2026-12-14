using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Cutroom
{
    internal static class ShareResolver
    {
        // Share URLs often use a short-lived redirect. Do not follow an off-site,
        // account or login URL. Only direct links go to the downloader.
        internal static SocialLink Next(SocialLink current, string location)
        {
            Uri next;
            if (String.IsNullOrWhiteSpace(location) || location.Length > 8192 ||
                !Uri.TryCreate(new Uri(current.Url), location.Trim(), out next) ||
                next.Scheme != Uri.UriSchemeHttps || !next.IsDefaultPort || next.UserInfo != "") return null;
            var parsed = SocialLink.Parse(next.AbsoluteUri);
            return parsed != null && parsed.Site == current.Site ? parsed : null;
        }

        internal static SocialLink FromPage(SocialLink current, string head)
        {
            foreach (Match m in Regex.Matches(head, @"<(?:link|meta)\b[^>]{1,4096}>", RegexOptions.IgnoreCase))
            {
                if (!Regex.IsMatch(m.Value, @"\s(?:rel|property)\s*=\s*['""](?:canonical|og:url)['""]", RegexOptions.IgnoreCase))
                    continue;
                var field = Regex.Match(m.Value, @"\s(?:href|content)\s*=\s*['""]([^'""]+)['""]", RegexOptions.IgnoreCase);
                if (field.Success)
                {
                    var found = Next(current, WebUtility.HtmlDecode(field.Groups[1].Value));
                    if (found != null && !found.IsShare) return found;
                }
            }
            return null;
        }

        public static SocialLink Resolve(SocialLink link, CancellationToken stop)
        {
            if (!link.IsShare) return link;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var current = link;
            // Older .NET Framework application defaults may omit TLS 1.2.
            if ((int)ServicePointManager.SecurityProtocol != 0)
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            for (int hop = 0; hop < 4 && current != null && visited.Add(current.Url); hop++)
            {
                stop.ThrowIfCancellationRequested();
                if (!current.IsShare) return current;
                var req = (HttpWebRequest)WebRequest.Create(current.Url);
                req.AllowAutoRedirect = false;
                req.UseDefaultCredentials = false;
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36";
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                req.Timeout = 12000;
                req.ReadWriteTimeout = 10000;
                try
                {
                    using (stop.Register(req.Abort))
                    using (var response = (HttpWebResponse)req.GetResponse())
                    {
                        int code = (int)response.StatusCode;
                        if (code >= 300 && code < 400)
                            current = Next(current, response.Headers["Location"]);
                        else if (code == 200 && response.ContentType.StartsWith("text/html",StringComparison.OrdinalIgnoreCase))
                        {
                            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                            {
                                char[] header = new char[65536];
                                int length = reader.ReadBlock(header, 0, header.Length);
                                current = FromPage(current, new string(header, 0, length));
                            }
                        }
                        else break;
                    }
                }
                catch (WebException ex)
                {
                    stop.ThrowIfCancellationRequested();
                    if (ex.Response != null) ex.Response.Dispose();
                    if (ex.Status == WebExceptionStatus.NameResolutionFailure || ex.Status == WebExceptionStatus.Timeout)
                        throw new InvalidOperationException("Couldn’t reach " + link.Site + ". Check your connection and try again.");
                    break;
                }
                catch (IOException) { stop.ThrowIfCancellationRequested(); break; }
                if (current != null && !current.IsShare) return current;
            }
            stop.ThrowIfCancellationRequested();
            throw new InvalidOperationException("Couldn’t open that " + link.Site + " share link. Open the public video in a browser and paste its full address.");
        }
    }
}

