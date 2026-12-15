using System;
namespace Cutroom
{
    internal static class BrowserTests
    {
        const string Video="cutroom://open/?mode=video&url=";
        const string Batch="cutroom://open/?mode=batch&url=";
        static int checks;
        static void Check(bool value) { if(!value) throw new Exception("Browser link test failed " + checks); checks++; }
        static void Main()
        {
            const string yt="https://www.youtube.com/";
            string watch=yt+"watch?v=clip0000001&list=PL0123456789abcdef";
            string escaped=Uri.EscapeDataString(watch);
            var a=BrowserLink.Parse(new[]{Video+escaped});
            var b=BrowserLink.Parse(new[]{Batch+escaped});
            Check(a!=null && !a.Batch && a.Url==yt+"watch?v=clip0000001");
            Check(b!=null && b.Batch && b.Url==yt+"playlist?list=PL0123456789abcdef");
            foreach (string id in new[]{"WL","LL"})
            {
                var context=Uri.EscapeDataString(yt+"watch?v=clip0000001&list="+id+"&index=2");
                Check(BrowserLink.Parse(new[]{Video+context}).Url==yt+"watch?v=clip0000001");
                Check(BrowserLink.Parse(new[]{Batch+context}).Url==yt+"playlist?list="+id);
                Check(BrowserLink.Parse(new[]{Batch+context+"&login=1"})==null);
            }
            const string studio="https://studio.youtube.com/";
            Check(BrowserLink.Parse(new[]{Video+Uri.EscapeDataString(studio+"video/clip0000001/edit")}).Url==a.Url);
            Check(BrowserLink.Parse(new[]{Batch+Uri.EscapeDataString(studio+"playlist/PL0123456789abcdef/videos")}).Url==b.Url);
            foreach(string page in new[]{yt+"@test",yt+"@test/videos","https://www.tiktok.com/@sample",
                   "https://vimeo.com/channels/staffpicks","https://www.youtube.com/@%E6%97%A5%E6%9C%AC"})
                Check(BrowserLink.Parse(new[]{Batch+Uri.EscapeDataString(page)}).Batch);
            foreach(string page in new[]{"https://www.instagram.com/reel/ABCDef22/","https://x.com/test/status/2345",
                   "https://www.facebook.com/watch/?v=1344","https://vimeo.com/777","https://youtu.be/clip0000001"})
                Check(!BrowserLink.Parse(new[]{Video+Uri.EscapeDataString(page)}).Batch);
            foreach(string page in new[]{"https://open.spotify.com/playlist/1234567890abcdEFGHijkl",
                   "https://music.apple.com/us/playlist/test/pl.u-Fake987"}) {
                Check(BrowserLink.Parse(new[]{Video+Uri.EscapeDataString(page)})==null);
                Check(BrowserLink.Parse(new[]{Batch+Uri.EscapeDataString(page)})==null);
            }
            foreach(string bad in new[]{"",null,"cutroom://open/?mode=auto&url="+escaped,Video+escaped+"&login=1",Video+escaped+"#run",Video+escaped+"%00",
                       Batch+"file%3A%2F%2F%2Ftmp",Batch+"%22--run",Video+"%x1",Batch+new string('a',20000),
                       Video+yt+"@example",Batch+yt+"watch?v=clip0000001",Batch+"https://youtube.com.evil.net/@test",
                       "https://www.youtube.com/@test",Video+"http://youtu.be/clip0000001",Video+"https://localhost/video/extra",
                       Video+"https://www.youtube.com@other.test/watch?v=clip0000001",Batch+escaped+"%0D%0Aflag",
                       Video+Uri.EscapeDataString("https://youtu.be/clip0000001\" -no-remote")})
                Check(BrowserLink.Parse(new[]{bad})==null);
            Check(BrowserLink.Parse(new string[0])==null);
            Check(BrowserLink.Parse(new[]{Video+escaped,"--flag"})==null);
            Console.WriteLine("Browser handoff checks passed " + checks);
        }
    }
}
