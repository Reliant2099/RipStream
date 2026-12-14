using System;
using System.Text.RegularExpressions;

namespace Cutroom
{
    // No network calls while typing. Each recognized form is reconstructed from
    // a known host and a single video path, excluding unrelated query parameters.
    internal sealed class SocialLink
    {
        public readonly string Site, Url;
        public readonly bool IsShare;
        public const string Platforms = "YouTube, Facebook, Instagram, TikTok, X or Vimeo";
        public const string Invalid = "Paste one video or Reel link from " + Platforms + ".";
        static readonly Regex Parts = new Regex(
            @"\A(?:(?:https?:)?//)?([a-zA-Z0-9.-]+)(/[^?#]*)(?:\?([^#]*))?(?:#.*)?\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        const string PostId = @"(?:[0-9]+|pfbid[A-Za-z0-9]+)";
        const string Handle = @"[a-zA-Z0-9_][a-zA-Z0-9_.-]*";
        const string Token = @"[a-zA-Z0-9_-]{3,180}";
        const string Fb = "https://www.facebook.com/";
        const string Ig = "https://www.instagram.com/";

        SocialLink(string site, string url, bool share = false)
        {
            Site = site;
            Url = url;
            IsShare = share;
        }

        static bool Matches(string s, string pattern)
        {
            return s != null && Regex.IsMatch(s, @"\A(?:" + pattern + @")\z", RegexOptions.CultureInvariant);
        }

        static string Field(string query, string key)
        {
            string value = null;
            foreach (var part in query.Split('&'))
            {
                if (!part.StartsWith(key + "=", StringComparison.Ordinal)) continue;
                if (value != null) return null;
                value = part.Substring(key.Length + 1);
            }
            return value;
        }

        public static SocialLink Parse(string text)
        {
            if (String.IsNullOrWhiteSpace(text) || text.Length > 8192) return null;
            text = text.Trim();
            foreach (char c in text)
                if (Char.IsWhiteSpace(c) || Char.IsControl(c) || c == '\\') return null;
            var match = Parts.Match(text);
            if (!match.Success) return null;
            var host = match.Groups[1].Value.ToLowerInvariant();
            var path = match.Groups[2].Value.Substring(1);
            if (path.EndsWith("/", StringComparison.Ordinal)) path = path.Substring(0, path.Length - 1);
            if (path == "" || path.Contains("//")) return null;
            var query = match.Groups[3].Value;
            var chunks = path.Split('/');
            foreach (var chunk in chunks) if (chunk == "." || chunk == "..") return null;

            switch (host)
            {
                case "facebook.com": case "www.facebook.com": case "m.facebook.com":
                case "mbasic.facebook.com": case "web.facebook.com": case "mobile.facebook.com":
                    if (Matches(path, @"share/(?:(?:r|v|p)/)?" + Token))
                        return new SocialLink("Facebook", Fb + path + "/", true);
                    if (Matches(path, @"reels?/[0-9]+"))
                        return new SocialLink("Facebook", Fb + "reel/" + chunks[1]);
                    if (Matches(path, @"(?:watch(?:/live)?|video\.php|video/video\.php|video/embed|photo\.php)"))
                    {
                        var videoId = Field(query,"v") ?? Field(query,"video_id");
                        if (Matches(videoId, @"[0-9]+")) return new SocialLink("Facebook", Fb + "watch/?v=" + videoId);
                    }
                    if (path == "permalink.php" || path == "story.php")
                    {
                        var story = Field(query,"story_fbid");
                        var owner = Field(query,"id");
                        if (Matches(story,PostId) && (owner == null || Matches(owner,@"[0-9]+")))
                            return new SocialLink("Facebook", Fb + path + "?story_fbid=" + story + (owner == null ? "" : "&id=" + owner));
                    }
                    if (Matches(path,Handle + @"/videos/(?:[^/]+/)?[0-9]+"))
                        return new SocialLink("Facebook", Fb + chunks[0] + "/videos/" + chunks[chunks.Length-1] + "/");
                    if (Matches(path, Handle + "/posts/" + PostId) ||
                        Matches(path, "groups/" + Handle + "/(?:posts|permalink)/" + PostId))
                        return new SocialLink("Facebook", Fb + path + "/");
                    break;
                case "fb.watch": case "www.fb.watch":
                    if (Matches(path,Token)) return new SocialLink("Facebook", "https://fb.watch/" + path + "/", true);
                    break;
                case "instagram.com": case "www.instagram.com": case "m.instagram.com":
                case "instagr.am": case "www.instagr.am":
                    if (Matches(path, "share/(?:reels?|tv|p)")) return null;
                    if (Matches(path,@"share/(?:(?:reels?|p|tv)/)?" + Token))
                        return new SocialLink("Instagram", Ig + path + "/", true);
                    var post = Regex.Match(path, @"\A(?:" + Handle + @"/)?(p|tv|reels?)/(" + Token + @")(?:/embed)?\z");
                    if (post.Success && post.Groups[2].Value != "audio")
                        return new SocialLink("Instagram", Ig + (post.Groups[1].Value == "reels" ? "reel" : post.Groups[1].Value)
                            + "/" + post.Groups[2].Value + "/");
                    break;
                case "vm.tiktok.com": case "vt.tiktok.com":
                    if (Matches(path,Token)) return new SocialLink("TikTok", "https://" + host + "/" + path + "/", true);
                    break;
                case "www.tiktok.com": case "tiktok.com": case "m.tiktok.com":
                    if (Matches(path, "t/" + Token))
                        return new SocialLink("TikTok","https://www.tiktok.com/" + path + "/", true);
                    if (Matches(path, @"@/video/[0-9]+"))
                        return new SocialLink("TikTok","https://www.tiktok.com/share/video/" + chunks[2]);
                    if (Matches(path, "(?:(?:@" + Handle + @"|share)/video|embed)/[0-9]+"))
                        return new SocialLink("TikTok","https://www.tiktok.com/" + path);
                    break;
                case "x.com": case "www.x.com": case "mobile.x.com":
                case "twitter.com": case "www.twitter.com": case "mobile.twitter.com": case "m.twitter.com":
                    if (Matches(path, @"(?:(?:[A-Za-z0-9_]+|i/web)/status|statuses)/[0-9]+(?:/video/[1-9][0-9]*)?"))
                        return new SocialLink("X", "https://x.com/" + path);
                    break;
                case "vimeo.com": case "www.vimeo.com": case "player.vimeo.com":
                    if (host == "player.vimeo.com" && path.StartsWith("video/",StringComparison.Ordinal))
                        path = path.Substring(6);
                    if (Matches(path,@"[0-9]+(?:/[0-9a-fA-F]{10})?"))
                    {
                        // The public player accepts both plain IDs and the
                        // explicit hash supplied with a shared video.
                        var fields = path.Split('/');
                        string hash = fields.Length == 2 ? fields[1] : Field(query,"h");
                        return new SocialLink("Vimeo","https://player.vimeo.com/video/" + fields[0]
                            + (Matches(hash,@"[0-9a-fA-F]{10}") ? "?h=" + hash : ""));
                    }
                    break;
                default:
                    string youtube = MediaNames.YouTube(text);
                    if (youtube != null) return new SocialLink("YouTube", youtube);
                    break;
            }
            return null;
        }
    }
}

