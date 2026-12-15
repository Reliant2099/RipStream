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
            string watch = MediaNames.YouTube(input);
            if (watch == null) throw new InvalidOperationException("Choose a YouTube video link.");
            string helper = Path.Combine(Path.GetDirectoryName(typeof(WatchNow).Assembly.Location), "RipStream.WatchPlayer.dll");
            if (File.Exists(helper))
            {
                try
                {
                    var player = Assembly.LoadFrom(helper).GetType("Cutroom.WatchPlayer", true);
                    player.GetMethod("Show").Invoke(null, new object[] { owner, watch });
                    return;
                }
                catch (Exception) { /* Missing or incompatible optional player. */ }
            }
            try { Process.Start(new ProcessStartInfo(watch) { UseShellExecute = true }); }
            catch (Exception) { MessageBox.Show(owner, "Couldn’t open your browser.\n\n" + watch, "RipStream"); }
        }
    }
}
