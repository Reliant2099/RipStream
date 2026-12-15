using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Cutroom
{
    // All test media are generated locally under a new test folder. No online calls.
    internal static class EngineCheck
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly string Home = AppDomain.CurrentDomain.BaseDirectory;
        static string Tools = Path.GetFullPath(Path.Combine(Home, @"..\..\bin\tools"));
        static readonly string Root = Path.Combine(Home, "run-" + Guid.NewGuid().ToString("N").Substring(0,8));
        static readonly string Out = Path.Combine(Root, "Exports & 100% #2 [é] 🎵");
        static readonly string Source = Path.Combine(Root, "Sam's clip - 夏日 %PATH% & (test) ! ♫.mkv");
        static readonly string Silent = Path.Combine(Root, "Silent.mkv");
        static readonly string Music = Path.Combine(Root, "Music.wav");
        static readonly string Art = Path.Combine(Root, "Music with art.mp3");
        static readonly string Large = Path.Combine(Root, "Long clip.mp4");
        static readonly string Broken = Path.Combine(Root, "Broken.mp4");
        static int passed, failed;

        static void Require(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        static void Check(string name, Action body)
        {
            try
            {
                body();
                Require(!Directory.GetDirectories(Root, ".cutroom-*", SearchOption.AllDirectories).Any(), "Staging folder left behind");
                Console.WriteLine("PASS  " + name);
                passed++;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("FAIL  " + name + ": " + e);
                failed++;
            }
        }

        static string Hash(string file)
        {
            using (var hash = SHA256.Create())
            using (var stream = File.OpenRead(file))
                return Convert.ToBase64String(hash.ComputeHash(stream));
        }

        static string[] Snapshot()
        {
            return Directory.GetFiles(Root, "*", SearchOption.AllDirectories).OrderBy(x => x)
                .Select(x => x + ":" + Hash(x)).ToArray();
        }

        static string Tool(string name, params string[] args)
        {
            var stdout = new StringBuilder();
            var stderr = new StringBuilder();
            string path = Path.Combine(Tools, name + ".exe");
            int code = Runner.Run(path, args, Root, CancellationToken.None,
                line => stdout.AppendLine(line), line => stderr.AppendLine(line));
            if (code != 0) throw new Exception(name + " exited " + code + " " + stderr);
            return stdout.ToString() + "\n" + stderr.ToString();
        }

        static void Generate()
        {
            // First second black and quiet, next two white with a tone, last second black again.
            Tool("ffmpeg", "-nostdin", "-n", "-v", "error", "-f", "lavfi", "-i",
                 "color=black:s=320x180:r=25:d=4,drawbox=color=white:t=fill:enable='between(t,1,2.99)'",
                 "-f", "lavfi", "-i", "sine=frequency=880:duration=4:sample_rate=48000,volume='if(lt(t,1),0,1)':eval=frame",
                 "-c:v", "ffv1", "-c:a", "pcm_s16le", Source);
            Tool("ffmpeg", "-nostdin", "-n", "-v", "error", "-i", Source, "-an", "-c:v", "copy", Silent);
            Tool("ffmpeg", "-nostdin", "-n", "-v", "error", "-i", Source, "-vn", "-c:a", "copy", Music);
            Tool("ffmpeg", "-nostdin", "-n", "-v", "error", "-i", Source,
                 "-map", "0:a:0", "-map", "0:v:0", "-c:a", "libmp3lame", "-c:v", "mjpeg", "-frames:v", "1", "-disposition:v", "attached_pic", Art);
            Tool("ffmpeg", "-nostdin", "-n", "-v", "error", "-f", "lavfi", "-i",
                 "color=gray:s=1280x720:r=30:d=20", "-c:v", "libx264", "-preset", "ultrafast", Large);
            File.WriteAllText(Broken, "This is not a movie.");
        }

        static Request Local(string source, bool mp3, double start = 0, double? end = null)
        {
            return new Request { Source = source, Folder = Out, Online = false, Mp3 = mp3,
                Quality = mp3 ? 256 : 1080, Start = start, End = end };
        }

        static string Export(Request job, double expected, bool sound, int n = 1)
        {
            string srcHash = Hash(job.Source);
            var phases = new List<string>();
            var values = new List<double>();
            var convert = new Conversion(job, CancellationToken.None,
                (phase, percent) => { phases.Add(phase); values.Add(percent); }, Tools);
            string file = convert.Run();
            string stem = Path.GetFileNameWithoutExtension(job.Source);
            string exp = Path.Combine(job.Folder, stem + (n > 1 ? " (" + n + ")" : "") + (job.Mp3 ? ".mp3" : ".mp4"));
            Require(convert.Title == stem, "Wrong title: " + convert.Title);
            Require(file == exp, "Wrong output filename: " + file + ", expected " + exp);
            Require(Hash(job.Source) == srcHash, "Source modified");
            Require(phases.First()=="Checking file…" && phases.Any(p => p=="Converting to "+job.Format) &&
                phases.Last()=="Verifying file…", "Missing phases");
            Require(values.All(v => v == -1 || (v >= 0 && v <= 100)) && values.Any(v => v > 0), "Missing or invalid progress: " + String.Join(",", values));
            string info = Tool("ffprobe", "-v", "error", "-show_entries",
                "stream=codec_type,codec_name,bit_rate,pix_fmt,width,height,sample_rate,channels:format=duration",
                "-of", "compact=p=0:nk=0", "-i", file);
            Require(info.Contains("codec_type=audio") == sound, "Wrong audio presence " + info);
            if (sound) Require(info.Contains("sample_rate=48000") && info.Contains("channels=2"), "Audio mismatch " + info);
            if (job.Mp3)
                Require(info.Contains("codec_name=mp3") && !info.Contains("codec_type=video") && info.Contains("bit_rate=256000"), "MP3 mismatch " + info);
            else
                Require(info.Contains("codec_name=h264") && info.Contains("pix_fmt=yuv420p") &&
                    info.Contains("width=320") && info.Contains("height=180") && (!sound || info.Contains("codec_name=aac")), "MP4 mismatch " + info);
            var m = Regex.Match(info, @"duration=([0-9.]+)");
            Require(m.Success && Math.Abs(Double.Parse(m.Groups[1].Value, Inv) - expected) <= 0.07,
                    "Expected duration " + expected + ", observed " + info);
            return file;
        }

        static void VerifyFrame(string media, bool bright)
        {
            string result = Tool("ffmpeg", "-nostdin", "-ss", "0.12", "-i", media, "-frames:v", "1",
                "-vf", "signalstats,metadata=print:key=lavfi.signalstats.YAVG", "-an", "-f", "null", "-");
            var m = Regex.Match(result, @"YAVG=([0-9.]+)");
            Require(m.Success && (Double.Parse(m.Groups[1].Value, Inv) > 150) == bright, "Wrong selected video frame " + result);
        }

        static void VerifyAudio(string media, bool audible)
        {
            string result = Tool("ffmpeg", "-nostdin", "-ss", "0.12", "-i", media, "-t", "0.3",
                "-vn", "-af", "volumedetect", "-f", "null", "-");
            var m = Regex.Match(result, @"max_volume:\s*(-?[0-9.]+)\s*dB");
            Require(m.Success && (Double.Parse(m.Groups[1].Value, Inv) > -45) == audible, "Wrong selected audio " + result);
        }

        static void Reject(Request job, string part, string tools = null)
        {
            string[] before = Snapshot();
            try
            {
                new Conversion(job, CancellationToken.None, delegate { }, tools ?? Tools).Run();
                throw new Exception("Expected failure");
            }
            catch (Exception e)
            {
                Require(e.Message.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0, "Unexpected error " + e);
            }
            Require(before.SequenceEqual(Snapshot()), "Error modified files");
        }

        static void Cancel(string when)
        {
            string[] before = Snapshot();
            using (var cts = new CancellationTokenSource())
            {
                if (when == "before") cts.Cancel();
                bool staged = false;
                var conversion = new Conversion(Local(Large, false), cts.Token, (phase, percent) => {
                    if (when == "encode" && phase.Contains("Converting") && percent == 0)
                    {
                        // Wait until FFmpeg has actually opened the staging file.
                        ThreadPool.QueueUserWorkItem(delegate {
                            for (int i = 0; i < 1000 && !cts.IsCancellationRequested; i++)
                            {
                                try
                                {
                                    foreach (string sub in Directory.GetDirectories(Out, ".cutroom-*"))
                                        if (File.Exists(Path.Combine(sub, "export.mp4")))
                                        {
                                            staged = true;
                                            cts.Cancel();
                                            return;
                                        }
                                }
                                catch (IOException) { }
                                Thread.Sleep(4);
                            }
                        });
                    }
                    if (when == "verify" && phase.Contains("Verifying")) cts.Cancel();
                }, Tools);
                var watch = Stopwatch.StartNew();
                try { conversion.Run(); throw new Exception("Cancellation did not stop export"); }
                catch (OperationCanceledException) { }
                if (when == "encode") Require(staged, "Did not interrupt staging");
                Require(watch.Elapsed.TotalSeconds < 12, "Slow cancellation");
            }
            Require(before.SequenceEqual(Snapshot()), "Cancellation modified files");
        }

        static void TrimSyntax()
        {
            Require(Request.ReadTime(null) == null && Request.ReadTime(" \t ") == null, "Expected no trim");
            foreach (var pair in new Dictionary<string, double> {
                { "0", 0 }, { "90", 90 }, { "00:01.125", 1.125 }, { " 00:00:02.375 ", 2.375 },
                { "150:59.999", 9059.999 }, { "1:02:03.4", 3723.4 }, { "9999999", 9999999 }
            })
                Require(Request.ReadTime(pair.Key) == pair.Value, "Time mismatch " + pair.Key);
            foreach (string value in new[] { "1:60", "1:60:00", "1:2:3:4", ":02", "0:", "-1", "NaN", "0.1234",
                "1.5:30", "1:20,5", "1:00:60.001", "10000000", "1e2", "1: 1", "1::1" })
            {
                try { Request.ReadTime(value); throw new Exception("Should reject " + value); }
                catch (InvalidOperationException) { }
            }
        }

        static void Quoting()
        {
            string[] values = { "", "one two", "“夏日”", "\"", "x\\\"abc", @"C:\path with spaces\", "%PATH%", "& | $2 #", "🎉", @"test\\" };
            var lines = new List<string>();
            int code = Runner.Run(Assembly.GetExecutingAssembly().Location, new[] { "--echo" }.Concat(values).ToArray(),
                Root, CancellationToken.None, line => lines.Add(line), line => { });
            Require(code == 0 && lines.SequenceEqual(values.Select(v => Convert.ToBase64String(Encoding.UTF8.GetBytes(v)))), "argv mismatch");
        }

        public static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--echo")
            {
                foreach (string value in args.Skip(1)) Console.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(value)));
                return 0;
            }
            if (args.Length == 1) Tools = Path.GetFullPath(args[0]);
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            Directory.CreateDirectory(Root);
            Console.WriteLine("Fixture directory " + Root);
            Check("trim parsing, clocks, fractions, limits and invalid syntax", TrimSyntax);
            Check("platform-specific link errors and silent video hints", delegate {
                Require(Conversion.DownloadError("Instagram sent an empty media response", "Instagram",false).Contains("restricted"), "access hint");
                Require(Conversion.DownloadError("private video", "Facebook",false).Contains("Facebook"), "site label");
                Require(Conversion.DownloadError("login required", "YouTube",false).Contains("Choose Sign in"), "sign-in hint");
                Require(Conversion.DownloadError("login required", "YouTube",false, batch:true).Contains("Sign in & preview"), "batch sign-in hint");
                Require(Conversion.DownloadError("private video", "YouTube",false,true,true).Contains("this sign-in"), "signed-in batch access denied");
                Require(Conversion.DownloadError("The provided YouTube account cookies are no longer valid", "YouTube",false,true).Contains("expired"), "expired sign-in");
                string missing=Conversion.DownloadError("could not find firefox cookies database in sensitive-path", "YouTube",false,true);
                Require(missing.Contains("Firefox") && !missing.Contains("sensitive-path"), "missing session and no private paths");
                foreach (var warning in new[]{"Could not copy Chrome cookie database", "failed to decrypt with DPAPI",
                    "could not find brave cookies database", "database is locked"}) {
                    var blocked=Conversion.DownloadError(warning+" in sensitive-path","YouTube",false,true);
                    Require(blocked.Contains("Separate Firefox") && !blocked.Contains("sensitive-path"), "browser session unavailable");
                }
                Require(Conversion.DownloadError("login required", "Instagram",false,true).Contains("this sign-in"), "do not prompt again");
                Require(Conversion.DownloadError("Requested format is not available", "Instagram",true).Contains("audio"), "audio hint");
                Require(Conversion.DownloadError("no video", "X",false).Contains("No video"), "missing attachment");
                Require(Conversion.DownloadError("failed to resolve", "Vimeo",true).Contains("connection"), "network hint");
                Require(Conversion.DownloadError("This format is DRM protected", "Vimeo",false).Contains("protected"), "protected media");
            });
            Check("reject profiles before connecting or creating a job",delegate {
                var reject = Local("https://www.instagram.com/example/",false);
                reject.Online = true;
                Reject(reject, "Paste one");
            });
            Check("discard an unapproved sign-in before starting a downloader", delegate {
                var emptyTools = Path.Combine(Root,"offline");
                Directory.CreateDirectory(emptyTools);
                foreach (string name in new[] {"ffmpeg.exe","ffprobe.exe","deno.exe"})
                    File.WriteAllText(Path.Combine(emptyTools,name),"offline test");
                var denied = Local("https://www.instagram.com/reel/ABCcdefg_12/",false);
                denied.Online = true;
                using (var session = new LoginSession(SocialLink.Parse(denied.Source)))
                {
                    denied.Login = session;
                    Reject(denied, "new sign-in", emptyTools);
                    Require(!Directory.Exists(session.TestFolder),"Sign-in was not discarded");
                }
            });
            Check("runner escaping, UTF-8, quotes, empty strings, trailing slashes", Quoting);
            Check("generate synthetic media using bundled FFmpeg", Generate);
            if (!File.Exists(Large)) return 2;
            string first = null;
            Check("MP4 exact trim through special-character paths", delegate {
                first = Export(Local(Source, false, Request.ReadTime("0:01.250").Value, Request.ReadTime("0:00:02.750")), 1.5, true);
                VerifyFrame(first, true);
                VerifyAudio(first, true);
            });
            Check("MP4 rerun leaves first copy intact, end only", delegate {
                string old = Hash(first);
                string second = Export(Local(Source, false, 0, 0.75), 0.75, true, 2);
                Require(Hash(first) == old && first != second, "Duplicate overwrite");
                VerifyFrame(second, false);
                VerifyAudio(second, false);
            });
            Check("MP3 exact trim, check tone at offset", delegate {
                VerifyAudio(Export(Local(Source, true, 1.125, 2.875), 1.75, true), true);
            });
            Check("MP3 start only", () => Export(Local(Source, true, 2.5), 1.5, true, 2));
            Check("MP4 end beyond source stops at EOF", () => Export(Local(Source, false, 2.5, 60), 1.5, true, 3));
            Check("MP4 without sound", () => Export(Local(Silent, false), 4, false));
            Check("MP3 from audio only", () => Export(Local(Music, true), 4, true));
            Check("clashing input and output MP4 in same folder", delegate {
                var job = Local(first, false);
                job.Folder = Path.GetDirectoryName(first);
                Export(job, 1.5, true, 4);
            });
            Check("negative start", () => Reject(Local(Source, true, -1), "after"));
            Check("zero length", () => Reject(Local(Source, false, 1, 1), "after"));
            Check("end before start", () => Reject(Local(Source, false, 2, 1), "after"));
            Check("start beyond duration", () => Reject(Local(Source, false, 10), "outside"));
            Check("missing source", () => Reject(Local(Path.Combine(Root, "missing.mp4"), false), "no longer available"));
            Check("empty input", () => Reject(Local("", true), "choose a file"));
            Check("missing tools", () => Reject(Local(Source, true), "missing ffmpeg", Root));
            Check("corrupt input", () => Reject(Local(Broken, true), "read this media"));
            Check("silent video to MP3", () => Reject(Local(Silent, true), "no audio"));
            Check("audio to MP4", () => Reject(Local(Music, false), "no video"));
            Check("cover art is not video", () => Reject(Local(Art, false), "no video"));
            Check("cancel before start", () => Cancel("before"));
            Check("cancel with FFmpeg actively writing", () => Cancel("encode"));
            Check("cancel after encoding before publication", () => Cancel("verify"));
            Console.WriteLine("Summary: " + passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }
    }
}

