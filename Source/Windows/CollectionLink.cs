using System;
using System.Text.RegularExpressions;

namespace Cutroom
{
    internal sealed class BrowserLink
    {
        public readonly bool Batch;
        public readonly string Url;
        BrowserLink(string url,bool batch) { Url=url; Batch=batch; }

        public static BrowserLink Parse(string[] args)
        {
            if (args==null || args.Length!=1 || String.IsNullOrEmpty(args[0]) || args[0].Length>16384) return null;
            var m=Regex.Match(args[0],@"\Acutroom://open/\?mode=(video|batch)&url=([^\s#""\\&]+)\z",RegexOptions.CultureInvariant);
            if(!m.Success)return null;
            try
            {
                var encoded=m.Groups[2].Value;
                if(Regex.IsMatch(encoded,@"%(?![a-fA-F0-9]{2})"))return null;
                string page=Uri.UnescapeDataString(encoded);
                if(!page.StartsWith("https://",StringComparison.OrdinalIgnoreCase) || page.Length>8192 ||
                   page.IndexOfAny(new[]{'"','\\','<','>','#','\r','\n','\t','\0'})>=0) return null;
                if(m.Groups[1].Value=="batch")
                {
                    var batch=CollectionLink.Parse(page);
                    return batch==null ? null : new BrowserLink(batch.Url,true);
                }
                var single=SocialLink.Parse(page);
                return single==null ? null : new BrowserLink(single.Url,false);
            }
            catch(UriFormatException) {return null;}
        }
    }

    // Kept separate from SocialLink: a watch URL with a list can name either
    // a single video or its containing playlist, depending on the chosen mode.
    internal sealed class CollectionLink
    {
        public readonly string Site, Kind, Url;

        const string YouTubeRoot = "https://www.youtube.com/";
        static readonly Regex Parts = new Regex(
            @"\A(?:(?:https?:)?//)?([a-z0-9.-]+)/([^?#]*)(?:\?([^#]*))?(?:#.*)?\z",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        CollectionLink(string site, string kind, string url)
        {
            Site = site;
            Kind = kind;
            Url = url;
        }

        static bool Matches(string text, string pattern)
        {
            return Regex.IsMatch(text, @"\A(?:" + pattern + @")\z", RegexOptions.CultureInvariant);
        }

        public static CollectionLink Parse(string text)
        {
            if (String.IsNullOrWhiteSpace(text) || text.Length > 8192) return null;
            text = text.Trim();
            foreach (char ch in text)
                if (Char.IsWhiteSpace(ch) || Char.IsControl(ch) || ch == '\\') return null;
            Match m = Parts.Match(text);
            if (!m.Success) return null;
            string host = m.Groups[1].Value.ToLowerInvariant();
            string path = m.Groups[2].Value;
            if (path.EndsWith("/", StringComparison.Ordinal)) path = path.Substring(0, path.Length - 1);
            string[] pieces = path.Split('/');
            if (host=="studio.youtube.com")
            {
                if (pieces.Length==3 && pieces[0]=="playlist" && (pieces[2]=="edit" || pieces[2]=="videos"))
                    return YouTubePlaylist(pieces[1]);
                var studio=Regex.Match(path,@"\Achannel/(UC[A-Za-z0-9_-]{22})(?:/videos(?:/[a-z_-]{1,24})?)?\z");
                return studio.Success ? new CollectionLink("YouTube","Channel",YouTubeRoot+"channel/"+studio.Groups[1].Value) : null;
            }
            if (pieces.Length > 3) return null;
            try
            {
                for (int i = 0; i < pieces.Length; i++)
                {
                    string s = Uri.UnescapeDataString(pieces[i]);
                    if (s.Length == 0 || s == "." || s == ".." ||
                        s.IndexOfAny(new[] {'/', '\\', '?', '#', '%', '\uFFFD'}) >= 0 ||
                        Regex.IsMatch(s, @"[\p{Cc}\p{Cf}]")) return null;
                    pieces[i] = s;
                }

                switch (host)
                {
                    case "youtube.com": case "www.youtube.com": case "m.youtube.com": case "music.youtube.com":
                    case "youtu.be": case "www.youtu.be":
                    case "youtube-nocookie.com": case "www.youtube-nocookie.com":
                        return YouTube(host, pieces, m.Groups[3].Value);
                    case "www.vimeo.com": case "vimeo.com":
                        return Vimeo(pieces);
                    case "www.tiktok.com": case "m.tiktok.com": case "tiktok.com":
                        return TikTok(pieces);
                    default:
                        return null;
                }
            }
            catch (UriFormatException) { return null; }
        }

        static CollectionLink YouTubePlaylist(string id)
        {
            // Watch Later and Liked videos are exact IDs. Keep automatic mixes
            // and other personalized feeds outside the accepted playlist forms.
            if (id == null || !Matches(id, @"WL|LL|(?:PL|UU|FL|UL|TL|PU|OLAK5uy_|EC|VL|HL|MPREb_)[A-Za-z0-9_-]{6,164}"))
                return null;
            return new CollectionLink("YouTube","Playlist",YouTubeRoot + "playlist?list=" + id);
        }

        static CollectionLink YouTube(string host, string[] parts, string query)
        {
            bool shortHost = host == "youtu.be" || host == "www.youtu.be";
            bool embedHost = host == "youtube-nocookie.com" || host == "www.youtube-nocookie.com";
            bool regular = !shortHost && !embedHost;
            string path = String.Join("/", parts);
            bool playlist = (shortHost && Matches(path, @"[A-Za-z0-9_-]{11}")) ||
                (!shortHost && Matches(path, @"embed/(?:videoseries|[A-Za-z0-9_-]{11})")) ||
                (regular && Matches(path, @"playlist|watch|(?:shorts|live|v)/[A-Za-z0-9_-]{11}"));
            if (playlist)
            {
                string id = null;
                foreach (string field in query.Split('&'))
                {
                    if (!field.StartsWith("list=",StringComparison.Ordinal)) continue;
                    if (id != null) return null;
                    id = Uri.UnescapeDataString(field.Substring(5));
                }
                return YouTubePlaylist(id);
            }
            if (!regular) return null;

            // Channel roots request every upload tab exposed by the service.
            bool handle = parts[0].StartsWith("@",StringComparison.Ordinal);
            int rootLength = handle ? 1 : 2;
            if (parts.Length != rootLength && !(parts.Length == rootLength + 1 &&
                Matches(parts[rootLength],@"videos|shorts|streams|featured"))) return null;
            string root;
            if (parts[0] == "channel" && Matches(parts[1],@"UC[A-Za-z0-9_-]{22}"))
                root = "channel/" + parts[1];
            else if (handle || parts[0] == "user" || parts[0] == "c")
            {
                string name = handle ? parts[0].Substring(1) : parts[1];
                if (!Matches(name,@"[\p{L}\p{N}\p{M}\p{Pc}\p{Pd}.\u00B7\u30FB]{1,160}") ||
                    !Regex.IsMatch(name,@"[\p{L}\p{N}]")) return null;
                root = (handle ? "@" : parts[0] + "/") + Uri.EscapeDataString(name);
            }
            else return null;
            return new CollectionLink("YouTube","Channel",YouTubeRoot + root);
        }

        static CollectionLink Vimeo(string[] parts)
        {
            if (parts.Length < 2 || !Matches(parts[1], @"[A-Za-z0-9_-][A-Za-z0-9_.-]{0,159}")) return null;
            bool channel = parts[0] == "channels";
            if (!channel && parts[0] != "album" && parts[0] != "showcase") return null;
            if (parts.Length > 2 && (channel || !Matches(parts[2], "embed2?"))) return null;
            return new CollectionLink("Vimeo",channel ? "Channel" : "Playlist","https://vimeo.com/" + String.Join("/",parts));
        }

        static CollectionLink TikTok(string[] parts)
        {
            if (!Matches(parts[0],@"@[\w.-]{1,160}") || !Regex.IsMatch(parts[0],@"[\p{L}\p{N}_]")) return null;
            string root = "https://www.tiktok.com/@" + Uri.EscapeDataString(parts[0].Substring(1));
            if (parts.Length == 1) return new CollectionLink("TikTok","Channel",root);
            if (parts.Length != 3 || parts[1] != "collection" ||
                !Matches(parts[2],@".{1,320}-[0-9]{1,25}")) return null;
            return new CollectionLink("TikTok","Playlist",root + "/collection/" + Uri.EscapeDataString(parts[2]));
        }
    }
}
