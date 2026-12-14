using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Cutroom
{
    internal enum BatchFormat { Video, MP4, Audio, MP3 }

    internal sealed class BatchItem : INotifyPropertyChanged
    {
        public string Url, Id;
        public string Title { get; set; }
        public string Length { get; set; }
        public int Number { get; set; }
        public bool Eligible { get; set; }
        public string Reason { get; set; }
        public string Access { get; set; }
        bool selected;
        string status, details;
        public bool Selected
        {
            get { return selected; }
            set { bool next = Eligible && value; if (selected==next) return; selected=next; Changed("Selected"); }
        }
        public string Status { get {return status;} }
        public string Details { get {return details;} }
        public void Set(string state, string detail)
        {
            status = state;
            details = detail;
            Changed("Status"); Changed("Details");
        }
        public void Reset() { Set(Eligible ? "Ready" : "Skipped", Reason ?? Title); }
        public event PropertyChangedEventHandler PropertyChanged;
        void Changed(string property)
        {
            var handler = PropertyChanged;
            if (handler != null) handler(this,new PropertyChangedEventArgs(property));
        }
    }

    internal sealed class BatchIndex
    {
        public readonly CollectionLink Link;
        public readonly LoginSession Login;
        public readonly List<BatchItem> Items = new List<BatchItem>();
        readonly HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        public int Duplicates, Unrecognized;
        public bool Partial;
        public string Title { get; private set; }

        string channelId;
        public string UploadsUrl { get { return channelId==null ? null : "https://www.youtube.com/playlist?list=UU"+channelId.Substring(2); } }
        public bool CheckedUploads {get; private set;}
        public BatchIndex(CollectionLink link, LoginSession login=null)
        {
            if (link == null) throw new InvalidOperationException("Paste a channel or playlist address.");
            Link = link;
            Login = login;
            if (link.Url.StartsWith("https://www.youtube.com/channel/",StringComparison.Ordinal))
                NoteChannel(link.Url.Substring(link.Url.LastIndexOf('/')+1));
        }

        void NoteChannel(string id)
        {
            if (Link.Site!="YouTube" || Link.Kind!="Channel" || !Regex.IsMatch(id,@"\AUC[A-Za-z0-9_-]{22}\z")) return;
            if (channelId==null) channelId=id;
            else if (channelId!=id) Partial=true;
        }

        static string Value(Dictionary<string,object> row, string field)
        {
            object obj;
            return row.TryGetValue(field,out obj) && obj != null ? Convert.ToString(obj,CultureInfo.InvariantCulture).Trim() : "";
        }

        static string First(params string[] choices)
        {
            return choices.First(s => !String.IsNullOrWhiteSpace(s) && s != "NA");
        }

        public void Add(string line)
        {
            if (String.IsNullOrWhiteSpace(line)) return;
            Dictionary<string,object> row;
            try { row = json.Deserialize<Dictionary<string,object>>(line); }
            catch (ArgumentException) { Unrecognized++; return; }
            catch (InvalidOperationException) { Unrecognized++; return; }
            if (row == null) { Unrecognized++; return; }
            NoteChannel(Value(row,"playlist_channel_id"));
            string id = Value(row,"id");
            var parsed = SocialLink.Parse(Value(row,"url"));
            // A flat playlist entry is untrusted. Build only known single-item
            // URLs and confirm that the site and item ID agree.
            if (Link.Site == "YouTube")
            {
                if (id == "" && parsed != null && parsed.Site == "YouTube") id = parsed.Url.Substring(parsed.Url.Length-11);
                if (!Regex.IsMatch(id,@"\A[A-Za-z0-9_-]{11}\z") ||
                    (parsed!=null && (parsed.Site!=Link.Site || !parsed.Url.EndsWith("="+id,StringComparison.Ordinal))))
                { Unrecognized++; return; }
                parsed=SocialLink.Parse("https://www.youtube.com/watch?v=" + id);
            }
            else
            {
                if (id == "" && parsed != null)
                {
                    var path = new Uri(parsed.Url).AbsolutePath.TrimEnd('/');
                    id = path.Substring(path.LastIndexOf('/')+1);
                }
                if (!Regex.IsMatch(id,@"\A[0-9]{1,30}\z")) { Unrecognized++; return; }
                if (parsed == null)
                    parsed = SocialLink.Parse(Link.Site == "Vimeo" ? "https://vimeo.com/" + id : "https://www.tiktok.com/share/video/" + id);
                if (parsed==null || parsed.Site!=Link.Site || parsed.IsShare ||
                    !new Uri(parsed.Url).AbsolutePath.TrimEnd('/').EndsWith("/"+id,StringComparison.Ordinal))
                { Unrecognized++; return; }
            }
            if (parsed == null) { Unrecognized++; return; }
            if (!seen.Add(id)) { Duplicates++; return; }
            var name = Value(row,"playlist_title");
            if (Title == null)
            {
                if (Link.Kind=="Channel" && Link.Site=="YouTube")
                    name = First(Value(row,"playlist_channel"), Value(row,"playlist_uploader"),
                        Regex.Replace(name,@" - (Videos|Shorts|Live|Streams)$",""),Value(row,"channel"),"YouTube channel");
                Title = First(name,Value(row,"playlist_id"),Link.Site + " " + Link.Kind);
            }
            string title = First(Value(row,"title"),Link.Site + " " + id);
            string live = Value(row,"live_status"), access = Value(row,"availability");
            string reason = null;
            if (live=="is_live" || live=="is_upcoming" || live=="post_live") reason = "Live, upcoming or still processing";
            else if (access=="premium_only" || access=="subscriber_only" ||
                Regex.IsMatch(title,@"^\[(?:Deleted|Unavailable) video\]$", RegexOptions.IgnoreCase) ||
                (Login==null && (access=="private" || access=="needs_auth" || title.Equals("[Private video]",StringComparison.OrdinalIgnoreCase))))
                reason = "Unavailable or restricted to an account";
            if (Login!=null && title.Equals("[Private video]",StringComparison.OrdinalIgnoreCase))
            {
                access="private";
                title=Link.Site + " " + id;
            }
            double duration;
            string length = "—";
            if (Double.TryParse(Value(row,"duration"),NumberStyles.Float,CultureInfo.InvariantCulture,out duration)
                && duration>0 && duration<100000000)
            {
                var t = TimeSpan.FromSeconds(Math.Round(duration));
                length = (t.TotalHours >= 1 ? ((int)t.TotalHours).ToString() + ":" + t.Minutes.ToString("00") : t.Minutes.ToString()) + ":" + t.Seconds.ToString("00");
            }
            var item = new BatchItem { Id=id, Url=parsed.Url, Number=Items.Count+1, Title=Regex.Replace(title,@"\s+"," "),
                Access=access=="unlisted" ? "Unlisted" : access=="private" ? "Private" : access=="needs_auth" ? "Account" : "",
                Length=length, Reason=reason, Eligible=reason==null, Selected=reason==null };
            item.Reset();
            Items.Add(item);
        }

        public static BatchIndex Scan(CollectionLink link,string tools,CancellationToken stop,Action<int> progress,LoginSession login=null)
        {
            var index = new BatchIndex(link,login);
            string extraction = link.Site=="YouTube" ? "youtube:tab,youtube:playlist,youtube"
                : link.Site=="Vimeo" ? "vimeo:album,vimeo:channel,vimeo" : "tiktok:collection,tiktok:user,tiktok";
            tools = Path.GetFullPath(tools);
            var common = new[] {
                "--ignore-config","--no-plugin-dirs","--no-cache-dir","--no-remote-components",
                "--use-extractors",extraction,"--yes-playlist","--flat-playlist","--lazy-playlist","--simulate",
                "--encoding","utf-8","--color","never","--socket-timeout","20","--retries","2","--extractor-retries","2",
                "--ffmpeg-location",tools,"--js-runtimes","deno:"+Path.Combine(tools,"deno.exe"),
                "--print","%(.{id,url,title,playlist_title,playlist_channel,playlist_channel_id,playlist_uploader,playlist_id,channel,duration,live_status,availability})j"
            };
            string problem="";
            bool owner=login!=null && link.Site=="YouTube" && link.Kind=="Channel";
            for(int pass=0;pass<(owner?2:1);pass++)
            {
                string address=pass==0?link.Url:index.UploadsUrl;
                if (address==null) {index.Partial=true;break;}
                stop.ThrowIfCancellationRequested();
                var args=new List<string>(common);
                if(login==null) args.Add("--no-cookies-from-browser");
                else login.UseForPreview(index,address,args);
                if (owner && pass==0) args.AddRange(new[]{"--print","playlist:CHANNEL %(channel_id)s"});
                args.Add("--"); args.Add(address);
                int before=index.Items.Count+index.Duplicates;
                int priorDuplicates=index.Duplicates;
                int code=Runner.Run(Path.Combine(tools,"yt-dlp.exe"),args.ToArray(),tools,stop,line=>{
                    if (owner && line.StartsWith("CHANNEL ",StringComparison.Ordinal)) { index.NoteChannel(line.Substring(8).Trim()); return; }
                    int previous=index.Items.Count;
                    index.Add(line);
                    int count=index.Items.Count;
                    if (count!=previous && (count==1 || count%25==0) && progress!=null) progress(count);
                },line=>{
                    if (Regex.IsMatch(line,"incomplete|missing videos|same page|unable to download|^ERROR:|cookies.*no longer valid|not logged in",RegexOptions.IgnoreCase)) index.Partial=true;
                    if (problem.Length<6500) problem+=line+"\n";
                });
                stop.ThrowIfCancellationRequested();
                if(code!=0) index.Partial=true;
                if(pass==1)
                {
                    index.CheckedUploads=code==0 && index.Items.Count+index.Duplicates>before;
                    if (!index.CheckedUploads) index.Partial=true;
                    // Uploads normally overlaps most channel tabs.
                    index.Duplicates=priorDuplicates;
                }
                if (Regex.IsMatch(problem,@"HTTP Error 429|too many requests|rate.limit",RegexOptions.IgnoreCase))
                    throw new InvalidOperationException(link.Site+" asked RipStream to slow down. Try again later.");
            }
            if (index.Items.Count==0)
            {
                if (Regex.IsMatch(problem, "timed out|failed to resolve|network is unreachable",RegexOptions.IgnoreCase))
                    throw new InvalidOperationException("Couldn’t reach " + link.Site + ". Check your connection and try again.");
                throw new InvalidOperationException(login!=null ? "No videos found with this sign-in. Check the account, channel and link, then sign in again." :
                    "No videos found. Check the link or choose Sign in & preview for videos you can access.");
            }
            index.Partial=index.Partial || index.Unrecognized>0;
            if (login!=null) login.SealPreview(index);
            return index;
        }

        public string Folder(string parent)
        {
            string root=Path.GetFullPath(parent);
            string label=MediaNames.SafeTitle(Title);
            int available=175-Path.Combine(root,"x").Length+1;
            if (available<4) throw new PathTooLongException("Choose a shorter save folder.");
            if (label.Length>available) label=MediaNames.SafeTitle(label.Substring(0,available));
            return Path.Combine(root,label);
        }
    }

    internal sealed class BatchSummary
    {
        public int Saved, Existing, Failed;
        public bool Stopped;
        public string Message;
    }

    internal static class BatchRun
    {
        internal delegate void Report(BatchItem entry,int position,string state,string detail,double progress);
        internal delegate string Fetch(BatchItem entry,BatchStore store,string key,Request request,bool original,Action<string,double> notify);

        public static BatchSummary Run(BatchIndex index, BatchItem[] items, string dest, BatchFormat mode, string tools,
            CancellationToken stop,Report report,Fetch testFetch=null)
        {
            var summary = new BatchSummary();
            bool audio = mode == BatchFormat.Audio || mode == BatchFormat.MP3;
            bool original = mode == BatchFormat.Video || mode == BatchFormat.Audio;
            if (items.Length==0) throw new InvalidOperationException("Choose at least one recording.");
            if (index.Login!=null) index.Login.SelectItems(index,items);
            if (dest.Length>175) throw new PathTooLongException();
            var folderInfo = new DirectoryInfo(dest);
            if (folderInfo.Exists && (folderInfo.Attributes & FileAttributes.ReparsePoint)!=0)
                throw new IOException("Choose a destination without a linked collection folder.");
            if (testFetch==null)
                foreach(string name in new[]{"yt-dlp.exe","ffmpeg.exe","ffprobe.exe","deno.exe"})
                    if (!File.Exists(Path.Combine(tools,name))) throw new InvalidOperationException("Missing " + name + ". Keep the tools folder beside RipStream.exe.");
            bool wait=false;
            using (var store = new BatchStore(dest))
            {
                for (int k=0;k<items.Length;k++)
                {
                    var current = items[k];
                    int position=k+1;
                    if (stop.IsCancellationRequested) {summary.Stopped=true;break;}
                    if (!current.Eligible) continue;
                    var key=index.Link.Site+mode.ToString()+":"+current.Id;
                    try
                    {
                        string prior = store.Find(key);
                        if (prior!=null)
                        {
                            summary.Existing++;
                            report(current,position,"On disk",prior,100);
                            continue;
                        }
                        if (wait && testFetch==null && stop.WaitHandle.WaitOne(index.Login==null?1800:5500)) stop.ThrowIfCancellationRequested();
                        wait=true;
                        var request = new Request { Source=current.Url,Folder=dest,Online=true,Mp3=audio,Quality=audio?320:0,Login=index.Login };
                        Action<string,double> notify = (msg,n) => report(current,position,"Working",msg,n);
                        notify("Preparing…",-1);
                        var path = testFetch!=null
                            ? testFetch(current,store,key,request,original,notify)
                            : new Conversion(request,stop,notify,tools).Run(store,key,original,current.Title);
                        summary.Saved++;
                        report(current,position,"Saved",path,100);
                    }
                    catch (OperationCanceledException)
                    {
                        report(current,position,"Stopped","Run the selection again to resume.",-1);
                        summary.Stopped=true;break;
                    }
                    catch (InvalidOperationException ex)
                    {
                        summary.Failed++;
                        report(current,position,"Failed",ex.Message,-1);
                        if (ex.Message.Contains("Check your connection")) {summary.Message=ex.Message;summary.Stopped=true;break;}
                    }
                    catch (IOException ex)
                    {
                        summary.Message=ex.Message;
                        report(current,position,"Stopped",ex.Message,-1);
                        summary.Stopped=true;break;
                    }
                }
            }
            return summary;
        }
    }
}

