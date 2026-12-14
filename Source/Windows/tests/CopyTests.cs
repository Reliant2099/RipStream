using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Cutroom
{
    // Generated fixtures only. Check the original compressed packets, not file
    // hashes, because a change of container changes headers and stream timing.
    internal static class CopyTests
    {
        static readonly string Root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "copy-" + Guid.NewGuid().ToString("N").Substring(0,8));
        static readonly string Output = Path.Combine(Root,"Media");
        static string tools;
        static int checks;

        static void Check(bool value,string message)
        {
            if (!value) throw new Exception("Batch check failed: " + message);
            checks++;
        }

        static string Run(string exe, params string[] args)
        {
            var stdout = new StringBuilder();
            var stderr = new StringBuilder();
            int code = Runner.Run(Path.Combine(tools,exe+".exe"),args,Root,CancellationToken.None,
                line=>stdout.AppendLine(line),line=>stderr.AppendLine(line));
            if (code != 0) throw new Exception(exe + ": " + stderr);
            return stdout.ToString();
        }

        static string Hash(string input, string stream)
        {
            string result = Run("ffmpeg","-v","error","-nostdin","-i",input,"-map","0:"+stream+":0",
                "-c","copy","-f","streamhash","-hash","sha256","pipe:1");
            // FFmpeg 9.1 prints stream number and byte count. Earlier builds
            // print the media type and algorithm on the same line instead.
            Match found = Regex.Match(result,@"(?m)^0,[ \t]*(?:[0-9]+,[ \t]*|[va],SHA256=)([0-9a-fA-F]{64})\r?$");
            if (!found.Success) throw new Exception("No stream hash for " + input + ": " + result);
            return found.Groups[1].Value;
        }

        static string Export(BatchStore store, string source, string key, string ext, bool audio, bool copy)
        {
            var request = new Request
            {
                Source=source, Folder=Output, Online=false, Mp3=audio,
                Quality=audio ? 320 : 0, Login=null, Start=0, End=null
            };
            string result = new Conversion(request,CancellationToken.None,delegate {},tools)
                .Run(store,key,copy,"Collection name");
            Check(File.Exists(result) && store.Find(key)==result && Path.GetExtension(result)==ext,"publication " + key);
            Check(Directory.GetDirectories(Output,".cutroom-*").Length==0,"temporary folder " + key);
            return result;
        }

        static string Info(string file)
        {
            return Run("ffprobe","-v","error","-show_entries","stream=codec_type,codec_name,bit_rate,width,height",
                "-of","compact=p=0:nk=0","-i",file);
        }

        static int Main(string[] args)
        {
            if (args.Length!=1 || !Path.IsPathRooted(args[0])) throw new ArgumentException("Supply the tools folder.");
            tools=Path.GetFullPath(args[0]);
            Directory.CreateDirectory(Root);
            const string title="Winter & 夏 🌲";
            string input=Path.Combine(Root,title + ".mp4");
            string silent=Path.Combine(Root,"Silent.mp4");
            string opus=Path.Combine(Root,"Music.webm");
            string fallback=Path.Combine(Root,"Archive.mkv");
            string mp3=Path.Combine(Root,"Speech.mp3");
            Run("ffmpeg","-v","error","-nostdin","-n","-f","lavfi","-i","testsrc2=size=192x108:rate=24:duration=1",
                "-f","lavfi","-i","sine=frequency=777:sample_rate=48000:duration=1",
                "-c:v","libx264","-preset","ultrafast","-crf","15","-c:a","aac","-b:a","160k",input);
            Run("ffmpeg","-v","error","-nostdin","-n","-i",input,"-an","-c:v","copy",silent);
            Run("ffmpeg","-v","error","-nostdin","-n","-i",input,"-vn","-c:a","libopus","-b:a","96k",opus);
            Run("ffmpeg","-v","error","-nostdin","-n","-i",input,"-vn","-c:a","libmp3lame","-b:a","128k",mp3);
            Run("ffmpeg","-v","error","-nostdin","-n","-i",input,"-c:v","libvpx","-deadline","realtime","-c:a","flac",fallback);
            string videoHash=Hash(input,"v"), audioHash=Hash(input,"a");
            using (var store=new BatchStore(Output))
            {
                string video=Export(store,input,"YouTube:demo",".mp4",false,true);
                Check(Path.GetFileName(video)==title+".mp4","use the video title");
                Check(Hash(video,"v")==videoHash && Hash(video,"a")==audioHash,"H.264 and AAC payloads");
                Check(Info(video).Contains("width=192|height=108"),"original dimensions");
                string sound=Export(store,input,"YouTubeAudio:demo",".m4a",true,true);
                Check(Path.GetFileName(sound)==title+".m4a","same title for audio");
                Check(Hash(sound,"a")==audioHash && !Info(sound).Contains("codec_type=video"),"AAC extraction");
                string web=Export(store,opus,"YouTubeAudio:opus",".opus",true,true);
                Check(Info(web).Contains("codec_name=opus") && Hash(opus,"a")==Hash(web,"a"),"Opus payload");
                string quiet=Export(store,silent,"Vimeo:silent",".mp4",false,true);
                Check(Hash(quiet,"v")==videoHash && !Info(quiet).Contains("codec_type=audio"),"silent source");
                try
                {
                    Export(store,silent,"VimeoAudio:silent",".mka",true,true);
                    throw new Exception("Silent video unexpectedly yielded audio.");
                }
                catch (InvalidOperationException ex)
                {
                    Check(ex.Message.Contains("no audio") && store.Find("VimeoAudio:silent")==null,"missing track rejected");
                }
                string encoded=Export(store,input,"YouTubeMP3:demo",".mp3",true,false);
                string codec=Info(encoded);
                Check(codec.Contains("codec_name=mp3") && codec.Contains("bit_rate=320000") &&
                    !codec.Contains("codec_type=video"),"320 kbps MP3");
                string existingMp3=Export(store,mp3,"VimeoAudio:mp3",".mp3",true,true);
                Check(Hash(existingMp3,"a")==Hash(mp3,"a"),"native MP3 payload");
                string archived=Export(store,fallback,"TikTok:vp8",".mkv",false,true);
                Check(Hash(archived,"v")==Hash(fallback,"v") && Hash(archived,"a")==Hash(fallback,"a"),"MKV stream fallback");
                string flac=Export(store,fallback,"TikTokAudio:flac",".mka",true,true);
                Check(Hash(flac,"a")==Hash(fallback,"a"),"MKA stream fallback");
                string same=Export(store,input,"YouTube:second",".mp4",false,true);
                Check(Path.GetFileName(same)==title+" (2).mp4" && Hash(video,"v")==videoHash,"number duplicate titles");
                string edit=Export(store,input,"YouTubeMP4:demo",".mp4",false,false);
                Check(Path.GetFileName(edit)==title+" (3).mp4" && Info(edit).Contains("codec_name=aac"),"separate compatible video");
                Check(Hash(input,"v")==videoHash && Hash(input,"a")==audioHash,"leave input unchanged");
            }
            using (var again=new BatchStore(Output))
            {
                foreach (string id in new[] {"YouTube:demo","YouTubeMP4:demo","YouTubeAudio:demo","YouTubeMP3:demo"})
                    Check(again.Find(id)!=null,"resume "+id);
            }
            Console.WriteLine("Batch media checks passed " + checks);
            return 0;
        }
    }
}
