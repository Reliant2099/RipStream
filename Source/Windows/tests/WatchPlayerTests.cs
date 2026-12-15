using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace Cutroom
{
    internal static class WatchPlayerTests
    {
        static int passed;
        static void Check(bool value)
        {
            if (!value) throw new Exception("Watch player check failed: " + (passed + 1));
            passed++;
        }
        static void CheckRuntime()
        {
            var folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestProfile");
            var browser = WatchPlayer.CreateBrowser(folder);
            browser.CreationProperties.AdditionalBrowserArguments = "--disable-background-networking --host-resolver-rules=\"MAP * ~NOTFOUND\"";
            var window = new Window { Content = browser, Width = 600, Height = 400, ShowInTaskbar = false,
                ShowActivated = false, Opacity = 0, Left = -9000, Top = -9000 };
            Exception failure = null;
            window.ContentRendered += async delegate {
                try {
                    Task init = browser.EnsureCoreWebView2Async();
                    if (await Task.WhenAny(init, Task.Delay(20000)) != init) throw new TimeoutException("WebView2 startup");
                    await init;
                    Check(browser.CoreWebView2.Profile.IsInPrivateModeEnabled);
                    Check(browser.CoreWebView2.Source == "about:blank" || String.IsNullOrEmpty(browser.CoreWebView2.Source));
                } catch (Exception ex) { failure = ex; }
                finally { browser.Dispose(); window.Close(); }
            };
            new Application().Run(window);
            if (failure != null) throw failure;
            Console.WriteLine("Private WebView2 initialization passed with a blank page.");
        }
        [STAThread] static void Main(string[] args)
        {
            const string watch = "https://www.youtube.com/watch?v=Example0001";
            string referrer = WatchPlayer.PackageReferrer("Example.App_1.0.0.0_x64__test");
            Check(referrer == "https://example.app/");
            Check(WatchPlayer.PackageReferrer(null) == null);
            Check(WatchPlayer.PackageReferrer("RipStream.Converter") == null);
            Check(WatchPlayer.PackageReferrer("bad/name_1_x64__test") == null);
            Check(WatchPlayer.PlayerAddress(watch, null) == watch);
            Check(WatchPlayer.PlayerAddress(watch, referrer) == "https://www.youtube.com/embed/Example0001");
            Check(MediaNames.YouTube("https://youtu.be/Example0001?list=test") == watch);
            foreach (var invalid in new[] { null, "", "file:///x", "https://example.test/", watch + "&extra=123", watch + "\r\n" })
            {
                bool rejected = false;
                try { WatchPlayer.PlayerAddress(invalid, null); }
                catch (ArgumentException) { rejected = true; }
                Check(rejected);
            }
            Console.WriteLine("Watch player routing checks passed " + passed);
            Console.WriteLine(WatchPlayer.RegisteredReferrer() == null ? "Portable watch-page mode" : "Registered package mode");
            try { Console.WriteLine("Installed WebView2: " + CoreWebView2Environment.GetAvailableBrowserVersionString()); }
            catch (WebView2RuntimeNotFoundException) { Console.WriteLine("WebView2 unavailable. Use Open on YouTube."); }
            if (args.Length == 1 && args[0] == "--check-runtime") CheckRuntime();
        }
    }
}
