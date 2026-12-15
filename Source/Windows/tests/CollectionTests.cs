using System;

namespace Cutroom
{
    // Offline tests for batch mode only. Input URLs are never requested.
    internal static class CollectionTests
    {
        const string YouTube = "https://www.youtube.com/";
        const string Channel = "UC0123456789abcdefghijkl";
        const string Playlist = "PL0123456789_abCD-efghijklmnopqrst";
        const string Canonical = YouTube + "playlist?list=" + Playlist;
        static int checks;

        static void Check(string input, string site, string kind, string url)
        {
            var link = CollectionLink.Parse(input);
            if (site == null ? link != null : (link == null || link.Site != site || link.Kind != kind || link.Url != url))
                throw new Exception("Unexpected collection " + input + " => " + (link == null ? "null" : link.Url));
            if (link != null)
            {
                var again = CollectionLink.Parse(link.Url);
                if (again == null || again.Site != site || again.Kind != kind || again.Url != url)
                    throw new Exception("Unstable canonical URL " + url);
            }
            checks++;
        }

        static int Main()
        {
            foreach (string suffix in new[] { "", "/", "/videos", "/shorts/", "/streams", "/featured?si=abc#test" })
            {
                Check("  HTTP://M.YOUTUBE.COM/@Example.Name" + suffix + "  ", "YouTube","Channel",YouTube + "@Example.Name");
                Check("youtube.com/channel/" + Channel + suffix,"YouTube","Channel",YouTube + "channel/" + Channel);
                Check("//www.youtube.com/user/My_Channel" + suffix,"YouTube","Channel",YouTube + "user/My_Channel");
                Check("https://youtube.com/c/News-1" + suffix,"YouTube","Channel",YouTube + "c/News-1");
            }
            foreach (string unicode in new[] { "午後", "Café", "العربية", "संगीत", "한국어", "Ελληνικά", "Канал" })
            {
                string expected = YouTube + "@" + Uri.EscapeDataString(unicode);
                Check(YouTube + "@" + unicode + "/videos?x=y","YouTube","Channel",expected);
                Check(YouTube + "%40" + Uri.EscapeDataString(unicode),"YouTube","Channel",expected);
            }
            foreach (string prefix in new[] {
                "youtube.com/playlist?", "https://www.youtube.com/playlist/?si=xyz&", "https://m.youtube.com/playlist?",
                "http://music.youtube.com/playlist?", "https://music.youtube.com/watch?feature=share&",
                "https://www.youtube.com/watch?v=clip0000001&", "https://youtu.be/clip0000001?",
                "https://www.youtube.com/shorts/clip0000001?", "https://www.youtube.com/live/clip0000001?",
                "www.youtube-nocookie.com/embed/videoseries?", "https://youtube.com/embed/clip0000001?",
                "//youtube.com/embed/videoseries?" })
                Check(prefix+"list="+Playlist+"&index=2&si=ignore#123","YouTube","Playlist",Canonical);
            foreach (string id in new[] { "WL","LL","PL0123456789ABCDEF","UU0123456789abcdefghijkl","UUMO0123456789abcde-fghijk",
                "OLAK5uy_Zp-012345_67", "PU0123456789abcdefgh-ijk","PL0123456789abcdef0123456789abcdefg" })
                Check(YouTube+"playlist?list="+id,"YouTube","Playlist",YouTube+"playlist?list="+id);
            foreach (string part in new[] { "edit", "videos?filter=private" })
                Check("https://studio.youtube.com/playlist/"+Playlist+"/"+part,"YouTube","Playlist",Canonical);

            Check("www.vimeo.com/channels/staffpicks/?utm_source=example","Vimeo","Channel","https://vimeo.com/channels/staffpicks");
            foreach (string part in new[] {"album/2632481","showcase/12345","showcase/Example-Event-Archive","showcase/11803104/embed2","showcase/1234/embed"})
                Check("http://vimeo.com/"+part+"/#abc","Vimeo","Playlist","https://vimeo.com/"+part);
            Check("www.tiktok.com/@sample.test/?lang=fr","TikTok","Channel","https://www.tiktok.com/@sample.test");
            Check("m.tiktok.com/@_sample/","TikTok","Channel","https://www.tiktok.com/@_sample");
            foreach (string part in new[]{"sample-name-7300000000000000001","%F0%9F%98%82-7300000000000000002","A%20B-123456"})
                Check("https://tiktok.com/@sample/collection/"+part+"/?si=ignored","TikTok","Playlist",
                    "https://www.tiktok.com/@sample/collection/"+part);

            foreach (string path in new[] {
                "", "feed/recommended","feed/subscriptions","explore", "watch?v=clip0000001", "shorts/clip0000001",
                "live/clip0000001", "embed/clip0000001", "embed/videoseries", "playlist?list=123", "playlist?list=RDMM",
                "watch?v=clip0000001&list=RDclip0000001", "playlist?list=RDCLAK5uy_0123456789",
                "playlist?list=WLmore", "playlist?list=LL%0A", "playlist?list=WL&list=LL", "playlist?list=ll",
                "playlist?list=PLabc/def", "playlist?list=PLabcdefghijkl%2fextra",
                "playlist?list="+Playlist+"&list="+Playlist, "playlist?list="+Playlist+"%0a", "playlist?list=--help",
                "playlist?list=https://other.example", "playlist#list="+Playlist,"redirect?list="+Playlist, 
                "feed/recommended?list="+Playlist, "results?search_query=foo&list="+Playlist,
                "@example/videos/more","@example/playlists","@example/community","@example/live",
                "@/videos", "@example/%2e%2e", "@example%2fvideos", "@example%5Cvideos", "@example//videos",
                "@example%3Flist=x", "@example%25", "@example%0a", "@example%00", "@example%20name",
                "channel", "channel/UC", "channel/this-is-not-a-channel", "channel/"+Channel+"extra", 
                "user/", "c/", "c/../../videos", "c/..", "c/%2e%2e", "c/user/videos/extra", "user/@example" })
                Check(YouTube+path,null,null,null);
            foreach (string value in new[] { null, "", " ", "youtube.com", "ftp://youtube.com/@example",
                "javascript:youtube.com/@example", "file:///example/clip.mp4", "youtube.com@evil.example/@example",
                "https://user:pass@youtube.com/@example", "https://youtube.com:443/@example", "youtube.com.example.com/@example",
                "https://studio.youtube.com.example.org/playlist/"+Playlist+"/edit",
                "https://studio.youtube.com/playlist/"+Playlist+"/videos/more",
                "https://studio.youtube.com/playlist/RDclip0000001/edit",
                "https://studio.youtube.com/video/clip0000001/edit",
                "youtube.com\\@example.org/@example", "https://example.org/youtube.com/@example", "http://127.0.0.1/playlist?list="+Playlist,
                "https://youtu.be/clip0000001", "https://youtu.be/playlist?list="+Playlist, "youtu.be/@example",
                "https://www.youtube-nocookie.com/@example", "youtube.com/@example\n--exec",
                "https://vimeo.com/123456", "https://vimeo.com/channels/test/1234", "vimeo.com/album/1/video/2",
                "vimeo.com/channels/", "vimeo.com/showcase/../", "vimeo.com/showcase/x/other", "vimeo.com/user1",
                "https://player.vimeo.com/video/123456", "https://tiktok.com/@sample/video/123456",
                "https://tiktok.com/@sample/collection/12345","tiktok.com/@sample/collection/test-xyz",
                "tiktok.com/@sample/collection/test%2fexample-123","tiktok.com/@sample/live",
                "https://www.tiktok.com/music/foo-123", "https://www.instagram.com/test/",
                "https://www.facebook.com/test/videos/", YouTube + "@" + new string('a', 9000) })
                Check(value,null,null,null);
            Console.WriteLine("Collection URL checks passed " + checks);
            return 0;
        }
    }
}
