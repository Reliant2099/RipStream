using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Cutroom
{
    internal enum BatchFormat { Video, MP4, Audio, MP3 }

    internal sealed class ReviewExport
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string LocalPath { get; set; }
        public string TrackTitle { get; set; }
        public string Artist { get; set; }
        public int Number { get; set; }
        // Force the demuxer from the chosen extension. A renamed playlist cannot
        // make the probe or encoder open other files as part of a local export.
        static readonly Dictionary<string,string> Formats = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase) {
            {".wav","wav"}, {".mp3","mp3"}, {".flac","flac"}, {".aac","aac"}, {".m4a","mov"},
            {".mp4","mov"}, {".m4v","mov"}, {".mov","mov"}, {".3gp","mov"}, {".mkv","matroska"},
            {".webm","matroska"}, {".mka","matroska"}, {".ogg","ogg"}, {".opus","ogg"},
            {".aif","aiff"}, {".aiff","aiff"}, {".avi","avi"}, {".mts","mpegts"}, {".m2ts","mpegts"},
            {".ts","mpegts"}, {".wmv","asf"}, {".wma","asf"}, {".flv","flv"}, {".mpg","mpeg"}, {".mpeg","mpeg"}
        };
        public static string FileFilter { get { return "Local video and audio|" + String.Join(";", Formats.Keys.Select(ext => "*" + ext)); } }
        internal static string Demuxer(string path) { return Formats[Path.GetExtension(path)]; }

        // WIN32_FIND_DATAW exposes the tag that distinguishes a junction or
        // symlink from an ordinary hydrated folder managed by OneDrive.
        [StructLayout(LayoutKind.Explicit, Size=592)]
        struct FindData {
            [FieldOffset(0)] public FileAttributes Attributes;
            [FieldOffset(36)] public uint ReparseTag;
        }
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern IntPtr FindFirstFile(string pattern,out FindData data);
        [DllImport("kernel32.dll")]
        static extern bool FindClose(IntPtr handle);

        static string LocalPathName(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || !Regex.IsMatch(path,@"\A[A-Za-z]:[\\/]") ||
                path.IndexOf(':',2)>=0 || path.IndexOfAny(new[]{'*','?'})>=0)
                throw new InvalidOperationException("Choose a path on a local drive.");
            string full=Path.GetFullPath(path);
            string prefix=Path.GetPathRoot(full);
            var type = new DriveInfo(prefix).DriveType;
            if (type!=DriveType.Fixed && type!=DriveType.Removable && type!=DriveType.CDRom && type!=DriveType.Ram)
                throw new InvalidOperationException("Choose a path on a local drive.");
            foreach (var part in full.Substring(prefix.Length).Split(new[]{'\\','/'},StringSplitOptions.RemoveEmptyEntries))
            {
                prefix=Path.Combine(prefix,part);
                FindData data;
                var handle=FindFirstFile(prefix,out data);
                if (handle==new IntPtr(-1))
                {
                    int error=Marshal.GetLastWin32Error();
                    if (error==2 || error==3) break; // An output folder may be new.
                    throw new InvalidOperationException("Cannot access the selected path.");
                }
                FindClose(handle);
                if ((data.Attributes & FileAttributes.ReparsePoint)!=0 && (data.ReparseTag & 0x20000000)!=0)
                    throw new InvalidOperationException("Choose a local path without a symbolic link or junction.");
                if ((data.Attributes & FileAttributes.Directory)==0 &&
                    ((int)data.Attributes & (0x40000 | 0x400000 | (int)FileAttributes.Offline))!=0)
                    throw new InvalidOperationException("Choose a media file that is already available offline.");
            }
            return full;
        }
        internal static string CheckFolder(string path) { return LocalPathName(path); }
        public static string CheckFile(string path)
        {
            var full=LocalPathName(path);
            if (!Formats.ContainsKey(Path.GetExtension(full)) || !File.Exists(full))
                throw new InvalidOperationException("Choose an available local audio or video file.");
            return full;
        }
        // Keep the chosen version stable between the journal lookup and publication.
        internal static FileStream OpenInput(string path)
        {
            try { return File.Open(CheckFile(path),FileMode.Open,FileAccess.Read,FileShare.Read); }
            catch(IOException) { throw new InvalidOperationException("Cannot read the selected file. Check that it is still available and try again."); }
            catch(UnauthorizedAccessException) { throw new InvalidOperationException("Cannot read the selected file. Choose a file you can open."); }
        }
        internal static string JournalKey(BatchItem row,FileStream input)
        {
            var file = new FileInfo(input.Name);
            var identity = String.Join("\0",row.Id,row.Title,row.TrackTitle,row.Artist,
                row.Number.ToString(CultureInfo.InvariantCulture),file.FullName.ToUpperInvariant(),
                file.Length.ToString(CultureInfo.InvariantCulture),file.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture));
            using (var hash = SHA256.Create())
                return "ReviewMP3:" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-","");
        }
    }

    internal sealed class BatchItem : INotifyPropertyChanged
    {
        public string Url, Id, LocalPath, TrackTitle, Artist;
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
        public void Reset() { Set(Eligible ? "Ready" : "Skipped", Reason ?? LocalPath ?? Title); }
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

        public bool Local { get { return Link==null; } }
        private BatchIndex() { Title="Reviewed tracks"; }
        public static BatchIndex FromLocal(ReviewExport[] exports)
        {
            if (exports==null || exports.Length==0) throw new InvalidOperationException("Choose a file for an accepted track first.");
            var index = new BatchIndex();
            foreach (var export in exports)
            {
                if (export==null || String.IsNullOrWhiteSpace(export.Id) || String.IsNullOrWhiteSpace(export.Title))
                    throw new InvalidOperationException("The review entry is missing its identifier or title.");
                var item = new BatchItem { Id=export.Id, Number=export.Number, Title=export.Title, TrackTitle=export.TrackTitle, Artist=export.Artist };
                try {
                    item.LocalPath=ReviewExport.CheckFile(export.LocalPath);
                    item.Eligible=true;
                    item.Selected=true;
                }
                catch(InvalidOperationException ex) { item.Reason=ex.Message; }
                item.Reset();
                index.Items.Add(item);
            }
            return index;
        }
        string channelId;
        public string UploadsUrl { get { return String.IsNullOrEmpty(channelId) ? null : "https://www.youtube.com/playlist?list=UU"+channelId.Substring(2); } }
        bool CheckUploads { get { return Login!=null && Link.Site=="YouTube" && Link.Kind=="Channel"; } }
        public BatchIndex(CollectionLink link) : this(link,null) {}
        public BatchIndex(CollectionLink link, LoginSession login)
        {
            if (link == null) throw new InvalidOperationException("Paste a channel or playlist address.");
            Link = link;
            Login = login;
            if (link.Url.StartsWith("https://www.youtube.com/channel/",StringComparison.Ordinal))
                NoteChannel(link.Url.Substring(link.Url.LastIndexOf('/')+1));
        }

        void NoteChannel(string id)
        {
            if (!CheckUploads || !Regex.IsMatch(id,@"\AUC[A-Za-z0-9_-]{22}\z")) return;
            if (channelId==null) channelId=id;
            else if (channelId!=id) { channelId=""; Partial=true; }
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
            if (CheckUploads) NoteChannel(Value(row,"playlist_channel_id"));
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

        internal string[] PreviewArguments(string tools, string address)
        {
            string extraction = Link.Site=="YouTube" ? "youtube:tab,youtube:playlist,youtube"
                : Link.Site=="Vimeo" ? "vimeo:album,vimeo:channel,vimeo" : "tiktok:collection,tiktok:user,tiktok";
            var args = new List<string> {
                "--ignore-config","--no-plugin-dirs","--no-cache-dir","--no-remote-components",
                "--use-extractors",extraction,"--yes-playlist","--flat-playlist","--lazy-playlist","--simulate",
                "--encoding","utf-8","--color","never","--socket-timeout","20","--retries","2","--extractor-retries","2",
                "--ffmpeg-location",tools,"--js-runtimes","deno:"+Path.Combine(tools,"deno.exe"),
                "--print","%(.{id,url,title,playlist_title,playlist_channel,playlist_channel_id,playlist_uploader,playlist_id,channel,duration,live_status,availability})j"
            };
            if (Login==null) args.Add("--no-cookies-from-browser");
            else Login.UseForPreview(this,address,args);
            if (CheckUploads && address==Link.Url) args.AddRange(new[]{"--print","playlist:CHANNEL %(channel_id)s"});
            args.Add("--");
            args.Add(address);
            return args.ToArray();
        }

        public static BatchIndex Scan(CollectionLink link,string tools,CancellationToken stop,Action<int> progress,LoginSession login=null)
        {
            var index = new BatchIndex(link,login);
            tools = Path.GetFullPath(tools);
            string problem="";
            string loginError=null;
            for(int pass=0;pass<(index.CheckUploads?2:1);pass++)
            {
                string address=pass==0?link.Url:index.UploadsUrl;
                if (address==null) {index.Partial=true;break;}
                stop.ThrowIfCancellationRequested();
                var args=index.PreviewArguments(tools,address);
                int before=index.Items.Count+index.Duplicates;
                int priorDuplicates=index.Duplicates;
                int code=Runner.Run(Path.Combine(tools,"yt-dlp.exe"),args,tools,stop,line=>{
                    if (index.CheckUploads && line.StartsWith("CHANNEL ",StringComparison.Ordinal)) { index.NoteChannel(line.Substring(8).Trim()); return; }
                    int previous=index.Items.Count;
                    index.Add(line);
                    int count=index.Items.Count;
                    if (count!=previous && (count==1 || count%25==0) && progress!=null) progress(count);
                },line=>{
                    if (Regex.IsMatch(line,"incomplete|missing videos|same page|unable to download|^ERROR:|cookies.*no longer valid|not logged in",RegexOptions.IgnoreCase)) index.Partial=true;
                    if (login!=null && loginError==null) loginError=LoginSession.Failure(line);
                    if (problem.Length<6500) problem+=line+"\n";
                });
                stop.ThrowIfCancellationRequested();
                if (loginError!=null) throw new InvalidOperationException(loginError);
                if(code!=0) index.Partial=true;
                if(pass==1)
                {
                    if (index.Items.Count+index.Duplicates==before) index.Partial=true;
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
                throw new InvalidOperationException(login!=null ? "No videos found. Check your account and the link, then sign in again." :
                    "No videos found. Check the link or choose Sign in & preview.");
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
        public string Message, Playlist;
    }

    internal static class ReviewPlaylist
    {
        // The journal owns the final filenames, including any collision suffixes.
        // Prefix every filename with ./ so a leading # cannot turn into a directive.
        public static string Publish(string folder, BatchStore store, List<string> keys, CancellationToken stop)
        {
            var content = new StringBuilder("#EXTM3U\r\n");
            foreach (string key in keys)
            {
                stop.ThrowIfCancellationRequested();
                string path = store.Find(key);
                if (path == null || !String.Equals(Path.GetExtension(path), ".mp3", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("An exported track changed. Run the selection again.");
                content.Append("./").Append(Path.GetFileName(path)).Append("\r\n");
            }
            byte[] bytes = new UTF8Encoding(false, true).GetBytes(content.ToString());
            string temp = Path.Combine(folder, ".playlist-" + Guid.NewGuid().ToString("N") + ".tmp");
            var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (output)
                {
                    output.Write(bytes, 0, bytes.Length);
                    output.Flush(true);
                }
                for (int number = 1; ; number++)
                {
                    stop.ThrowIfCancellationRequested();
                    string suffix = number == 1 ? "" : " (" + number.ToString(CultureInfo.InvariantCulture) + ")";
                    string name = "Reviewed tracks" + suffix + ".m3u8";
                    string target = Path.Combine(folder, name);
                    if (Directory.Exists(target)) continue;
                    if (File.Exists(target))
                    {
                        var existing = new FileInfo(target);
                        if ((existing.Attributes & FileAttributes.ReparsePoint) == 0 && existing.Length == bytes.Length &&
                            File.ReadAllBytes(target).SequenceEqual(bytes)) return name;
                        continue;
                    }
                    try
                    {
                        File.Move(temp, target);
                        return name;
                    }
                    catch (IOException ex)
                    {
                        int code = ex.HResult & 0xffff;
                        if (code != 80 && code != 183) throw;
                    }
                }
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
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
            if (index.Local && mode!=BatchFormat.MP3) throw new InvalidOperationException("Review exports use MP3.");
            if (index.Local) ReviewExport.CheckFolder(dest);
            if (dest.Length>175) throw new PathTooLongException();
            var folderInfo = new DirectoryInfo(dest);
            if (folderInfo.Exists && (folderInfo.Attributes & FileAttributes.ReparsePoint)!=0)
                throw new IOException("Choose a destination without a linked collection folder.");
            if (testFetch==null)
                foreach(string name in index.Local ? new[]{"ffmpeg.exe","ffprobe.exe"} : new[]{"yt-dlp.exe","ffmpeg.exe","ffprobe.exe","deno.exe"})
                    if (!File.Exists(Path.Combine(tools,name))) throw new InvalidOperationException("Missing " + name + ". Keep the tools folder beside RipStream.exe.");
            bool wait=false;
            var playlistKeys = index.Local ? new List<string>() : null;
            using (var store = new BatchStore(dest))
            {
                for (int k=0;k<items.Length;k++)
                {
                    var current = items[k];
                    int position=k+1;
                    if (stop.IsCancellationRequested) {summary.Stopped=true;break;}
                    if (!current.Eligible) continue;
                    FileStream localInput=null;
                    try
                    {
                        if (index.Local) localInput=ReviewExport.OpenInput(current.LocalPath);
                        string key = index.Local ? ReviewExport.JournalKey(current,localInput) : index.Link.Site+mode.ToString()+":"+current.Id;
                        string prior = store.Find(key);
                        if (prior!=null)
                        {
                            summary.Existing++;
                            if (index.Local) playlistKeys.Add(key);
                            report(current,position,"Already saved",prior,100);
                            continue;
                        }
                        if (!index.Local && wait && testFetch==null && stop.WaitHandle.WaitOne(index.Login==null?1800:5500)) stop.ThrowIfCancellationRequested();
                        wait=true;
                        var request = new Request { Source=index.Local ? current.LocalPath : current.Url, Folder=dest,
                            ReviewedLocal=index.Local, Online=!index.Local, Login=index.Login, Mp3=audio, Quality=audio?320:0,
                            TrackTitle=current.TrackTitle, Artist=current.Artist, TrackNumber=current.Number };
                        Action<string,double> notify = (msg,n) => report(current,position,"Working",msg,n);
                        notify("Preparing…",-1);
                        var path = testFetch!=null
                            ? testFetch(current,store,key,request,original,notify)
                            : new Conversion(request,stop,notify,tools).Run(store,key,original,current.Title);
                        summary.Saved++;
                        if (index.Local) playlistKeys.Add(key);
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
                    finally { if(localInput!=null) localInput.Dispose(); }
                }
                if (index.Local && !summary.Stopped && playlistKeys.Count > 0)
                {
                    try { summary.Playlist = ReviewPlaylist.Publish(dest, store, playlistKeys, stop); }
                    catch (OperationCanceledException) { summary.Stopped = true; }
                    catch (IOException) { summary.Message = "Couldn’t save the playlist. Check the folder and retry."; }
                    catch (UnauthorizedAccessException) { summary.Message = "Couldn’t save the playlist. Check folder permissions and retry."; }
                }
            }
            return summary;
        }
    }
}

