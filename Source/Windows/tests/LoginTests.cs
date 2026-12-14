using System;
using System.Collections.Generic;
using System.IO;

namespace Cutroom
{
    // Test-only build. No browser is launched and no real profile is opened.
    internal static class LoginTests
    {
        static int total;
        static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception("Failed " + label);
            total++;
        }
        static void Refuses(Action action, string label)
        {
            try { action(); }
            catch (InvalidOperationException) { total++; return; }
            throw new Exception("Should have refused " + label);
        }
        static int Main()
        {
            var instagram = SocialLink.Parse("https://www.instagram.com/reel/ABCcdefg_12/");
            var other = SocialLink.Parse("https://www.instagram.com/reel/ABCcdefg_13/");
            var x = SocialLink.Parse("https://x.com/example/status/12345");
            foreach (string provider in new[] {"Instagram","YouTube","Facebook","X","TikTok","Vimeo"}) {
                var url = new Uri(LoginSession.LoginUrl(provider));
                Check(url.Scheme=="https" && String.IsNullOrEmpty(url.UserInfo) && url.IsDefaultPort,provider);
            }
            Refuses(()=>LoginSession.LoginUrl("https://example.org"),"unlisted site");
            var one = new LoginSession(instagram);
            var two = new LoginSession(instagram);
            var args = new List<string>();
            try
            {
                Check(one.TestFolder != two.TestFolder,"isolated sessions");
                Check(one.TestFolder.StartsWith(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-login") + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),"test isolation");
                Check(File.Exists(Path.Combine(one.TestFolder,"user.js")),"new folder initialized");
                Check(!one.IsOpen,"no implicit browser launch");
                LoginSession.CleanStale();
                Check(Directory.Exists(one.TestFolder) && Directory.Exists(two.TestFolder),"keep active leases");
                Refuses(()=>one.Approve(),"never opened");
                Refuses(()=>one.UseFor(instagram,instagram,args),"unapproved");
                Check(args.Count==0,"no fallback");
                // Empty marker for file-presence checks. No cookies or browser data.
                File.WriteAllText(Path.Combine(one.TestFolder,"cookies.sqlite"),"");
                one.ApproveFixture();
                Refuses(()=>one.UseFor(instagram,x,args),"cross-platform resolution");
                Refuses(()=>one.UseFor(x,x,args),"different site");
                Refuses(()=>one.UseFor(instagram,other,args),"different link");
                Refuses(()=>one.UseFor(other,other,args),"different video");
                Check(args.Count==0,"no arguments on failure");
                one.UseFor(instagram,instagram,args);
                Check(args.Count==2 && args[0]=="--cookies-from-browser" && args[1]=="firefox:"+one.TestFolder,"scoped one-shot authorization");
                Refuses(()=>one.UseFor(instagram,instagram,args),"session replay");
                string mock = Path.Combine(two.TestFolder,"storage","nested");
                Directory.CreateDirectory(mock);
                string p = Path.Combine(mock,"test.txt");
                File.WriteAllText(p,"test");
                File.SetAttributes(p,FileAttributes.ReadOnly);
            }
            finally { one.Dispose(); two.Dispose(); }
            Check(!Directory.Exists(one.TestFolder) && !one.CleanupPending,"profile removed");
            Check(!Directory.Exists(two.TestFolder) && !two.CleanupPending,"nested files removed");
            Refuses(()=>one.UseFor(instagram,instagram,args),"after disposal");
            one.Dispose();
            var busy = new LoginSession(x);
            using (var held=File.Create(Path.Combine(busy.TestFolder,"parent.lock")))
            {
                Check(busy.IsOpen,"locked browser profile");
                busy.Dispose();
                Check(busy.CleanupPending && Directory.Exists(busy.TestFolder),"preserve locked profiles");
            }
            LoginSession.CleanStale();
            Check(!Directory.Exists(busy.TestFolder),"retry stale cleanup after lock released");
            Console.WriteLine("One-time sign-in checks passed " + total);
            return 0;
        }
    }
}

