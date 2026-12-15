using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Cutroom
{
    internal static class MediaNames
    {
        private static readonly Regex VideoLink = new Regex(
            @"\A(?:(?:https?:)?//)?(?<host>[a-z0-9.-]+)(?<path>/[^?#]*)" +
            @"(?:\?(?<query>[^#]*))?(?:#.*)?\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex VideoId = new Regex(@"\A[A-Za-z0-9_-]{11}\z");
        private static readonly Regex DeviceName = new Regex(
            @"\A(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|CLOCK\$|(?:COM|LPT)[0-9\u00b9\u00b2\u00b3]) *(?:\.|\z)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly char[] Invalid = Path.GetInvalidFileNameChars();

        // Only the video ID crosses the boundary into the downloader's URL.
        public static string YouTube(string text)
        {
            if (String.IsNullOrWhiteSpace(text)) return null;
            text = text.Trim();
            foreach (char c in text)
                if (Char.IsWhiteSpace(c) || Char.IsControl(c) || c == '\\') return null;

            Match link = VideoLink.Match(text);
            if (!link.Success) return null;
            string host = link.Groups["host"].Value.ToLowerInvariant();
            string path = link.Groups["path"].Value.Substring(1);
            if (path.EndsWith("/", StringComparison.Ordinal))
                path = path.Substring(0, path.Length - 1);

            string id = null;
            if (host == "youtu.be" || host == "www.youtu.be")
                id = path;
            else if (host == "studio.youtube.com")
            {
                string[] parts = path.Split('/');
                if (parts.Length != 3 || parts[0] != "video" || parts[2] != "edit") return null;
                id = parts[1];
            }
            else
            {
                bool embedOnly = host == "youtube-nocookie.com" || host == "www.youtube-nocookie.com";
                if (!embedOnly && host != "youtube.com" && host != "www.youtube.com" &&
                    host != "m.youtube.com" && host != "music.youtube.com") return null;
                if (path == "watch" && !embedOnly)
                {
                    foreach (string pair in link.Groups["query"].Value.Split('&'))
                    {
                        if (!pair.StartsWith("v=", StringComparison.Ordinal)) continue;
                        if (id != null) return null;
                        id = Uri.UnescapeDataString(pair.Substring(2));
                    }
                }
                else
                {
                    string[] parts = path.Split('/');
                    if (parts.Length != 2) return null;
                    if (parts[0] != "embed" && (embedOnly ||
                        (parts[0] != "shorts" && parts[0] != "live" && parts[0] != "v"))) return null;
                    id = parts[1];
                }
            }
            return id != null && VideoId.IsMatch(id)
                ? "https://www.youtube.com/watch?v=" + id : null;
        }

        public static string SafeTitle(string title)
        {
            StringBuilder clean = new StringBuilder();
            title = title ?? "";
            for (int i = 0; i < title.Length; i++)
            {
                char c = title[i];
                if (Char.IsSurrogatePair(title, i))
                    clean.Append(c).Append(title[++i]);
                else if (Char.IsSurrogate(c) || (c >= '\u202a' && c <= '\u202e') ||
                         (c >= '\u2066' && c <= '\u2069'))
                    continue;
                else if (Char.IsWhiteSpace(c) || Char.IsControl(c) || Array.IndexOf(Invalid, c) >= 0)
                {
                    if (clean.Length > 0 && clean[clean.Length - 1] != ' ') clean.Append(' ');
                }
                else clean.Append(c);
            }
            return Fit(clean.ToString().Trim('.', ' '), 120);
        }

        private static string Fit(string stem, int limit)
        {
            if (limit < 1) throw new PathTooLongException("Choose a shorter output folder path.");
            if (stem.Length > limit)
            {
                int n = Char.IsHighSurrogate(stem[limit - 1]) ? limit - 1 : limit;
                stem = stem.Substring(0, n).TrimEnd('.', ' ');
            }
            if (stem.Length == 0) return "Untitled".Substring(0, Math.Min(limit, 8));
            if (DeviceName.IsMatch(stem)) return Fit("_" + stem, limit);
            return stem;
        }

        public static string Publish(string tempFile, string outputFolder, string title, string extension)
        {
            if (extension != ".mp3" && extension != ".mp4" && extension != ".mkv" && extension != ".webm" &&
                extension != ".m4a" && extension != ".opus" && extension != ".mka")
                throw new ArgumentException("Unsupported media extension.", "extension");
            string folder = Path.GetFullPath(outputFolder);
            string stem = SafeTitle(title);
            // Reserve space for the directory separator, suffix and extension under MAX_PATH.
            int space = 259 - (Path.Combine(folder, "x").Length - 1) - extension.Length;
            for (int i = 1; ; i++)
            {
                string suffix = i == 1 ? "" : " (" + i.ToString(CultureInfo.InvariantCulture) + ")";
                string path = Path.Combine(folder, Fit(stem, space - suffix.Length) + suffix + extension);
                if (File.Exists(path) || Directory.Exists(path)) continue;
                try
                {
                    // Same-volume File.Move also protects against a racing second conversion.
                    File.Move(tempFile, path);
                    return path;
                }
                catch (IOException ex)
                {
                    int code = ex.HResult & 0xffff;
                    if (code != 80 && code != 183) throw;
                }
            }
        }
    }
}
