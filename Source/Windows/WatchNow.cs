using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;

namespace Cutroom
{
    // Keep the portable converter independent of the optional WebView2 SDK.
    internal static class WatchNow
    {
        public static void Show(Window owner, string input)
        {
            Route(owner, input, watch => {
                try { Process.Start(new ProcessStartInfo(watch) { UseShellExecute = true }); }
                catch (Exception) { MessageBox.Show(owner, "Couldn’t open your browser.\n\n" + watch, "RipStream"); }
            });
        }

        static MethodInfo Player()
        {
            string folder = Path.GetDirectoryName(typeof(WatchNow).Assembly.Location);
            string helper = Path.Combine(folder, "RipStream.WatchPlayer.dll");
            if (!File.Exists(helper) || !File.Exists(Path.Combine(folder, "Microsoft.Web.WebView2.Core.dll")) ||
                !File.Exists(Path.Combine(folder, "Microsoft.Web.WebView2.Wpf.dll")) ||
                !File.Exists(Path.Combine(folder, "WebView2Loader.dll"))) return null;
            return Assembly.LoadFrom(helper).GetType("Cutroom.WatchPlayer", true)
                .GetMethod("Show", new[] { typeof(Window), typeof(string) });
        }

        internal static void Route(Window owner, string input, Action<string> openBrowser)
        {
            string watch = MediaNames.YouTube(input);
            if (watch == null) throw new InvalidOperationException("Choose a YouTube video link.");
            try {
                var player = Player();
                if (player != null)
                {
                    player.Invoke(null, new object[] { owner, watch });
                    return;
                }
            } catch (Exception) { /* Missing or incompatible optional player. */ }
            openBrowser(watch);
        }
    }
}
