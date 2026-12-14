#if CUTROOM_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Cutroom
{
    // Synthetic entries and an empty marker in each disposable test profile.
    // No Firefox process, site requests, user profiles or real sign-ins.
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
            var args = new List<string>();
            action(args);
            Check(args.SequenceEqual(new[] { "--cookies-from-browser", "firefox:" + session.TestFolder }), label);
        }

        static void Approve(LoginSession session)
        {
            var testRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-login") + Path.DirectorySeparatorChar;
            Check(session.TestFolder.StartsWith(testRoot, StringComparison.OrdinalIgnoreCase) && !session.IsOpen, "isolated, closed fixture");
            using (File.Open(Path.Combine(session.TestFolder,"cookies.sqlite"), FileMode.CreateNew)) { }
            session.ApproveFixture();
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

        static void StudioChannel()
        {
            string studio = "https://studio.youtube.com/channel/" + Channel + "/videos/upload";
            var link = CollectionLink.Parse(studio);
            Check(link != null && link.Kind == "Channel" && link.Url == Root + "channel/" + Channel, "Studio content link");
            Check(CollectionLink.Parse(studio.Replace("youtube.com","youtube.com.example.org")) == null, "lookalike Studio domain");
            Check(CollectionLink.Parse(studio.Replace(Channel,"UCshort")) == null, "malformed channel ID");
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

        static void PlaylistPreview()
        {
            var link = CollectionLink.Parse(Watch + "clip0000001&list=PL0123456789abcdefghijkl");
            var first = SocialLink.Parse(Watch + "clip0000001");
            var second = SocialLink.Parse(Watch + "clip0000002");
            Check(link != null && link.Url == Playlist && link.Kind == "Playlist", "playlist context from watch link");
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
            var anonymous = new BatchIndex(link);
            anonymous.Add(Private);
            anonymous.Add(Unlisted);
            anonymous.Add(LoginRequired);
            Check(anonymous.Items.Where(i => i.Eligible).Select(i => i.Url).SequenceEqual(new[] { second.Url }), "anonymous restrictions unchanged");
            using (var single = new LoginSession(first))
            {
                Approve(single);
                Deny(a => single.UseForPreview(new BatchIndex(link),link.Url,a), "single sign-in cannot preview a collection");
                Deny(a => single.UseForBatchItem(first,a), "single sign-in cannot grant a batch download");
                Allow(single, a => single.UseFor(first,first,a), "single approval still valid for original video");
            }
        }

        static int Main()
        {
            ChannelPreview();
            StudioChannel();
            PlaylistPreview();
            Console.WriteLine("Signed-in batch access checks passed " + checks);
            return 0;
        }
    }
}
#endif
