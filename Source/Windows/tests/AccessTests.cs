#if CUTROOM_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Cutroom
{
    // Synthetic entries and an empty marker in each disposable test profile.
    // No Firefox process, site requests, user profiles or real sign-ins.
    internal static class AccessTests
    {
        const string Root = "https://www.youtube.com/";
        const string Channel = "UC0123456789abcdefghijkl";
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
            var args = BatchIndex.PreviewArguments(link, AppDomain.CurrentDomain.BaseDirectory);
            Check(args.Contains("--ignore-config"), "ignore user configuration for " + link.Site);
            Check(args.Contains("--simulate"), "preview only for " + link.Site);
            Check(args.Contains("--no-cookies-from-browser"), "browser cookies disabled for " + link.Site);
            Check(!args.Any(arg => arg.StartsWith("--cookies", StringComparison.Ordinal) ||
                arg.StartsWith("firefox:", StringComparison.OrdinalIgnoreCase)), "no profile supplied for " + link.Site);
            Check(args[args.Length-2] == "--" && args.Last() == link.Url, "canonical preview URL for " + link.Site);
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

        static void CheckSingleVideoBoundary()
        {
            var link = SocialLink.Parse(Watch + "clip0000009");
            var session = new LoginSession(link);
            using (session)
            {
                using (File.Create(Path.Combine(session.TestFolder,"cookies.sqlite"))) { }
                session.ApproveFixture();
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
                        Check(ex.Message.Contains("individual videos"), "batch rejects sign-in before any retrieval");
                    }
                }
                var args = new List<string>();
                session.UseFor(link,link,args);
                Check(args.SequenceEqual(new[] { "--cookies-from-browser", "firefox:" + session.TestFolder }),
                    "single conversion retains its approval");
            }
            Check(!Directory.Exists(session.TestFolder) && !session.CleanupPending, "temporary profile removed");
        }

        static int Main()
        {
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
            CheckArguments(CollectionLink.Parse("https://www.tiktok.com/@sample.test"));
            CheckEntries(channel);
            CheckEntries(playlist);
            CheckSingleVideoBoundary();
            Console.WriteLine("Signed-out batch access checks passed " + checks);
            return 0;
        }
    }
}
#endif
