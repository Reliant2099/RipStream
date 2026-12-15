using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;

namespace Cutroom
{
    // One approval per video or batch. Only separate Firefox profiles are ours.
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
        readonly BrowserProfile regular;
        readonly bool collection;
        BatchIndex preview;
        bool uploadsRead;
        Dictionary<BatchItem,string> available;
        HashSet<string> selected;
        internal bool IsCollection { get { return collection; } }
        FileStream lease;
        Process window;
        bool approved, disposed, profileStarted, tabOpened;
        int used;
        public bool CleanupPending { get; private set; }

        // Never surface raw downloader errors, which can contain local paths and URLs.
        internal static string Failure(string error)
        {
            if (Regex.IsMatch(error,@"failed to decrypt|app.bound encryption|DPAPI|could not copy .{0,32}cookie database|database is locked",RegexOptions.IgnoreCase))
                return "Your browser blocked session access. Choose Separate Firefox to sign in without using your regular profile.";
            if (Regex.IsMatch(error,@"cookies.*(?:expired|no longer valid)|not logged in",RegexOptions.IgnoreCase))
                return "The sign-in expired or didn’t finish. Check the account in your browser or try Separate Firefox.";
            if (Regex.IsMatch(error,@"could not find .{0,32}cookies? database|(?:failed|unable) to (?:load|extract|copy).*cookies|no such table: moz_cookies",RegexOptions.IgnoreCase))
                return "Couldn’t read the browser session. Check your profile and sign in again, or choose Separate Firefox.";
            return null;
        }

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

        public LoginSession(SocialLink link) : this(link,null) {}
        public LoginSession(CollectionLink link) : this(link,null) {}

        internal LoginSession(SocialLink link, BrowserProfile regular) : this(link==null?null:link.Site,link==null?null:link.Url,false,regular) {}
        internal LoginSession(CollectionLink link, BrowserProfile regular) : this(link==null?null:link.Site,link==null?null:link.Url,true,regular) {}

        LoginSession(string service, string url, bool batch, BrowserProfile browser)
        {
            if (service == null || url == null) throw new ArgumentNullException("link");
            collection=batch;
            site = service;
            target = url;
            LoginUrl(site);
            regular=browser;
            if (regular!=null) return;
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
            if (disposed || window != null || tabOpened) throw new InvalidOperationException("Start a new sign-in.");
            if (regular!=null) {
                regular.OpenTab(site);
                tabOpened=true;
                return;
            }
            if (!Plain(profile)) throw new InvalidOperationException("Start a new sign-in.");
            string exe = BrowserProfile.Executable(SignInBrowser.Separate);
            if (exe == null) throw new InvalidOperationException("Separate Firefox requires desktop Firefox. Choose an installed browser or install Firefox.");
            // Only fixed provider URLs and a new app-generated directory are passed to Firefox.
            var start = new ProcessStartInfo(exe, "-new-instance -wait-for-browser -profile \"" + profile + "\" -new-window \"" + LoginUrl(site) + "\"") {
                UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)
            };
            window = Process.Start(start);
            if (window == null) throw new InvalidOperationException("Couldn’t start the sign-in window.");
        }

        static bool BrowserHasLock(string directory)
        {
            string lockFile = Path.Combine(directory,"parent.lock");
            try { using (File.Open(lockFile, FileMode.Open, FileAccess.Read,FileShare.None)) { } return false; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }

        public bool IsOpen
        {
            get { return regular==null && ProfileBusy(window); }
        }

        bool ProfileBusy(Process launcher)
        {
            // The launcher may outlive the window. Wait through startup, then
            // watch the lock on this particular profile instead of the process.
            if (BrowserHasLock(profile)) { profileStarted=true; return true; }
            // A fast launch and exit can fall between polls. A store in
            // this fresh profile is also evidence that startup completed.
            return !profileStarted && launcher!=null && !launcher.HasExited && !HasStore();
        }

        // Check file metadata only. Closing Firefox never implies approval.
        bool HasStore()
        {
            try {
                if (!Ours(folder) || !Plain(profile)) return false;
                var store = new FileInfo(Path.Combine(profile,"cookies.sqlite"));
                return store.Exists && (store.Attributes & FileAttributes.ReparsePoint) == 0 && store.Length > 0;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal bool Ready()
        {
            return !disposed && (regular!=null ? tabOpened && regular.Available :
                lease!=null && !IsOpen && HasStore());
        }

        // Called only on the explicit confirmation inside the sign-in dialog.
        public void Approve()
        {
            if ((regular==null && window==null) || !Ready())
                throw new InvalidOperationException("The browser session isn’t available. Sign in again.");
            approved = true;
        }

        public void UseFor(SocialLink requested, SocialLink resolved, List<string> arguments)
        {
            if (collection || !approved || requested == null || resolved == null || requested.Url != target ||
                requested.Site != site || resolved.Site != site || resolved.IsShare ||
                (!requested.IsShare && resolved.Url != target) || !Ready() || Interlocked.Exchange(ref used,1) != 0)
                throw new InvalidOperationException("Start a new sign-in for this video.");
            Attach(arguments);
        }

        void Attach(List<string> arguments)
        {
            // Only the bundled tool loads the approved profile. No cookie
            // export, automatic profile selection or fallback to another browser.
            string source=regular!=null ? regular.ToolProfile : "firefox:" + profile;
            arguments.Add("--cookies-from-browser");
            arguments.Add(source);
        }

        void RequireBatch(bool valid)
        {
            if (!collection || !approved || !valid || !Ready())
                throw new InvalidOperationException("Sign in and preview this collection again.");
        }

        // The authenticated subprocess is scoped to one collection. Only the
        // channel's own verified uploads list may supplement a channel scan.
        internal void UseForPreview(BatchIndex index, string url, List<string> args)
        {
            RequireBatch(index!=null && index.Login==this && index.Link.Url==target && index.Link.Site==site &&
                available==null && (preview==null ? url==target :
                preview==index && !uploadsRead && site=="YouTube" && index.Link.Kind=="Channel" &&
                url!=null && url==index.UploadsUrl));
            if (preview!=null) uploadsRead=true;
            preview=index;
            Attach(args);
        }

        internal void SealPreview(BatchIndex index)
        {
            RequireBatch(preview!=null && index==preview && available==null);
            available=new Dictionary<BatchItem,string>();
            foreach (var row in index.Items)
                if(row.Eligible) available.Add(row,row.Url);
        }

        internal void SelectItems(BatchIndex index, BatchItem[] entries)
        {
            RequireBatch(preview!=null && index==preview && available!=null && selected==null && entries!=null && entries.Length>0);
            var urls=new HashSet<string>(StringComparer.Ordinal);
            string original;
            foreach (var row in entries)
                if (row==null || !row.Eligible || !row.Selected ||
                    !available.TryGetValue(row,out original) || original!=row.Url || !urls.Add(row.Url))
                    throw new InvalidOperationException("Select recordings from this preview only.");
            selected=urls;
        }

        internal void UseForBatchItem(SocialLink item, List<string> args)
        {
            RequireBatch(selected!=null && item!=null && item.Site==site && !item.IsShare && selected.Contains(item.Url));
            selected.Remove(item.Url);
            Attach(args);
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
            preview=null;
            available=null;
            selected=null;
            // Regular tabs and their profiles always belong to the user.
            if (regular!=null) return;
            try
            {
                if (window != null && IsOpen)
                {
                    // Cancel leaves Firefox alone. Hold the lease until this
                    // profile is released, even if the launcher exits first.
                    CleanupPending = true;
                    var active = window;
                    var keep = lease;
                    window = null;
                    lease = null;
                    System.Threading.Tasks.Task.Run(async delegate {
                        try {
                            while (ProfileBusy(active)) await System.Threading.Tasks.Task.Delay(500);
                            Erase(folder,keep);
                        }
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
        internal void SetTestLauncher(Process process) { window=process; }
        internal void MarkTabOpenedForTest()
        {
            if (regular==null || disposed || tabOpened) throw new InvalidOperationException("Expected an unopened regular profile.");
            tabOpened=true;
        }
        internal void ApproveFixture() { approved = Ready(); }
#endif
    }
}

