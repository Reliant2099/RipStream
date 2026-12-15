using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Cutroom
{
    internal sealed class Request
    {
        public bool Online, Mp3, ReviewedLocal;
        public bool JellyfinLocal { get; set; }
        public string Source, Folder, TrackTitle, Artist;
        public int TrackNumber;
        public LoginSession Login = null;
        public int Quality;
        public double Start = 0;
        public double? End = null;
        public string Format { get { return Mp3 ? "MP3" : "MP4"; } }

        public static double? ReadTime(string text)
        {
            if (String.IsNullOrWhiteSpace(text)) return null;
            var fields = text.Trim().Split(':');
            if (fields.Length <= 3)
            {
                double duration = 0;
                for (int i = 0; i < fields.Length; i++)
                {
                    double value;
                    if (!Regex.IsMatch(fields[i], i == fields.Length - 1
                        ? @"^[0-9]{1,7}([.][0-9]{1,3})?$" : @"^[0-9]{1,7}$") ||
                        !Double.TryParse(fields[i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) ||
                        (i > 0 && value >= 60)) goto Bad;
                    duration = duration * 60 + value;
                }
                if (duration < 10000000) return duration;
            }
        Bad:
            throw new InvalidOperationException("Enter times in seconds, minutes:seconds or hours:minutes:seconds.");
        }
    }

    internal sealed class Conversion
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        readonly Request job;
        readonly CancellationToken stop;
        readonly Action<string,double> update;
        readonly string tools;
        string stage;
        string audioCodec;
        string localFormat;
        bool sourceAudio;
        public string Title { get; private set; }

        public Conversion(Request request, CancellationToken cancellation, Action<string,double> report, string toolsDir)
        {
            job = request;
            stop = cancellation;
            update = report;
            tools = Path.GetFullPath(toolsDir);
        }

        string Tool(string file)
        {
            string path = Path.Combine(tools, file);
            if (!File.Exists(path)) throw new InvalidOperationException("Missing " + file + ". Keep the tools folder beside RipStream.exe.");
            return path;
        }

        public string Run()
        {
            return Run(null, null, false, null);
        }

        public string Run(BatchStore library, string key, bool copyStreams, string entryTitle)
        {
            stop.ThrowIfCancellationRequested();
            if (library != null && job.Login != null)
                throw new InvalidOperationException("Sign-in is available for individual videos only.");
            if (library != null && (job.Start != 0 || job.End.HasValue))
                throw new InvalidOperationException("Batch downloads use full recordings.");
            if (job.Start < 0 || (job.End.HasValue && job.End.Value <= job.Start))
                throw new InvalidOperationException("End time must come after the start time.");
            if (job.ReviewedLocal && (job.Online || library==null || !job.Mp3 || copyStreams || job.Login!=null))
                throw new InvalidOperationException("Review exports require a local file and MP3 encoding.");
            if (job.JellyfinLocal) {
                if (job.Online || job.Login != null || library != null)
                    throw new InvalidOperationException("Choose a local recording for Jellyfin.");
                ReviewExport.CheckFolder(job.Folder);
            }
            SocialLink link = job.Online ? SocialLink.Parse(job.Source) : null;
            if (job.Online && link == null) throw new InvalidOperationException(SocialLink.Invalid);
            string input = job.Source;
            if (String.IsNullOrEmpty(input))
                throw new InvalidOperationException("Choose a file from this computer first.");
            if (job.ReviewedLocal || job.JellyfinLocal)
            {
                input=ReviewExport.CheckFile(input);
                localFormat=ReviewExport.Demuxer(input);
            }
            if (!job.Online && !File.Exists(input))
                throw new InvalidOperationException("That file is no longer available. Choose another file.");
            Tool("ffmpeg.exe");
            Tool("ffprobe.exe");
            string folder = Path.GetFullPath(job.Folder);
            if (folder.Length > 175) throw new PathTooLongException("Choose a shorter destination folder.");
            Directory.CreateDirectory(folder);
            stage = Path.Combine(folder, ".cutroom-" + Guid.NewGuid().ToString("N").Substring(0,16));
            if (Directory.Exists(stage)) throw new IOException("That temporary folder is already in use. Try again.");
            Directory.CreateDirectory(stage);
            try
            {
                try { File.SetAttributes(stage, File.GetAttributes(stage) | FileAttributes.Hidden); } catch (IOException) {}
                if (job.Online)
                {
                    try { input = Download(link,library != null); }
                    finally { if (job.Login != null) job.Login.Dispose(); }
                }
                else
                {
                    input = Path.GetFullPath(input);
                    Title = job.ReviewedLocal && !String.IsNullOrWhiteSpace(entryTitle) ? entryTitle : Path.GetFileNameWithoutExtension(input);
                }
                stop.ThrowIfCancellationRequested();
                update("Checking the source file…", -1);
                double duration = Probe(input, false);
                if (duration > 0 && job.Start >= duration)
                    throw new InvalidOperationException("Start time falls outside this file. Choose an earlier time.");
                double end = duration;
                if (job.End.HasValue && (end <= 0 || job.End.Value < end)) end = job.End.Value;
                if (library != null && !String.IsNullOrWhiteSpace(entryTitle) && link != null &&
                    (String.IsNullOrWhiteSpace(Title) || Title == link.Site + " video" ||
                     (link.Site == "YouTube" && entryTitle != link.Site + " " + key.Substring(key.IndexOf(':')+1))))
                    Title = entryTitle;
                string ext = job.Mp3 ? ".mp3" : ".mp4";
                string temp = Path.Combine(stage, "export" + ext);
                if (copyStreams) temp = Remux(input);
                else Encode(input, temp, end - job.Start);
                update("Checking the finished file…", -1);
                if (!File.Exists(temp) || new FileInfo(temp).Length < 32)
                    throw new InvalidOperationException("No media was written. Check the source and clip times.");
                Probe(temp, true, copyStreams);
                stop.ThrowIfCancellationRequested();
                if (library != null) return library.Publish(key,temp,Title);
                return MediaNames.Publish(temp, folder, Title, ext);
            }
            finally
            {
                // This app creates only plain files in its private staging folder.
                // Don't descend into folders or junctions that another process may have added.
                for (int i = 0; i < 4; i++)
                {
                    try
                    {
                        if (!Directory.Exists(stage) || (File.GetAttributes(stage) & FileAttributes.ReparsePoint) != 0) break;
                        foreach (string path in Directory.GetFiles(stage)) File.Delete(path);
                        Directory.Delete(stage, false);
                        break;
                    }
                    catch (IOException) { Thread.Sleep(125); }
                    catch (UnauthorizedAccessException) { break; }
                }
            }
        }

        string Download(SocialLink link, bool batch)
        {
            string site = link.Site;
            SocialLink original = link;
            if (link.IsShare) update("Opening the " + site + " share link…", -1);
            link = ShareResolver.Resolve(link, stop);
            update((job.Login == null ? "Getting video details from " : "Checking access with your one-time sign-in to ") + site + "…", -1);
            var list = new List<string> {
                "--ignore-config", "--no-plugin-dirs", "--no-cache-dir", "--no-remote-components",
                "--use-extractors", site == "Facebook" ? "facebook,facebook:reel" : site == "X" ? "twitter" : site.ToLowerInvariant(),
                "--no-playlist", "--playlist-items", "1", "--no-overwrites", "--no-simulate", "--quiet", "--progress",
                "--newline", "--color", "never", "--encoding", "utf-8",
                "--ffmpeg-location", tools, "--js-runtimes", "deno:" + Tool("deno.exe"),
                "--progress-delta", "0.4", "--progress-template", "download:TRANSFER %(progress._percent_str)s %(info.vcodec)s %(info.acodec)s",
                "--print", "before_dl:TITLE %(title)j", "--print", "after_move:FILE %(filepath)j",
                "--match-filters", "!is_live & !is_upcoming",
                "--retries", "3", "--extractor-retries", "2", "--socket-timeout", "20",
                "--abort-on-unavailable-fragments", "--merge-output-format", "mkv",
                "-o", "source.%(ext)s"
            };
            if (job.Login == null) list.Add("--no-cookies-from-browser");
            else job.Login.UseFor(original,link,list);
            if (site == "Vimeo") list.Add("--check-formats");
            if (batch)
            {
                list.AddRange(new[] {
                    "-f", job.Mp3 ? "ba/b" : "bv*+ba/b/bv",
                    "-S", job.Mp3 ? "quality,channels,abr,asr" : "res,fps,hdr:12,quality,channels,abr,asr"
                });
            }
            else if (job.Mp3) list.AddRange(new [] { "-f", "ba/b" });
            else list.AddRange(new [] {
                "-f", "bv*+ba/b/bv", "-S", (job.Quality == 0 ? "res" : "res:" + job.Quality.ToString(Inv)) + ",hdr:sdr"
            });
            list.Add("--");
            list.Add(site == "Vimeo" && job.Login != null
                ? link.Url.Replace("https://player.vimeo.com/video/","https://vimeo.com/").Replace("?h=","/")
                : link.Url);
            string saved = null;
            string error = "";
            int code = Runner.Run(Tool("yt-dlp.exe"), list.ToArray(), stage, stop, line =>
            {
                if (line.StartsWith("TITLE ", StringComparison.Ordinal))
                {
                    Title = new JavaScriptSerializer().Deserialize<string>(line.Substring(6));
                    update("Downloading “" + MediaNames.SafeTitle(Title) + "”", -1);
                }
                else if (line.StartsWith("FILE ", StringComparison.Ordinal))
                    saved = new JavaScriptSerializer().Deserialize<string>(line.Substring(5));
                else if (line.StartsWith("TRANSFER ", StringComparison.Ordinal))
                {
                    var parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    double percent;
                    if (parts.Length >= 4 && Double.TryParse(parts[1].TrimEnd('%'), NumberStyles.Float, Inv, out percent))
                    {
                        string stream = parts[2] == "none" ? "audio" : (parts[3] == "none" ? "video" : "video and audio");
                        update("Downloading " + stream + " from " + site, percent);
                    }
                }
            }, line => { if (!String.IsNullOrWhiteSpace(line)) error = (error.Length > 5000 ? "" : error) + line + "\n"; });
            if (code != 0)
            {
                if (batch && Regex.IsMatch(error, "no space left|disk full|not enough space", RegexOptions.IgnoreCase))
                    throw new IOException("The drive is full. Choose another folder or free some space.");
                if (batch && Regex.IsMatch(error,"HTTP Error 429|too many requests|rate.limit|content isn.t available, try again later",RegexOptions.IgnoreCase))
                    throw new IOException(site + " asked RipStream to slow down. Try the remaining files later.");
                throw new InvalidOperationException(DownloadError(error, site, job.Mp3, job.Login != null, batch));
            }
            if (String.IsNullOrWhiteSpace(saved))
                throw new InvalidOperationException("No recorded video found on " + site + ". Choose a video post or a finished recording.");
            saved = Path.GetFullPath(Path.Combine(stage, saved));
            if (!String.Equals(Path.GetDirectoryName(saved), stage, StringComparison.OrdinalIgnoreCase)
                || !Path.GetFileName(saved).StartsWith("source.", StringComparison.Ordinal)
                || !File.Exists(saved)) throw new InvalidOperationException(site + " didn’t return a media file. Try a different link.");
            if (String.IsNullOrWhiteSpace(Title) || Title == "NA") Title = site + " video";
            return saved;
        }

        internal static string DownloadError(string raw, string site, bool mp3, bool usedLogin = false, bool batch = false)
        {
            string error = raw.ToLowerInvariant();
            if (error.Contains("no space left") || error.Contains("disk full")) return "There isn’t enough disk space. Try a different folder.";
            if (error.Contains("drm protected") || error.Contains("drm-protected"))
                return site + " only offered protected media. Choose a different video or use a local original.";
            if (error.Contains("failed to resolve") || error.Contains("timed out") || error.Contains("getaddrinfo") || error.Contains("network is unreachable"))
                return "Couldn’t reach " + site + ". Check your connection and try again.";
            if (error.Contains("private") || error.Contains("members-only") || error.Contains("sign in") ||
                error.Contains("confirm your age") || error.Contains("login") || error.Contains("log in") ||
                error.Contains("logged-in") || error.Contains("cookies") || error.Contains("empty media response") ||
                error.Contains("not granting access") || error.Contains("password") || error.Contains("blocked from accessing"))
                return batch ? site + " restricted access. Choose a publicly available recording."
                    : usedLogin ? site + " couldn’t grant access with this sign-in. Use a local copy of your own video."
                    : site + " restricted access. Try Sign in & convert if you have permission, or choose Local file.";
            if (error.Contains("requested format is not available") || error.Contains("no audio"))
                return mp3 ? "No accessible audio track on " + site + ". Choose MP4 for a silent clip or use another video."
                           : "No usable video stream on " + site + ". Try another post or choose Local file.";
            if (error.Contains("no video") || error.Contains("does not contain") || error.Contains("no media") ||
                error.Contains("no formats") || error.Contains("unsupported url"))
                return "No video found in that " + site + " post. Copy the direct link to one public video.";
            if (error.Contains("will begin") || error.Contains("upcoming") || error.Contains("premieres"))
                return "This video isn’t ready. Try again after it’s published.";
            if (error.Contains("unavailable") || error.Contains("has been removed") || error.Contains("not available") || error.Contains("404: not found"))
                return "This " + site + " video is unavailable. Check the link or use a local copy.";
            if (error.Contains("403") || error.Contains("429") || error.Contains("rate-limit"))
                return site + " declined the download. Try again later or choose Local file.";
            return "Couldn’t download from " + site + ". Check the link or choose Local file to use a saved copy.";
        }

        double Probe(string file, bool result, bool original = false)
        {
            double duration = -1;
            bool audio = false, video = false;
            var args = new List<string> { "-v", "error", "-protocol_whitelist", "file", "-show_entries",
                "stream=codec_type,codec_name:format=duration", "-of", "compact=p=0:nk=0", "-i", file };
            if (!result && localFormat!=null) args.InsertRange(args.IndexOf("-i"),new[]{"-f",localFormat});
            int code = Runner.Run(Tool("ffprobe.exe"), args.ToArray(), stage, stop, line =>
            {
                if (line.Contains("codec_type=audio") && (!result || original || line.Contains(job.Mp3 ? "codec_name=mp3" : "codec_name=aac")))
                {
                    if (!result && !audio) audioCodec = Regex.Match(line,@"codec_name=([a-zA-Z0-9_]+)").Groups[1].Value;
                    audio = true;
                }
                if (line.Contains("codec_type=video") && (!result || original || line.Contains("codec_name=h264"))) video = true;
                if (line.StartsWith("duration=", StringComparison.Ordinal)) {
                    double n;
                    if (Double.TryParse(line.Substring(9), NumberStyles.Float, Inv, out n)) duration = n;
                }
            }, line => {});
            if (code != 0 || (!video && !audio) || (result && (duration <= 0 || !(job.Mp3 ? audio : video))))
                throw new InvalidOperationException(result ? "The finished file didn’t pass verification. Check the source or clip times." : "Can’t read this media. Choose another video or audio file.");
            if (!result) sourceAudio = audio;
            if (result && sourceAudio && !audio) throw new InvalidOperationException("The finished file is missing the original audio.");
            if (job.Mp3 && !audio) throw new InvalidOperationException("This recording has no audio track.");
            if (!job.Mp3 && !video) throw new InvalidOperationException("There’s no video track. Choose MP3 for an audio file.");
            return duration;
        }

        string Remux(string input)
        {
            update("Packaging the original streams…", -1);
            string first = !job.Mp3 ? ".mp4" : audioCodec == "aac" || audioCodec == "alac" ? ".m4a" :
                audioCodec == "opus" ? ".opus" : audioCodec == "mp3" ? ".mp3" : ".mka";
            string fallback = job.Mp3 ? ".mka" : ".mkv";
            foreach (var extension in new[] { first, fallback }.Distinct())
            {
                stop.ThrowIfCancellationRequested();
                var path = Path.Combine(stage,"original" + extension);
                var args = new List<string> { "-nostdin","-hide_banner","-v","error","-n","-abort_on","empty_output",
                    "-protocol_whitelist","file","-i",input };
                if (job.Mp3) args.AddRange(new[] { "-map","0:a:0","-vn" });
                else args.AddRange(new[] { "-map","0:V:0","-map","0:a:0?" });
                args.AddRange(new[] { "-map_metadata","-1","-map_chapters","-1","-c","copy",path });
                bool full = false;
                int code = Runner.Run(Tool("ffmpeg.exe"),args.ToArray(),stage,stop,null,line => {
                    if (line.Contains("No space left") || line.Contains("disk full")) full = true;
                });
                if (full) throw new IOException("There isn’t enough disk space to save this file.");
                if (code == 0 && File.Exists(path) && new FileInfo(path).Length > 32) return path;
            }
            throw new InvalidOperationException("Couldn’t package these streams. Try the compatible format.");
        }

        void Encode(string source, string temp, double seconds)
        {
            var args = new List<string>(Encoder.Arguments(source, temp, job.Mp3, job.Quality));
            if (localFormat!=null) args.InsertRange(args.IndexOf("-i"),new[]{"-f",localFormat});
            if (job.ReviewedLocal)
            {
                int output=args.Count-1;
                var tags = new List<string> { "-metadata", "title=" + (job.TrackTitle ?? Title) };
                if (!String.IsNullOrWhiteSpace(job.Artist)) tags.AddRange(new[]{"-metadata","artist="+job.Artist});
                if (job.TrackNumber>0) tags.AddRange(new[]{"-metadata","track="+job.TrackNumber.ToString(Inv)});
                args.InsertRange(output,tags);
            }
            if (job.Start > 0) args.InsertRange(args.IndexOf("-i"), new[] { "-ss", job.Start.ToString("0.###", Inv) });
            if (job.End.HasValue) args.InsertRange(args.IndexOf("-i") + 2,
                new[] { "-t", (job.End.Value - job.Start).ToString("0.###", Inv) });
            string phase = "Converting to " + job.Format;
            update(phase, seconds <= 0 ? -1 : 0);
            string error = "";
            int code = Runner.Run(Tool("ffmpeg.exe"), args.ToArray(), stage, stop, line =>
            {
                if (!line.StartsWith("out_time_us=", StringComparison.Ordinal)) return;
                double time = Encoder.ProgressSeconds(line);
                if (time >= 0 && seconds > 0) update(phase, Math.Min(99.9, 100 * time / seconds));
            }, line =>
            {
                if (error.Length > 16000) error = error.Substring(8000);
                error += line + "\n";
            });
            if (code == 0) return;
            if (error.Contains("matches no streams"))
                throw new InvalidOperationException(job.Mp3 ? "This source has no audio track." : "This source has no video track. Choose MP3 for audio.");
            if (error.Contains("No space left") || error.Contains("disk full"))
                throw new IOException("There isn’t enough disk space. Try a different folder.");
            throw new InvalidOperationException("Couldn’t create the " + job.Format + ". Check the file, clip times and available disk space.");
        }
    }
}

