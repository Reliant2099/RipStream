using System;

namespace Cutroom
{
    // Synthetic links only. These checks never fetch a URL or start yt-dlp.
    internal static class SocialTests
    {
        static int total, failures;

        static void Check(string input, string expectedSite, bool direct)
        {
            total++;
            string reason = null;
            try
            {
                var link = SocialLink.Parse(input);
                Uri uri;
                if (expectedSite == null)
                {
                    if (link != null) reason = "unexpectedly accepted as " + link.Site;
                }
                else if (link == null || link.Site != expectedSite)
                    reason = "expected " + expectedSite + ", got " + (link == null ? "rejected" : link.Site);
                else if (link.IsShare == direct)
                    reason = direct ? "marked a direct link as a share link" : "did not mark a share link";
                else if (!Uri.TryCreate(link.Url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps)
                    reason = "expected an HTTPS URL";
                else if (direct)
                {
                    foreach (string key in new[] { "utm_source=", "fbclid=", "igsh=", "igshid=", "mibextid=", "si=", "share_id=" })
                        if (uri.Query.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0)
                            reason = "retained tracking parameter " + key;
                }
            }
            catch (Exception ex) { reason = "threw " + ex.GetType().Name + " " + ex.Message; }
            if (reason == null) return;
            failures++;
            Console.Error.WriteLine("FAIL {0} ({1})", input ?? "<null>", reason);
        }

        static void Direct(string site, params string[] links)
        {
            foreach (string link in links) Check(link, site, true);
        }

        static void Shares(string site, params string[] links)
        {
            foreach (string link in links) Check(link, site, false);
        }

        static void Expect(string label, SocialLink link, string url)
        {
            total++;
            string actual = link == null ? null : link.Url;
            if (actual == url) return;
            failures++;
            Console.Error.WriteLine("FAIL {0} expected {1} got {2}",label,url,actual);
        }

        static int Main()
        {
            Direct("YouTube",
                "https://www.youtube.com/watch?v=1B3d56_-901&list=PL123&index=8",
                "https://youtu.be/1B3d56_-901?si=abc",
                "www.youtube.com/shorts/1B3d56_-901?si=abc",
                "http://m.youtube.com/watch?v=1B3d56_-901",
                "https://www.youtube-nocookie.com/embed/1B3d56_-901",
                "https://music.youtube.com/watch?v=1B3d56_-901",
                "https://www.youtube.com/live/1B3d56_-901",
                "//youtu.be/1B3d56_-901");
            Direct("Facebook",
                "https://www.facebook.com/watch/?v=123456789012345&mibextid=abc",
                "https://facebook.com/watch?v=123456789012345",
                "https://www.facebook.com/reel/123456789012345/?fbclid=abc",
                "https://www.facebook.com/clip.test/videos/123456789012345/?utm_source=example",
                "https://m.facebook.com/cliptest/videos/123456789012345/",
                "https://mbasic.facebook.com/video.php?v=123456789012345&fbclid=abc",
                "https://web.facebook.com/reels/123456789012345/",
                "https://mobile.facebook.com/watch/live/?v=123456789012345",
                "https://www.facebook.com/video/video.php?v=123456789012345",
                "https://www.facebook.com/video/embed?video_id=123456789012345",
                "https://www.facebook.com/photo.php?v=123456789012345",
                "facebook.com/example/videos/a-video-title/123456789012345/",
                "https://facebook.com/example/posts/pfbid0ABCD1234/",
                "https://facebook.com/example/posts/123456789012345/",
                "https://facebook.com/groups/12345/permalink/123456789012345/",
                "https://facebook.com/groups/sample.test/posts/pfbid0ABCD1234/",
                "https://facebook.com/permalink.php?story_fbid=123456789012345&id=54321&fbclid=test",
                "https://m.facebook.com/story.php?id=54321&story_fbid=pfbid0ABCD1234");
            Shares("Facebook",
                "https://www.facebook.com/share/v/1ABcde2FgH/?mibextid=abc",
                "https://www.facebook.com/share/r/1ABcde2FgH/",
                "https://www.facebook.com/share/p/1ABcde2FgH/",
                "https://www.facebook.com/share/1ABcde2FgH/",
                "https://fb.watch/abcdEF_GhI/",
                "https://www.fb.watch/abcdEF_GhI/?mibextid=abc");
            Direct("Instagram",
                "https://www.instagram.com/reel/Ca_1B-3dEfG/?igsh=sample",
                "https://instagram.com/p/Ca_1B-3dEfG/?igshid=sample",
                "https://www.instagram.com/tv/Ca_1B-3dEfG/",
                "  https://WWW.INSTAGRAM.COM/reel/Ca_1B-3dEfG/  ",
                "https://m.instagram.com/example.user/reel/Ca_1B-3dEfG/",
                "https://www.instagram.com/reels/Ca_1B-3dEfG/",
                "https://instagr.am/p/Ca_1B-3dEfG/",
                "https://www.instagram.com/p/Ca_1B-3dEfG/embed/");
            Shares("Instagram",
                "https://www.instagram.com/share/reel/Ca_1B-3dEfG/",
                "https://www.instagram.com/share/reels/Ca_1B-3dEfG/",
                "https://instagram.com/share/p/Ca_1B-3dEfG/",
                "https://instagram.com/share/Ca_1B-3dEfG/");
            Direct("TikTok",
                "https://www.tiktok.com/@sample.user/video/7312345678901234567?share_id=abc",
                "https://www.tiktok.com/@sample_123/video/7312345678901234567",
                "https://m.tiktok.com/share/video/7312345678901234567",
                "https://www.tiktok.com/embed/7312345678901234567");
            Shares("TikTok",
                "https://vm.tiktok.com/ZM123Abcd/",
                "https://vt.tiktok.com/ZM123Abcd/",
                "https://www.tiktok.com/t/ZT123Abcd/");
            Direct("X",
                "https://x.com/example/status/1812345678901234567?utm_source=example",
                "https://twitter.com/example_user/status/1812345678901234567?s=20",
                "https://x.com/i/status/1812345678901234567",
                "https://mobile.twitter.com/i/web/status/1812345678901234567",
                "https://m.twitter.com/statuses/1812345678901234567",
                "https://mobile.x.com/example/status/1812345678901234567/video/2");
            Direct("Vimeo",
                "https://vimeo.com/123456789?utm_source=example",
                "https://player.vimeo.com/video/123456789?utm_source=example",
                "https://www.vimeo.com/123456789/1a2b3c4d5e",
                "https://player.vimeo.com/video/123456789?h=1a2b3c4d5e&utm_source=example");

            foreach (string invalid in new[] {
                null, "", " ", "copy a video link", "--help", "123456789",
                "file:///C:/video.mp4", "ftp://instagram.com/reel/Ca_1B-3dEfG/",
                "javascript:alert(1)", "data:text/plain,https://vimeo.com/123456789",
                "http://localhost/watch?v=123456789012345",
                "http://127.0.0.1/reel/123456789012345", "https://[::1]/123456789",
                "https://www.facebook.com.example.org/reel/123456789012345",
                "https://fakeinstagram.com/reel/Ca_1B-3dEfG/",
                "https://example.com/https://vimeo.com/123456789",
                "https://evil.tiktok.com/@sample/video/7312345678901234567",
                "https://x.com.evil.example/sample/status/1812345678901234567",
                "https://youtu.be.example.org/1B3d56_-901",
                "https://instagram.com@example.org/reel/Ca_1B-3dEfG/",
                "https://user:pass@www.facebook.com/reel/123456789012345",
                "https://user@vimeo.com/123456789", "https://x.com\\@example.org/user/status/123456789",
                "https://vimeo.com/123456789\r\n--exec test",
                "https://l.facebook.com/l.php?u=https://vimeo.com/123456789",
                "https://www.facebook.com/redirect?url=https://vimeo.com/123456789",
                "https://www.instagram.com/accounts/login/?next=/reel/Ca_1B-3dEfG/",
                "https://www.youtube.com/redirect?q=https://vimeo.com/123456789",
                "https://t.co/ExampleLink", "https://bit.ly/example",
                "https://www.youtube.com/playlist?list=PL123",
                "https://www.youtube.com/watch?list=PL123",
                "https://www.youtube.com/@sample", "https://youtu.be/1B3d56_-90",
                "https://www.facebook.com/example/", "https://www.facebook.com/example/videos/",
                "https://www.facebook.com/reel/", "https://www.facebook.com/watch/?v=abc",
                "https://facebook.com/share/r/", "https://facebook.com/watch?v=12345&v=54321",
                "https://facebook.com/watch?v=https://example.org",
                "https://facebook.com/invalid/../reel/123456789",
                "https://facebook.com/groups/sample/posts/",
                "https://facebook.com/story.php?id=12345",
                "https://facebook.com/permalink.php?story_fbid=12345&id=invalid",
                "https://fb.watch/abc/def",
                "https://www.instagram.com/sample.user/", "https://www.instagram.com/reel/",
                "https://instagram.com/share/reel/", "https://www.instagram.com/share/tv/",
                "https://instagram.com/reels/audio/", "https://instagram.com/reels/audio/123456789/",
                "https://instagram.com//p/Ca_1B-3dEfG/", "https://instagram.com/p/foo%2fbar/",
                "https://instagram.com:8080/reel/Ca_1B-3dEfG/",
                "https://www.tiktok.com/@sample", "https://www.tiktok.com/@sample/video/notanid",
                "https://www.tiktok.com/@sample/live", "https://vm.tiktok.com/abc/def/",
                "https://x.com/example", "https://twitter.com/example/status/",
                "https://x.com/example/status/1812345678901234567/video/0",
                "https://vimeo.com/channels/staffpicks", "https://vimeo.com/user123456789",
                "https://vimeo.com/123456789/bad-hash", "https://player.vimeo.com/video/abc"
            }) Check(invalid, null, false);

            var facebook = SocialLink.Parse("https://www.facebook.com/share/r/1ABcde2FgH/");
            var instagram = SocialLink.Parse("https://instagram.com/share/reel/Ca_1B-3dEfG/");
            Expect("relative share destination",ShareResolver.Next(facebook,"/reel/1234567/?mibextid=abc"),"https://www.facebook.com/reel/1234567");
            Expect("short domain",ShareResolver.Next(SocialLink.Parse("https://fb.watch/abc0123/"),"https://m.facebook.com/watch/?v=12345"),"https://www.facebook.com/watch/?v=12345");
            Expect("HTML canonical",ShareResolver.FromPage(instagram, "<link rel=\"canonical\" href=\"https://www.instagram.com/reel/Ca_1B-3dEfG/?x=1\">"),"https://www.instagram.com/reel/Ca_1B-3dEfG/");
            Expect("HTML Open Graph",ShareResolver.FromPage(facebook, "<meta content='https://m.facebook.com/watch/?v=12345&amp;foo=1' property='og:url'>"),"https://www.facebook.com/watch/?v=12345");
            Expect("remove slug", SocialLink.Parse("https://facebook.com/sample/videos/demo/12345/"),"https://www.facebook.com/sample/videos/12345/");
            Expect("keep X media index", SocialLink.Parse("https://twitter.com/example/status/12345/video/2?t=abc"),"https://x.com/example/status/12345/video/2");
            Expect("Vimeo hash", SocialLink.Parse("https://player.vimeo.com/video/123456789?h=1a2b3c4d5e&utm_source=example"), "https://player.vimeo.com/video/123456789?h=1a2b3c4d5e");
            Expect("Vimeo link", SocialLink.Parse("https://vimeo.com/123456789/1a2b3c4d5e"), "https://player.vimeo.com/video/123456789?h=1a2b3c4d5e");
            Expect("TikTok without username", SocialLink.Parse("https://www.tiktok.com/@/video/7312345678901234567/"), "https://www.tiktok.com/share/video/7312345678901234567");
            foreach (var bad in new[] { "/login", "/l.php?u=https://example.org/", "https://instagram.com/reel/ABC12345/", "https://example.org/reel/12345",
                "https://www.facebook.com.example.org/reel/12345", "http://www.facebook.com/reel/12345", "https://www.facebook.com:8080/reel/12345",
                "https://viewer@www.facebook.com/reel/12345", "file:///c:/anything.mp4", "https://127.0.0.1:443/video", "https://facebook.com/someone/" })
                Expect("refuse redirect " + bad, ShareResolver.Next(facebook,bad),null);
            Console.WriteLine("Social link checks: {0} passed, {1} failed", total - failures, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
