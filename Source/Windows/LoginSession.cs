using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Cutroom
{
    // One Firefox profile per approved video, created by this process.
    // No login data, session values or browser profile paths enter the preferences.
    internal sealed class LoginSession : IDisposable
    {
        const string Marker = ".cutroom-once";
        const string Child = "firefox";
        static readonly string Root = Path.Combine(
#if CUTROOM_TESTS
            AppDomain.CurrentDomain.BaseDirectory, "test-login",
#else
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
#endif
            "Cutroom", "OneTime");
        readonly string folder, profile, target, site;
        FileStream lease;
        Process window;
        bool approved, disposed;
        int used;
        public bool CleanupPending { get; private set; }

        public static string LoginUrl(string service)
        {
            switch (service)
            {
                case "YouTube": return "https://www.youtube.com/signin";
                case "Facebook": return "https://www.facebook.com/login/";
                case "Instagram": return "https://www.instagram.com/accounts/login/";
                case "TikTok": return "https://www.tiktok.com/login";
                case "X": return "https://x.com/i/flow/login";
                case "Vimeo": return "https://vimeo.com/log_in";
                default: throw new InvalidOperationException("Choose a supported video link first.");
            }
        }

        public static string Firefox
        {
            get
            {
                foreach (var location in new[] {Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86})
                {
                    var basePath = Environment.GetFolderPath(location);
                    if (String.IsNullOrEmpty(basePath)) continue;
                    var path = Path.Combine(basePath,"Mozilla Firefox","firefox.exe");
                    if (File.Exists(path)) return path;
                }
                return null;
            }
        }

        static bool Plain(string path)
        {
            return Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;
        }

        static bool Ours(string folder)
        {
            Guid key;
            return Plain(Root) && Plain(Path.GetDirectoryName(Root)) && Plain(folder) &&
                String.Equals(Path.GetDirectoryName(Path.GetFullPath(folder)),Root,StringComparison.OrdinalIgnoreCase) &&
                Guid.TryParseExact(Path.GetFileName(folder),"N",out key);
        }

        public LoginSession(SocialLink link)
        {
            if (link == null || link.Site == null || link.Url == null) throw new ArgumentNullException("link");
            site = link.Site;
            target = link.Url;
            LoginUrl(site);
            if (!Path.IsPathRooted(Root)) throw new InvalidOperationException("The local sign-in folder is unavailable.");
            Directory.CreateDirectory(Root);
            if (!Plain(Root) || !Plain(Path.GetDirectoryName(Root)))
                throw new InvalidOperationException("The sign-in folder must be a local folder.");
            string id = Guid.NewGuid().ToString("N");
            folder = Path.Combine(Root,id);
            profile = Path.Combine(folder,Child);
            if (Directory.Exists(folder)) throw new IOException("Choose a new session.");
            Directory.CreateDirectory(folder);
            if (!Ours(folder)) throw new IOException("Couldn’t prepare the temporary folder.");
            lease = new FileStream(Path.Combine(folder,Marker),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None);
            try
            {
                Directory.CreateDirectory(profile);
                if (!Plain(profile)) throw new IOException("Couldn’t prepare the temporary browser.");
                File.WriteAllLines(Path.Combine(profile,"user.js"),new[] {
                    "user_pref(\"browser.shell.checkDefaultBrowser\", false);",
                    "user_pref(\"browser.aboutwelcome.enabled\", false);",
                    "user_pref(\"browser.startup.homepage_override.mstone\", \"ignore\");",
                    "user_pref(\"browser.startup.page\", 0);",
                    "user_pref(\"browser.newtabpage.enabled\", false);",
                    "user_pref(\"signon.rememberSignons\", false);",
                    "user_pref(\"identity.fxaccounts.enabled\", false);",
                    "user_pref(\"browser.cache.disk.enable\", false);"
                });
            }
            catch { Dispose(); throw; }
        }

        public void Launch()
        {
            if (disposed || window != null || !Plain(profile)) throw new InvalidOperationException("Start a new sign-in.");
            string exe = Firefox;
            if (exe == null) throw new InvalidOperationException("Firefox is required for one-time sign-in. You can still convert public links and local files.");
            // Only fixed provider URLs and a new app-generated directory are passed to Firefox.
            var start = new ProcessStartInfo(exe, "-no-remote -wait-for-browser -profile \"" + profile + "\" -new-window \"" + LoginUrl(site) + "\"") {
                UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)
            };
            window = Process.Start(start);
            if (window == null) throw new InvalidOperationException("Couldn’t start the sign-in window.");
        }

        static bool BrowserHasLock(string directory)
        {
            string lockFile = Path.Combine(directory,"parent.lock");
            if (!File.Exists(lockFile)) return false;
            try { using (File.Open(lockFile, FileMode.Open, FileAccess.Read,FileShare.None)) { } return false; }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }

        public bool IsOpen
        {
            get { return (window != null && !window.HasExited) || BrowserHasLock(profile); }
        }

        bool Ready()
        {
            if (disposed || lease == null || !Ours(folder) || !Plain(profile) || IsOpen) return false;
            string store = Path.Combine(profile,"cookies.sqlite");
            return File.Exists(store) && (File.GetAttributes(store) & FileAttributes.ReparsePoint) == 0;
        }

        // Called only on the explicit confirmation inside the sign-in dialog.
        public void Approve()
        {
            if (window == null || !Ready())
                throw new InvalidOperationException("Close the separate Firefox window after signing in, then try again.");
            approved = true;
        }

        public void UseFor(SocialLink requested, SocialLink resolved, List<string> arguments)
        {
            if (!approved || requested == null || resolved == null || requested.Url != target ||
                requested.Site != site || resolved.Site != site || resolved.IsShare ||
                (!requested.IsShare && resolved.Url != target) || !Ready() || Interlocked.Exchange(ref used,1) != 0)
                throw new InvalidOperationException("Start a new sign-in for this video.");
            // Pass only this fresh directory to the bundled tool's supported login feature.
            // No exports, default browser fallback or permanent cookie file.
            arguments.Add("--cookies-from-browser");
            arguments.Add("firefox:" + profile);
        }

        // Only remove the precise directory we created. Never follow junctions.
        static void RemoveTree(string dir)
        {
            if (!Plain(dir)) throw new IOException("The temporary folder changed.");
            foreach (var child in Directory.GetFileSystemEntries(dir))
            {
                var attrs = File.GetAttributes(child);
                if ((attrs & FileAttributes.ReparsePoint) != 0) throw new IOException("Unexpected link.");
                if ((attrs & FileAttributes.Directory) != 0) RemoveTree(child);
                else
                {
                    if ((attrs & FileAttributes.ReadOnly) != 0) File.SetAttributes(child,attrs & ~FileAttributes.ReadOnly);
                    File.Delete(child);
                }
            }
            Directory.Delete(dir,false);
        }

        static bool Erase(string directory, FileStream owner)
        {
            try
            {
                if (!Ours(directory)) return false;
                string marker = Path.Combine(directory,Marker);
                if (!File.Exists(marker) || (File.GetAttributes(marker) & FileAttributes.ReparsePoint) != 0) return false;
                if (owner == null) owner = File.Open(marker,FileMode.Open,FileAccess.ReadWrite,FileShare.None);
                string browser = Path.Combine(directory,Child);
                if (Directory.Exists(browser))
                {
                    if (!Plain(browser) || BrowserHasLock(browser)) return false;
                    RemoveTree(browser);
                }
                owner.Dispose();
                owner = null;
                File.Delete(marker);
                Directory.Delete(directory,false);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            finally { if (owner != null) owner.Dispose(); }
        }

        public static void CleanStale()
        {
            try
            {
                if (!Plain(Root) || !Plain(Path.GetDirectoryName(Root))) return;
                foreach (var dir in Directory.GetDirectories(Root)) Erase(dir,null);
            }
            catch (IOException) {}
            catch (UnauthorizedAccessException) {}
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            approved = false;
            try
            {
                if (window != null && !window.HasExited)
                {
                    // Cancel remains available while the user is in Firefox. Let that
                    // process end on its own and keep the profile leased until then.
                    CleanupPending = true;
                    var active = window;
                    var keep = lease;
                    window = null;
                    lease = null;
                    System.Threading.Tasks.Task.Run(delegate {
                        try { active.WaitForExit(); Erase(folder,keep); }
                        finally { active.Dispose(); keep.Dispose(); }
                    });
                    return;
                }
                var handle = lease;
                lease = null;
                CleanupPending = !Erase(folder,handle);
                for (int i=0; CleanupPending && i<3; i++)
                {
                    Thread.Sleep(100);
                    CleanupPending = !Erase(folder,null);
                }
            }
            finally
            {
                if (lease != null) lease.Dispose();
                if (window != null) window.Dispose();
            }
        }

#if CUTROOM_TESTS
        // Synthetic fixtures reside exclusively under the test executable's directory.
        internal string TestFolder { get { return profile; } }
        internal void ApproveFixture() { approved = Ready(); }
#endif
    }
}

