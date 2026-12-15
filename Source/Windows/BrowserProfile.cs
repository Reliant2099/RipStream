using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace Cutroom
{
    internal enum SignInBrowser { Firefox, Brave, Chrome, Separate }

    // A regular profile belongs to the browser. We only list standard profile
    // folders on request, never read their contents or take ownership of them.
    internal sealed class BrowserProfile
    {
        internal readonly SignInBrowser Browser;
        readonly string directory;
        internal string Name { get { return Path.GetFileName(directory); } }

        BrowserProfile(SignInBrowser browser, string folder)
        {
            Browser=browser;
            directory=folder;
        }

        internal static string Executable(SignInBrowser browser)
        {
            string relative;
            switch (browser)
            {
                case SignInBrowser.Separate:
                case SignInBrowser.Firefox: relative=@"Mozilla Firefox\firefox.exe"; break;
                case SignInBrowser.Brave: relative=@"BraveSoftware\Brave-Browser\Application\brave.exe"; break;
                case SignInBrowser.Chrome: relative=@"Google\Chrome\Application\chrome.exe"; break;
                default: throw new InvalidOperationException("Choose a supported browser.");
            }
            foreach (var location in new[]{Environment.SpecialFolder.ProgramFiles,Environment.SpecialFolder.ProgramFilesX86,
                                          Environment.SpecialFolder.LocalApplicationData})
            {
                string root=Environment.GetFolderPath(location);
                if (String.IsNullOrEmpty(root)) continue;
                string path=Path.Combine(root,relative);
                if (File.Exists(path)) return path;
            }
            return null;
        }

        static string ProfileRoot(SignInBrowser browser)
        {
            string relative;
            switch (browser)
            {
                case SignInBrowser.Firefox: relative=@"Mozilla\Firefox\Profiles"; break;
                case SignInBrowser.Brave: relative=@"BraveSoftware\Brave-Browser\User Data"; break;
                case SignInBrowser.Chrome: relative=@"Google\Chrome\User Data"; break;
                default: throw new InvalidOperationException("Choose a regular browser.");
            }
#if CUTROOM_TESTS
            string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-browsers");
#else
            string root=Environment.GetFolderPath(browser==SignInBrowser.Firefox
                ? Environment.SpecialFolder.ApplicationData : Environment.SpecialFolder.LocalApplicationData);
#endif
            if (String.IsNullOrEmpty(root)) throw new InvalidOperationException("The browser profile folder is unavailable.");
            return Path.Combine(root,relative);
        }

        static bool Plain(string path)
        {
            return Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint)==0;
        }

        internal bool Available
        {
            get {
                try {
                    return Plain(ProfileRoot(Browser)) && Plain(directory) &&
                        File.Exists(Path.Combine(directory,Browser==SignInBrowser.Firefox ? "prefs.js" : "Preferences"));
                }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
            }
        }

        internal static List<BrowserProfile> Find(SignInBrowser browser)
        {
            string root=ProfileRoot(browser);
            var profiles=new List<BrowserProfile>();
            if (Plain(root))
                foreach (string path in Directory.GetDirectories(root))
                {
                    string name=Path.GetFileName(path);
                    if (browser==SignInBrowser.Firefox
                        ? !Regex.IsMatch(name,@"\A[\w-]+\.[^\p{C}]+\z")
                        : !Regex.IsMatch(name,@"\A(?:Default|Profile [0-9]+)\z")) continue;
                    var item=new BrowserProfile(browser,path);
                    if (item.Available) profiles.Add(item);
                }
            profiles.Sort((a,b)=>String.Compare(a.Name,b.Name,StringComparison.OrdinalIgnoreCase));
            return profiles;
        }

        // Pin both the normal tab and every approved tool invocation to the
        // same profile. Never guess from whichever profile was active last.
        internal string TabArguments(string site)
        {
            string home=new Uri(LoginSession.LoginUrl(site)).GetLeftPart(UriPartial.Authority)+"/";
            return Browser==SignInBrowser.Firefox
                ? "-profile \""+directory+"\" -new-tab \""+home+"\""
                : "--profile-directory=\""+Name+"\" \""+home+"\"";
        }

        internal string ToolProfile
        {
            get {
                if (!Available) throw new InvalidOperationException("The chosen profile is unavailable. Choose a browser and sign in again.");
                return Browser==SignInBrowser.Firefox ? "firefox:"+directory+"::none"
                    : Browser.ToString().ToLowerInvariant()+":"+Name;
            }
        }

        internal void OpenTab(string site)
        {
            string exe=Executable(Browser);
            if (exe==null || !Available) throw new InvalidOperationException("Check the selected browser and profile, then try again.");
            var start=new ProcessStartInfo(exe,TabArguments(site)) {
                UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(exe)
            };
            using (var process=Process.Start(start))
                if (process==null) throw new InvalidOperationException("Couldn’t open the browser tab.");
        }
    }
}
