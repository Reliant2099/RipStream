#if CUTROOM_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Cutroom
{
    // Synthetic entries and profile markers only. No browser or downloader
    // processes, site requests, user profiles or real sign-ins.
    internal static class AccessTests
    {
        const string Root = "https://www.youtube.com/";
        const string Channel = "UC0123456789abcdefghijkl";
        const string Uploads = Root + "playlist?list=UU0123456789abcdefghijkl";
        const string Playlist = Root + "playlist?list=PL0123456789abcdefghijkl";
        const string Watch = Root + "watch?v=";
        const string Private = @"{""id"":""clip0000001"",""title"":""Rehearsal"",""availability"":""private"",""playlist_channel_id"":""UC0123456789abcdefghijkl""}";
        const string Unlisted = @"{""id"":""clip0000002"",""title"":""Review copy"",""availability"":""unlisted""}";
        const string LoginRequired = @"{""id"":""clip0000003"",""title"":""Internal recording"",""availability"":""needs_auth""}";
        static int checks;

        static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception("Failed " + label);
            checks++;
        }

        static void CheckArguments(CollectionLink link)
        {
            var args = new BatchIndex(link).PreviewArguments(AppDomain.CurrentDomain.BaseDirectory,link.Url);
            Check(args.Contains("--ignore-config"), "ignore user configuration for " + link.Site);
            Check(args.Contains("--simulate"), "preview only for " + link.Site);
            Check(args.Contains("--no-cookies-from-browser"), "browser cookies disabled for " + link.Site);
            Check(!args.Any(arg => arg.StartsWith("--cookies", StringComparison.Ordinal) ||
                arg.StartsWith("firefox:", StringComparison.OrdinalIgnoreCase)), "no profile supplied for " + link.Site);
            Check(args[args.Length-2] == "--" && args.Last() == link.Url, "canonical preview URL for " + link.Site);
            using (var session = new LoginSession(link))
            {
                Approve(session);
                var index = new BatchIndex(link,session);
                args = index.PreviewArguments(AppDomain.CurrentDomain.BaseDirectory,link.Url);
                Check(args.Contains("--simulate") && args.Contains("--ignore-config") && !args.Contains("--no-cookies-from-browser"),
                    "signed-in preview remains metadata only");
                Check(args.Count(a => a=="--cookies-from-browser")==1 &&
                    args[Array.IndexOf(args,"--cookies-from-browser")+1]=="firefox:"+session.TestFolder &&
                    args.Last()==link.Url, "explicit temporary profile for " + link.Site);
            }
        }

        static void CheckEntries(CollectionLink link)
        {
            var index = new BatchIndex(link);
            index.Add(Private);
            index.Add(Private);
            index.Add(Unlisted);
            index.Add(LoginRequired);
            index.Add(@"{""id"":""clip0000004"",""title"":""[Deleted video]""}");
            index.Add(@"{""id"":""clip0000005"",""title"":""Scheduled"",""live_status"":""is_upcoming""}");
            index.Add(@"{""id"":""clip0000006"",""title"":""Premium"",""availability"":""premium_only""}");
            index.Add(@"{""id"":""clip0000007"",""title"":""[Unavailable video]""}");
            index.Add(@"{""id"":""clip0000008"",""title"":""[Private video]""}");
            index.Add(@"{""id"":""clip0000009"",""title"":""Public"",""availability"":""public""}");
            Check(index.Items.Count == 9 && index.Duplicates == 1, "deduplication");
            string[] available = { Watch + "clip0000002", Watch + "clip0000009" };
            Check(index.Items.Where(i => i.Eligible).Select(i => i.Url).SequenceEqual(available),
                "only accessible unlisted and public entries");
            Check(index.Items.Where(i => i.Selected).Select(i => i.Url).SequenceEqual(available), "default selection");
            foreach (var row in index.Items) row.Selected = true;
            Check(index.Items.Where(i => i.Selected).Select(i => i.Url).SequenceEqual(available),
                "select all cannot enable private or unavailable rows");
        }

        static void Refuses(Action action, string label)
        {
            try { action(); }
            catch (InvalidOperationException) { checks++; return; }
            throw new Exception("Should have refused " + label);
        }

        static void Deny(Action<List<string>> action, string label)
        {
            var args = new List<string>();
            Refuses(() => action(args), label);
            Check(args.Count == 0, "no arguments added for " + label);
        }

        static void Allow(LoginSession session, Action<List<string>> action, string label)
        {
            Allow("firefox:" + session.TestFolder, action, label);
        }

        static void Allow(string expectedProfile, Action<List<string>> action, string label)
        {
            var args = new List<string>();
            action(args);
            Check(args.SequenceEqual(new[] { "--cookies-from-browser", expectedProfile }), label);
        }

        static void Approve(LoginSession session)
        {
            var testRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-login") + Path.DirectorySeparatorChar;
            Check(session.TestFolder.StartsWith(testRoot, StringComparison.OrdinalIgnoreCase) && !session.IsOpen, "isolated, closed fixture");
            File.WriteAllText(Path.Combine(session.TestFolder,"cookies.sqlite"),"synthetic");
            session.ApproveFixture();
        }

        static SocialLink CheckProvider(string site, string loginUrl, string address, string shareAddress = null)
        {
            var video = SocialLink.Parse(address);
            Check(video != null && !video.IsShare && video.Site == site, site + " video routing");
            Check(LoginSession.LoginUrl(video.Site) == loginUrl, site + " sign-in destination");
            var other = SocialLink.Parse(site == "YouTube" ? "https://vimeo.com/123456789" : Watch + "clip0000001");
            using (var session = new LoginSession(video))
            {
                Deny(a => session.UseFor(video,video,a), site + " before confirmation");
                Approve(session);
                Deny(a => session.UseFor(other,other,a), site + " approval used on " + other.Site);
                Deny(a => session.UseFor(video,other,a), site + " video redirected to " + other.Site);
                Allow(session, a => session.UseFor(video,video,a), site + " approved video");
                Deny(a => session.UseFor(video,video,a), site + " repeated conversion");
            }
            if (shareAddress == null) return video;
            var share = SocialLink.Parse(shareAddress);
            Check(share != null && share.IsShare && share.Site == site, site + " share routing");
            using (var session = new LoginSession(share))
            {
                Approve(session);
                Deny(a => session.UseFor(share,share,a), site + " unresolved share");
                Deny(a => session.UseFor(share,other,a), site + " share redirected to " + other.Site);
                Allow(session, a => session.UseFor(share,video,a), site + " resolved share");
            }
            return video;
        }

        static void CheckRegularPlaylist(BrowserProfile profile, string expected)
        {
            var link = CollectionLink.Parse(Playlist);
            var session = new LoginSession(link,profile);
            var index = new BatchIndex(link,session);
            using (session)
            {
                session.MarkTabOpenedForTest();
                Deny(a => session.UseForPreview(index,link.Url,a), "opening a tab cannot authorize a preview");
                session.Approve();
                var args = index.PreviewArguments(AppDomain.CurrentDomain.BaseDirectory,link.Url);
                Check(args.Count(a => a=="--cookies-from-browser")==1 &&
                    args[Array.IndexOf(args,"--cookies-from-browser")+1]==expected &&
                    !args.Contains("--no-cookies-from-browser") && args.Last()==link.Url,
                    profile.Browser + " uses selected profile for playlist preview");
                index.Add(Private);
                index.Add(Unlisted);
                index.Add(LoginRequired);
                index.Items[1].Selected = false;
                session.SealPreview(index);
                session.SelectItems(index,index.Items.Where(i => i.Selected).ToArray());
                Deny(a => session.UseForBatchItem(SocialLink.Parse(index.Items[1].Url),a), "unchecked regular profile entry");
                Allow(expected, a => session.UseForBatchItem(SocialLink.Parse(index.Items[0].Url),a),
                    profile.Browser + " uses preview profile for a selected recording");
            }
            Deny(a => session.UseForBatchItem(SocialLink.Parse(index.Items[2].Url),a), "unused selection after ending session");
            Check(!session.CleanupPending && profile.Available, "regular playlist profile preserved");
        }

        static void CheckRegularBrowser(SignInBrowser browser, string relative, SocialLink[] videos)
        {
            // BrowserProfile.Find is rooted here only in CUTROOM_TESTS builds.
            var root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-browsers",relative);
            bool firefox = browser==SignInBrowser.Firefox;
            string first = firefox ? "sample01.default-release" : "Default";
            string chosen = firefox ? "sample02.Video work" : "Profile 7";
            string invalid = firefox ? "not-a-profile" : "Guest Profile";
            string marker = firefox ? "prefs.js" : "Preferences";
            var created = new List<string>();
            try
            {
                foreach (var name in new[] {first,chosen,invalid})
                {
                    string dir = Path.Combine(root,name);
                    if (Directory.Exists(dir)) throw new Exception("Pre-existing test profile " + dir);
                    Directory.CreateDirectory(dir);
                    created.Add(dir);
                    File.WriteAllText(Path.Combine(dir,marker),"synthetic " + name);
                }
                var profiles = BrowserProfile.Find(browser);
                Check(profiles.Select(p => p.Name).SequenceEqual(new[] {first,chosen}), browser + " lists only usable profiles");
                var profile = profiles.Single(p => p.Name==chosen);
                string path = Path.Combine(root,chosen);
                string expected = firefox ? "firefox:"+path+"::none" : browser.ToString().ToLowerInvariant()+":"+chosen;
                string tab = firefox ? "-profile \""+path+"\" -new-tab " : "--profile-directory=\""+chosen+"\" ";
                foreach (var video in videos)
                {
                    string label = browser + " " + video.Site;
                    var home = new Uri(LoginSession.LoginUrl(video.Site)).GetLeftPart(UriPartial.Authority)+"/";
                    Check(profile.TabArguments(video.Site)==tab+"\""+home+"\"",label + " opens selected profile on provider homepage");
                    using (var session = new LoginSession(video,profile))
                    {
                        Refuses(session.Approve,label + " before opening a tab");
                        session.MarkTabOpenedForTest();
                        Check(session.TestFolder==null && !session.IsOpen && session.Ready(), label + " no temporary profile or close wait");
                        Deny(a => session.UseFor(video,video,a),label + " tab without confirmation");
                        session.Approve();
                        var other = videos.First(v => v.Site!=video.Site);
                        Deny(a => session.UseFor(video,other,a),label + " redirected off site");
                        Allow(expected, a => session.UseFor(video,video,a),label + " uses selected profile");
                        Deny(a => session.UseFor(video,video,a),label + " replay");
                    }
                }
                CheckRegularPlaylist(profile,expected);
                LoginSession.CleanStale();
                Check(created.All(dir => Directory.GetFileSystemEntries(dir).Length==1 &&
                    File.ReadAllText(Path.Combine(dir,marker))=="synthetic "+Path.GetFileName(dir)),
                    browser + " cleanup leaves regular profiles untouched");
                using (var session = new LoginSession(videos[0],profile))
                {
                    session.MarkTabOpenedForTest();
                    session.Approve();
                    File.Delete(Path.Combine(path,marker));
                    Check(!profile.Available && BrowserProfile.Find(browser).Single().Name==first, "missing preference marker");
                    Deny(a => session.UseFor(videos[0],videos[0],a),browser + " cannot substitute another available profile");
                }
            }
            finally
            {
                foreach (var dir in created)
                {
                    File.Delete(Path.Combine(dir,marker));
                    Directory.Delete(dir,false);
                }
            }
        }

        static void ChannelPreview()
        {
            var link = CollectionLink.Parse(Root + "@Sample");
            var other = CollectionLink.Parse(Root + "@Sample2");
            var session = new LoginSession(link);
            var first = SocialLink.Parse(Watch + "clip0000001");
            var second = SocialLink.Parse(Watch + "clip0000002");
            var third = SocialLink.Parse(Watch + "clip0000003");
            var index = new BatchIndex(link, session);
            var separate = new BatchIndex(link, session);
            using (session)
            {
                Deny(a => session.UseForPreview(index,link.Url,a), "unapproved preview");
                Approve(session);
                Deny(a => session.UseForPreview(index,other.Url,a), "different channel address");
                Deny(a => session.UseForPreview(new BatchIndex(other,session),other.Url,a), "different collection");
                Deny(a => session.UseForPreview(index,Uploads,a), "uploads before primary preview");
                Deny(a => session.UseFor(first,first,a), "batch approval used for single conversion");
                using (File.Create(Path.Combine(session.TestFolder,"parent.lock")))
                    Deny(a => session.UseForPreview(index,link.Url,a), "profile in use");
                Allow(session, a => session.UseForPreview(index,link.Url,a), "one channel preview");
                Deny(a => session.UseForPreview(index,link.Url,a), "repeated preview");
                index.Add(Private);
                Check(index.UploadsUrl == Uploads, "resolve uploads from channel metadata");
                Deny(a => session.UseForPreview(index,Uploads + "x",a), "unrelated uploads");
                separate.Add(Private);
                Deny(a => session.UseForPreview(separate,Uploads,a), "uploads for a replacement preview");
                Allow(session, a => session.UseForPreview(index,index.UploadsUrl,a), "same channel uploads");
                Deny(a => session.UseForPreview(index,Uploads,a), "second uploads request");
                index.Add(Private);
                index.Add(Unlisted);
                index.Add(LoginRequired);
                index.Add(@"{""id"":""clip0000004"",""title"":""[Deleted video]""}");
                index.Add(@"{""id"":""clip0000005"",""title"":""Scheduled"",""live_status"":""is_upcoming""}");
                index.Add(@"{""id"":""clip0000006"",""title"":""Premium"",""availability"":""premium_only""}");
                index.Add(@"{""id"":""clip0000007"",""title"":""[Unavailable video]""}");
                Check(index.Items.Count == 7 && index.Duplicates == 1, "deduplicate tabs and uploads");
                Check(index.Items.Take(3).All(i => i.Eligible && i.Selected), "private, unlisted and authenticated recordings");
                Check(index.Items.Skip(3).All(i => !i.Eligible && !i.Selected), "deleted, upcoming, premium and unavailable skipped");
                Check(index.Items[0].Title == "Rehearsal" && index.Items[0].Url == first.Url, "private title and canonical link");
                Deny(a => session.UseForBatchItem(first,a), "download before selection");
                Refuses(() => session.SealPreview(separate), "sealing different preview");
                session.SealPreview(index);
                index.Items[1].Selected = false;
                var selected = index.Items.Where(i => i.Selected).ToArray();
                Refuses(() => session.SelectItems(separate,separate.Items.ToArray()), "selecting from another preview");
                Refuses(() => session.SelectItems(index,separate.Items.ToArray()), "another preview's row with the same URL");
                Refuses(() => session.SelectItems(index,new[] {selected[0],selected[0]}), "selecting one URL twice");
                Refuses(() => session.SelectItems(index,new[] {index.Items[3]}), "selecting an unavailable item");
                Refuses(() => session.SelectItems(index,new[] {index.Items[1]}), "selecting an unchecked item");
                // Another previewed URL must not become authorized by replacing a checked row.
                selected[0].Url = second.Url;
                Refuses(() => session.SelectItems(index,selected), "changed URL points to an unchecked preview member");
                selected[0].Url = first.Url;
                session.SelectItems(index,selected);
                Deny(a => session.UseForBatchItem(second,a), "unchecked URL");
                Deny(a => session.UseForBatchItem(SocialLink.Parse(Watch + "clip0000099"),a), "URL outside preview");
                Deny(a => session.UseForBatchItem(SocialLink.Parse("https://vimeo.com/123456"),a), "different service");
                Allow(session, a => session.UseForBatchItem(first,a), "private recording");
                Deny(a => session.UseForBatchItem(first,a), "same recording twice");
                Allow(session, a => session.UseForBatchItem(third,a), "second selected recording");
                Refuses(() => session.SelectItems(index,selected), "restarting a completed batch");
            }
            Check(!Directory.Exists(session.TestFolder) && !session.CleanupPending, "remove completed batch profile");
            Deny(a => session.UseForPreview(index,link.Url,a), "preview with disposed session");
        }

        static void StudioChannel(CollectionLink link)
        {
            using (var session = new LoginSession(link))
            {
                Approve(session);
                var index = new BatchIndex(link,session);
                Allow(session, a => session.UseForPreview(index,link.Url,a), "canonical channel preview");
                Check(index.UploadsUrl == Uploads, "derive uploads even with zero public rows");
                Allow(session, a => session.UseForPreview(index,index.UploadsUrl,a), "private-only channel lookup");
                index.Add(Private);
                index.Add(@"{""id"":""clip0000008"",""title"":""[Private video]""}");
                Check(index.Items[1].Eligible && index.Items[1].Title == "YouTube clip0000008", "signed-in private placeholder can resolve its title");
                session.SealPreview(index);
                session.SelectItems(index,index.Items.ToArray());
                Allow(session, a => session.UseForBatchItem(SocialLink.Parse(index.Items[0].Url),a), "private-only channel selection");
            }
        }

        static void PlaylistPreview(CollectionLink link)
        {
            var first = SocialLink.Parse(Watch + "clip0000001");
            var second = SocialLink.Parse(Watch + "clip0000002");
            var session = new LoginSession(link);
            using (session)
            {
                Approve(session);
                var index = new BatchIndex(link,session);
                Allow(session, a => session.UseForPreview(index,Playlist,a), "playlist preview");
                index.Add(Private);
                index.Add(Unlisted);
                Check(String.IsNullOrEmpty(index.UploadsUrl), "no channel expansion for explicit playlist");
                Deny(a => session.UseForPreview(index,Uploads,a), "playlist expansion");
                session.SealPreview(index);
                session.SelectItems(index,index.Items.ToArray());
                Allow(session, a => session.UseForBatchItem(second,a), "unlisted recording");
            }
            Deny(a => session.UseForBatchItem(first,a), "unconsumed selection after cancel");
            Check(!Directory.Exists(session.TestFolder), "remove canceled batch profile");
            using (var single = new LoginSession(first))
            {
                Approve(single);
                Deny(a => single.UseForPreview(new BatchIndex(link),link.Url,a), "single sign-in cannot preview a collection");
                Deny(a => single.UseForBatchItem(first,a), "single sign-in cannot grant a batch download");
                Allow(single, a => single.UseFor(first,first,a), "single approval still valid for original video");
            }
        }

        static void SignedInQueue(CollectionLink link)
        {
            var session = new LoginSession(link);
            var index = new BatchIndex(link,session);
            using (session)
            using (var stop = new CancellationTokenSource())
            {
                Approve(session);
                Allow(session, a => session.UseForPreview(index,link.Url,a), "queue preview");
                index.Add(Private);
                index.Add(Unlisted);
                index.Add(LoginRequired);
                index.Add(@"{""id"":""clip0000004"",""title"":""Pending"",""availability"":""private""}");
                session.SealPreview(index);
                index.Items[1].Selected = false;
                var selected = index.Items.Where(i => i.Selected).ToArray();
                Check(selected.Length == 3, "checked playlist entries");

                var fetched = new List<string>();
                BatchRun.Fetch fetch = (entry,store,key,request,original,notify) => {
                    Check(request.Online && request.Login == session && request.Source == entry.Url,
                        "selected request uses the approved profile and URL");
                    var video = SocialLink.Parse(request.Source);
                    Allow(session, a => request.Login.UseForBatchItem(video,a), "queue authorizes selected video once");
                    Deny(a => request.Login.UseForBatchItem(video,a), "queue cannot replay a video");
                    fetched.Add(request.Source);
                    if (fetched.Count == 2) {
                        stop.Cancel();
                        stop.Token.ThrowIfCancellationRequested();
                    }
                    return entry.Id;
                };
                var result = BatchRun.Run(index,selected,session.TestFolder,BatchFormat.Video,"",stop.Token,
                    (entry,n,state,detail,progress) => entry.Set(state,detail),fetch);
                Check(fetched.SequenceEqual(new[] { Watch + "clip0000001", Watch + "clip0000003" }),
                    "queue skips unchecked and canceled titles");
                Check(result.Stopped && result.Saved == 1 && result.Failed == 0 &&
                    selected[0].Status == "Saved" && selected[1].Status == "Stopped" && selected[2].Status == "Ready",
                    "cancel preserves the completed item and stops the queue");
                Refuses(() => session.SelectItems(index,selected), "canceled batch cannot restart with the same session");
            }
            Deny(a => session.UseForBatchItem(SocialLink.Parse(index.Items[3].Url),a), "pending item after disposal");
            Check(!Directory.Exists(session.TestFolder) && !session.CleanupPending, "remove canceled queue profile");
        }

        static void CheckSingleVideoBoundary()
        {
            var link = SocialLink.Parse(Watch + "clip0000009");
            var session = new LoginSession(link);
            using (session)
            {
                Approve(session);
                var request = new Request { Online = true, Source = link.Url, Login = session, Folder = session.TestFolder };
                // Use an empty test directory for tools. A batch must reject even an
                // approved login for the exact same video before checking executables.
                var conversion = new Conversion(request, CancellationToken.None, delegate {}, session.TestFolder);
                using (var store = new BatchStore(session.TestFolder))
                {
                    try {
                        conversion.Run(store, "unused", false, "Public");
                        throw new Exception("Batch accepted a single-video sign-in.");
                    }
                    catch (InvalidOperationException ex) {
                        Check(ex.Message.IndexOf("sign-in", StringComparison.OrdinalIgnoreCase) >= 0,
                            "batch rejects single-video sign-in before checking tools");
                    }
                }
                Allow(session, a => session.UseFor(link,link,a), "single conversion retains its approval");
            }
            Check(!Directory.Exists(session.TestFolder) && !session.CleanupPending, "temporary profile removed");
        }

        static int Main()
        {
            var videos = new[] {
                CheckProvider("YouTube", Root + "signin", "https://youtu.be/clip0000001"),
                CheckProvider("Facebook", "https://www.facebook.com/login/", "https://m.facebook.com/reel/123456789/",
                    "https://www.facebook.com/share/r/abc123/"),
                CheckProvider("Instagram", "https://www.instagram.com/accounts/login/", "https://www.instagram.com/reel/clip0000001/",
                    "https://www.instagram.com/share/reel/abc123/"),
                CheckProvider("TikTok", "https://www.tiktok.com/login", "https://www.tiktok.com/@sample/video/7312345678901234567",
                    "https://vm.tiktok.com/ZM123Abcd/"),
                CheckProvider("X", "https://x.com/i/flow/login", "https://twitter.com/sample/status/1812345678901234567"),
                CheckProvider("Vimeo", "https://vimeo.com/log_in", "https://vimeo.com/123456789/abcdef1234")
            };
            CheckRegularBrowser(SignInBrowser.Firefox,@"Mozilla\Firefox\Profiles",videos);
            CheckRegularBrowser(SignInBrowser.Brave,@"BraveSoftware\Brave-Browser\User Data",videos);
            CheckRegularBrowser(SignInBrowser.Chrome,@"Google\Chrome\User Data",videos);
            string studio = "https://studio.youtube.com/channel/" + Channel + "/videos/upload";
            var channel = CollectionLink.Parse(studio);
            Check(channel != null && channel.Kind == "Channel" && channel.Url == Root + "channel/" + Channel, "Studio content link");
            Check(CollectionLink.Parse(studio.Replace("youtube.com","youtube.com.example.org")) == null, "lookalike Studio domain");
            Check(CollectionLink.Parse(studio.Replace(Channel,"UCshort")) == null, "malformed channel ID");
            var playlist = CollectionLink.Parse(Watch + "clip0000001&list=PL0123456789abcdefghijkl");
            Check(playlist != null && playlist.Url == Playlist && playlist.Kind == "Playlist", "playlist context from watch link");
            CheckArguments(channel);
            CheckArguments(playlist);
            CheckArguments(CollectionLink.Parse("https://vimeo.com/channels/staffpicks"));
            CheckArguments(CollectionLink.Parse("https://vimeo.com/showcase/1234567"));
            CheckArguments(CollectionLink.Parse("https://www.tiktok.com/@sample.test"));
            CheckArguments(CollectionLink.Parse("https://www.tiktok.com/@sample.test/collection/Recordings-1234567890"));
            CheckEntries(channel);
            CheckEntries(playlist);
            CheckSingleVideoBoundary();
            ChannelPreview();
            StudioChannel(channel);
            PlaylistPreview(playlist);
            SignedInQueue(playlist);
            Console.WriteLine("Video and batch access checks passed " + checks);
            return 0;
        }
    }
}
#endif
