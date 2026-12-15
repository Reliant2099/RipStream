using System;
using System.IO;
using System.Reflection;

// Exercise the built app without navigating to a real video or opening a browser.
static class WatchRouting
{
    const BindingFlags Methods = BindingFlags.NonPublic | BindingFlags.Static;

    [STAThread] static int Main(string[] args)
    {
        try {
            string app = Path.GetFullPath(args[0]);
            string dir = Path.Combine(Path.GetFullPath(args[1]), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string copy = Path.Combine(dir, "RipStream.exe");
            File.Copy(app, copy);
            var isolated = Assembly.LoadFile(copy);
            if (isolated.Location != copy) throw new Exception("Expected an isolated test copy.");
            var route = isolated.GetType("Cutroom.WatchNow", true).GetMethod("Route", Methods);
            int calls = 0;
            Action<string> browser = url => {
                if (url != "https://www.youtube.com/watch?v=Example0001") throw new Exception("Noncanonical URL");
                calls++;
            };
            object[] valid = { null, "https://youtu.be/Example0001?list=test", browser };
            route.Invoke(null, valid);
            if (calls != 1) throw new Exception("Missing helper did not open the browser.");
            File.WriteAllText(Path.Combine(dir, "RipStream.WatchPlayer.dll"), "invalid fixture");
            route.Invoke(null, valid);
            if (calls != 2) throw new Exception("Incomplete helper did not open the browser.");
            foreach (string file in new[] { "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.Wpf.dll", "WebView2Loader.dll" })
                File.WriteAllText(Path.Combine(dir, file), "invalid fixture");
            route.Invoke(null, valid);
            if (calls != 3) throw new Exception("Incompatible helper did not open the browser.");
            try {
                route.Invoke(null, new object[] { null, "https://example.test/", browser });
                throw new Exception("Expected an invalid URL to be rejected.");
            } catch (TargetInvocationException ex) {
                if (!(ex.InnerException is InvalidOperationException) || calls != 3) throw;
            }
            Console.WriteLine("PASS Watch now browser fallback for absent, incomplete and incompatible helpers, invalid URL rejected");

            var packaged = Assembly.LoadFrom(app);
            var resolver = packaged.GetType("Cutroom.WatchNow", true).GetMethod("Player", Methods);
            var player = (MethodInfo)resolver.Invoke(null, null);
            bool bundled = File.Exists(Path.Combine(Path.GetDirectoryName(app), "RipStream.WatchPlayer.dll"));
            if ((player != null) != bundled || (player != null && (!player.IsStatic || player.ReturnType != typeof(void))))
                throw new Exception("Packaged player or its dependencies are incomplete.");
            Console.WriteLine(bundled ? "PASS packaged Watch now entry point" : "PASS browser-only package");
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
