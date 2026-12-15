using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace Cutroom
{
    // No network requests or external tools. The fetch delegate writes text
    // fixtures through the same staging and publishing APIs as real downloads.
    internal static class QueueTests
    {
        static int checks, fetches;
        static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
        static readonly string Root = Path.Combine(Home, "queue-" + Guid.NewGuid().ToString("N").Substring(0,8));
        const string Channel = "https://www.youtube.com/@test.channel/videos";
        const string Playlist = "https://www.youtube.com/playlist?list=PL0123456789abcde";
        static readonly BatchRun.Report Report = (entry,position,state,info,n) => entry.Set(state,info);

        static void Check(bool ok, string detail)
        {
            if (!ok) throw new Exception("Batch check failed: " + detail);
            checks++;
        }

        static void Expect<T>(Action test, string detail) where T : Exception
        {
            try { test(); }
            catch (T) { checks++; return; }
            throw new Exception("Missing exception: " + detail);
        }

        static BatchIndex Index(string address)
        {
            return new BatchIndex(CollectionLink.Parse(address));
        }

        static void ReadResults()
        {
            Expect<InvalidOperationException>(() => new BatchIndex(null),"requires a collection");
            var index = Index(Channel);
            index.Add(@"{""id"":""clip0000001"",""url"":""https://youtu.be/clip0000001?si=ignored"",""playlist_title"":""Sample - Videos"",""title"":""A  new\nclip"",""duration"":125.1}");
            index.Add(@"{""id"":""clip0000002"",""url"":""https://www.youtube.com/shorts/clip0000002"",""title"":""Short"",""playlist_title"":""Sample - Shorts"",""duration"":9}");
            index.Add(@"{""id"":""clip0000003"",""url"":""https://www.youtube.com/live/clip0000003"",""live_status"":""was_live"",""playlist_title"":""Sample - Live"",""title"":""Archive"",""duration"":90061.2}");
            index.Add(@"{""id"":""clip0000002"",""title"":""Duplicate""}");
            index.Add(@"{""url"":""https://youtu.be/clip0000004"",""duration"":null,""title"":""NA""}");
            Check(index.Link.Url=="https://www.youtube.com/@test.channel","all tabs from one channel root");
            Check(index.Title=="Sample","tab suffix removed");
            Check(index.Items.Count==4 && index.Duplicates==1,"cross-tab deduplication");
            Check(index.Items[1].Title=="Short" && index.Items[0].Title=="A new clip","stable titles");
            Check(index.Items[3].Id=="clip0000004" && index.Items[3].Title=="YouTube clip0000004","fallback ID and title");
            Check(index.Items.Select(x=>x.Length).SequenceEqual(new[]{"2:05","0:09","25:01:01","—"}),"duration formatting");
            Check(index.Items.All(x=>x.Eligible && x.Selected && x.Status=="Ready"),"finished videos selected");
            Check(index.Items.All(x=>x.Url=="https://www.youtube.com/watch?v="+x.Id),"canonical video links");
            Check(index.Items.Select(x=>x.Number).SequenceEqual(new[]{1,2,3,4}),"continuous numbering");
            index.Add(@"{""id"":""clip0000005"",""url"":""https://youtu.be/clip0000006""}");
            index.Add(@"{""id"":""clip0000007"",""url"":""https://vimeo.com/1234""}");
            index.Add(@"{""id"":""bad""}");
            index.Add("not json");
            index.Add("null");
            index.Add("  ");
            Check(index.Unrecognized==5 && index.Items.Count==4,"invalid records and mismatches");

            var playlist=Index(Playlist);
            playlist.Add(@"{""id"":""clip0000008"",""playlist_title"":""Title: 2026 - Videos"",""playlist_channel"":""Do not use"",""title"":""Public"",""availability"":""public""}");
            Check(playlist.Title=="Title: 2026 - Videos","preserve playlist name, even with a tab-like suffix");
            int id=10;
            foreach (var tag in new[]{"is_live","is_upcoming","post_live"})
                playlist.Add("{\"id\":\"clip00000"+(id++)+"\",\"live_status\":\""+tag+"\"}");
            foreach (var access in new[]{"private","premium_only","subscriber_only","needs_auth"})
                playlist.Add("{\"id\":\"clip00000"+(id++)+"\",\"availability\":\""+access+"\"}");
            foreach (var mark in new[]{"Private","Deleted","Unavailable"})
                playlist.Add("{\"id\":\"clip00000"+(id++)+"\",\"title\":\"["+mark+" video]\"}");
            Check(playlist.Items.Count==11 && playlist.Items.Count(x=>x.Selected)==1,"live and restricted items listed but skipped");
            foreach (var item in playlist.Items.Skip(1)) item.Selected=true;
            Check(playlist.Items.Skip(1).All(x=>!x.Eligible && !x.Selected && x.Status=="Skipped" && !String.IsNullOrEmpty(x.Reason)),"unavailable cannot be selected");
            var pick=playlist.Items[0];
            var changes=new List<string>();
            pick.PropertyChanged += (s,e)=>changes.Add(e.PropertyName);
            pick.Selected=false;
            pick.Selected=false;
            pick.Set("Working","test");
            pick.Reset();
            Check(!pick.Selected && pick.Status=="Ready" && pick.Details==pick.Title,"reset preserves choice");
            Check(changes.Count(x=>x=="Selected")==1 && changes.Contains("Details") && changes.Contains("Status"),"UI notifications");

            var v=Index("https://vimeo.com/showcase/2632481");
            v.Add(@"{""id"":12345,""url"":""https://vimeo.com/12345/abcdef0123"",""playlist_id"":""2632481""}");
            v.Add(@"{""id"":""12346""}");
            v.Add(@"{""id"":""12347"",""url"":""https://vimeo.com/12348""}");
            Check(v.Title=="2632481" && v.Items.Count==2 && v.Unrecognized==1,"Vimeo IDs and collection name");
            Check(v.Items[0].Url=="https://player.vimeo.com/video/12345?h=abcdef0123","Vimeo supplied hash preserved");
            Check(v.Items[1].Url=="https://player.vimeo.com/video/12346","rebuild Vimeo link");
            var t=Index("https://www.tiktok.com/@test.user/collection/favorites-7300000000000000001");
            t.Add(@"{""url"":""https://www.tiktok.com/@test.user/video/7312345678901234567?share_id=abc"",""title"":""Sample""}");
            t.Add(@"{""id"":""7312345678901234568""}");
            t.Add(@"{""id"":""7312345678901234569"",""url"":""https://vimeo.com/7312345678901234569""}");
            Check(t.Items.Count==2 && t.Unrecognized==1,"TikTok entries");
            Check(t.Items[0].Id=="7312345678901234567" && t.Items[0].Url.EndsWith("/video/7312345678901234567"),"extract TikTok ID");
            Check(t.Items[1].Url=="https://www.tiktok.com/share/video/7312345678901234568","rebuild TikTok link");
        }

        static void PathRules()
        {
            var index=Index(Channel);
            index.Add(@"{""id"":""clip0000001"",""playlist_channel"":""../A: B\\C<>?"",""playlist_uploader"":""Other""}");
            Check(index.Folder(Root)==Path.Combine(Root,"A B C"),"clean collection folder, no traversal");
            var reserve=Index(Playlist);
            reserve.Add(@"{""id"":""clip0000001"",""playlist_title"":""NUL""}");
            Check(reserve.Folder(Root)==Path.Combine(Root,"_NUL"),"reserved device name");
            var parent="C:\\"+new string('p',167);
            Check(index.Folder(parent).Length<=175 && Path.GetDirectoryName(index.Folder(parent))==parent,"long folder cap");
            Expect<PathTooLongException>(()=>index.Folder(parent+"ab"),"insufficient space for a folder name");
            Expect<PathTooLongException>(()=>BatchRun.Run(index,index.Items.ToArray(),parent+"abcdef",BatchFormat.Video,"",CancellationToken.None,Report,Save),"too-long destination rejected");
        }

        static string Save(BatchItem entry,BatchStore store,string key,Request request,bool original,Action<string,double> notify)
        {
            fetches++;
            Check(request.Online && request.Source==entry.Url && request.Login==null,"signed-out request for selected link");
            Check(request.Quality==(request.Mp3 ? 320 : 0) && request.Start==0 && !request.End.HasValue,"uncapped full-length request");
            notify("test transfer",50);
            string ext = request.Mp3 ? (original ? ".opus" : ".mp3") : (original ? ".mkv" : ".mp4");
            string staging=Path.Combine(request.Folder,"fixture-"+Guid.NewGuid().ToString("N").Substring(0,8));
            Directory.CreateDirectory(staging);
            string path=Path.Combine(staging,"ready"+ext);
            File.WriteAllText(path,entry.Id);
            string result=store.Publish(key,path,entry.Title);
            Directory.Delete(staging,false);
            return result;
        }

        static void Queue()
        {
            var index=Index(Playlist);
            foreach (string id in new[]{"clip0000001","clip0000002","clip0000003","clip0000004"})
                index.Add("{\"id\":\""+id+"\",\"title\":\"My: clip?\",\"playlist_title\":\"Queue\"}");
            index.Add(@"{""id"":""clip0000005"",""availability"":""private""}");
            index.Items[3].Selected=false;
            var chosen=index.Items.Where(x=>x.Selected).ToArray();
            var dest=index.Folder(Root);
            Expect<InvalidOperationException>(()=>BatchRun.Run(index,new BatchItem[0],dest,BatchFormat.Video,"",CancellationToken.None,Report,Save),"empty selection");
            Check(chosen.Length==3,"selected subset");
            using(var cancel=new CancellationTokenSource())
            {
                var early=BatchRun.Run(index,chosen,dest,BatchFormat.Video,"",cancel.Token,Report,(entry,store,key,req,copy,notify)=>{
                    if (entry==chosen[1]) {cancel.Cancel();cancel.Token.ThrowIfCancellationRequested();}
                    return Save(entry,store,key,req,copy,notify);
                });
                Check(early.Stopped && early.Saved==1 && early.Failed==0 && chosen[1].Status=="Stopped","interrupted on second item");
                Check(chosen[0].Status=="Saved" && File.Exists(chosen[0].Details) && chosen[2].Status=="Ready","finished and pending rows preserved");
                var stopped=BatchRun.Run(index,chosen,dest,BatchFormat.Video,"",cancel.Token,Report,Save);
                Check(stopped.Stopped && stopped.Saved==0 && fetches==1,"already canceled");
            }
            var retry=BatchRun.Run(index,chosen,dest,BatchFormat.Video,"",CancellationToken.None,Report,(entry,store,key,req,copy,notify)=>{
                if (entry==chosen[1]) throw new InvalidOperationException("Unavailable test video");
                return Save(entry,store,key,req,copy,notify);
            });
            Check(!retry.Stopped && retry.Existing==1 && retry.Failed==1 && retry.Saved==1,"resume continues past unavailable video");
            Check(chosen[0].Status=="Already saved" && chosen[1].Status=="Failed" && chosen[2].Status=="Saved","row statuses");
            var finish=BatchRun.Run(index,chosen,dest,BatchFormat.Video,"",CancellationToken.None,Report,Save);
            Check(finish.Saved==1 && finish.Existing==2 && fetches==3,"resume only unfinished items");
            Check(File.ReadAllText(Path.Combine(dest,"My clip.mkv"))==chosen[0].Id &&
                File.ReadAllText(Path.Combine(dest,"My clip (2).mkv"))==chosen[2].Id &&
                File.ReadAllText(Path.Combine(dest,"My clip (3).mkv"))==chosen[1].Id,"same-title files numbered and intact");
            Check(index.Items[3].Status=="Ready" && index.Items[4].Status=="Skipped","unchecked and blocked entries untouched");
            foreach (BatchFormat format in new[]{BatchFormat.MP4,BatchFormat.Audio,BatchFormat.MP3})
            {
                var more=BatchRun.Run(index,chosen,dest,format,"",CancellationToken.None,Report,Save);
                Check(more.Saved==3 && more.Existing==0,"new output mode "+format);
                string extension=format==BatchFormat.MP4 ? ".mp4" : format==BatchFormat.Audio ? ".opus" : ".mp3";
                Check(chosen.All(x=>x.Details.EndsWith(extension) && File.ReadAllText(x.Details)==x.Id),"correct format "+format);
                var again=BatchRun.Run(index,chosen,dest,format,"",CancellationToken.None,Report,Save);
                Check(again.Existing==3 && again.Saved==0,"no repeat "+format);
            }
            Check(fetches==12,"one completed download per ID and mode");
            index.Items[3].Selected=true;
            var all=BatchRun.Run(index,index.Items.ToArray(),dest,BatchFormat.Video,"",CancellationToken.None,Report,Save);
            Check(all.Existing==3 && all.Saved==1 && fetches==13 && index.Items[4].Status=="Skipped","ineligible item filtered by runner");
            string errors=Path.Combine(Root,"stops");
            var offline=BatchRun.Run(index,chosen,errors,BatchFormat.Video,"",CancellationToken.None,Report,
                (entry,store,key,req,copy,notify)=>{throw new InvalidOperationException("Check your connection");});
            Check(offline.Stopped && offline.Failed==1 && offline.Message=="Check your connection","connection failure stops batch");
            var full=BatchRun.Run(index,chosen,errors,BatchFormat.Video,"",CancellationToken.None,Report,
                (entry,store,key,req,copy,notify)=>{throw new IOException("Disk full");});
            Check(full.Stopped && full.Saved==0 && full.Message=="Disk full","write failure stops batch");
        }

        static int Main()
        {
            Thread.CurrentThread.CurrentCulture=new CultureInfo("de-DE");
            Directory.CreateDirectory(Root);
            ReadResults();
            PathRules();
            Queue();
            Console.WriteLine("Offline queue checks passed " + checks);
            return 0;
        }
    }
}
