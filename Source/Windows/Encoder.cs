using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Cutroom
{
    internal static class Encoder
    {
        private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
        private static readonly Regex Timestamp = new Regex(
            @"^([0-9]+):([0-5][0-9]):([0-5][0-9](?:\.[0-9]+)?)$",
            RegexOptions.CultureInvariant);

        // The caller owns a unique, nonexistent staging path and publishes the file on success.
        public static string[] Arguments(string input, string output, bool mp3, int quality)
        {
            if (String.IsNullOrWhiteSpace(input)) throw new ArgumentException("Choose a source file.", "input");
            if (String.IsNullOrWhiteSpace(output)) throw new ArgumentException("Choose an output file.", "output");

            var args = new List<string> {
                "-hide_banner", "-nostdin", "-nostats", "-n", "-loglevel", "info",
                "-progress", "pipe:1", "-abort_on", "empty_output",
                "-protocol_whitelist", "file", "-i", input,
                "-map_metadata", "-1", "-map_chapters", "-1"
            };
            if (mp3)
            {
                if (quality != 128 && quality != 192 && quality != 256 && quality != 320)
                    throw new ArgumentOutOfRangeException("quality", "Choose an MP3 bitrate in kbps.");
                args.AddRange(new[] {
                    "-map", "0:a:0", "-vn", "-c:a", "libmp3lame",
                    "-b:a", quality.ToString(Invariant) + "k", "-ar", "48000", "-ac", "2",
                    "-id3v2_version", "3", "-f", "mp3"
                });
            }
            else
            {
                if (quality != 0 && quality != 720 && quality != 1080 && quality != 2160)
                    throw new ArgumentOutOfRangeException("quality", "Choose an MP4 resolution.");
                args.AddRange(new[] {
                    // Uppercase V excludes album artwork. Silent video is valid.
                    "-map", "0:V:0", "-map", "0:a:0?",
                    "-vf", VideoFilter(quality), "-c:v", "libx264", "-preset", "veryfast",
                    "-crf", "18", "-pix_fmt", "yuv420p", "-g", "48",
                    "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2",
                    "-movflags", "+faststart", "-f", "mp4"
                });
            }
            args.Add(output);
            return args.ToArray();
        }

        private static string VideoFilter(int shortEdge)
        {
            // Fit square pixels to the display aspect ratio without increasing either
            // dimension. A portrait clip has its width capped instead of its height.
            string height = "min(ih,iw/dar)";
            if (shortEdge > 0)
                height = "min(" + height + "," + shortEdge.ToString(Invariant) + "*max(1,1/dar))";
            return "scale=w='max(2,2*trunc(" + height + "*dar/2+0.000001))'" +
                   ":h='max(2,2*trunc(" + height + "/2+0.000001))':flags=lanczos,setsar=1";
        }

        public static double ProgressSeconds(string line)
        {
            if (String.IsNullOrEmpty(line)) return -1;
            if (line.StartsWith("out_time=", StringComparison.Ordinal))
                return ClockSeconds(line.Substring("out_time=".Length).Trim());
            // Both keys in FFmpeg's progress protocol carry microseconds.
            if (!line.StartsWith("out_time_us=", StringComparison.Ordinal) &&
                !line.StartsWith("out_time_ms=", StringComparison.Ordinal)) return -1;
            long micros;
            return Int64.TryParse(line.Substring("out_time_us=".Length), NumberStyles.Integer, Invariant, out micros)
                && micros >= 0 ? micros / 1000000.0 : -1;
        }

        public static double Duration(string line)
        {
            if (String.IsNullOrEmpty(line)) return -1;
            line = line.TrimStart();
            if (!line.StartsWith("Duration:", StringComparison.Ordinal)) return -1;
            int end = line.IndexOf(',');
            return ClockSeconds((end < 0 ? line : line.Substring(0, end)).Substring("Duration:".Length).Trim());
        }

        private static double ClockSeconds(string value)
        {
            Match m = Timestamp.Match(value);
            int hours;
            if (!m.Success || !Int32.TryParse(m.Groups[1].Value, NumberStyles.None, Invariant, out hours))
                return -1;
            return hours * 3600.0 + Int32.Parse(m.Groups[2].Value, Invariant) * 60 +
                   Double.Parse(m.Groups[3].Value, Invariant);
        }
    }
}
