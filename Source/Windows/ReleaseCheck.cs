using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Cutroom
{
    internal sealed class ReleaseCheck
    {
        // Build numbers increase independently on each platform.
        internal const int Build = 3;
        internal const string Feed = "https://raw.githubusercontent.com/Reliant2099/RipStream-Updates/main/versions.json";
        internal const string Releases = "https://github.com/Reliant2099/RipStream/releases";
        const int MaxBytes = 16384;
        internal readonly string Version, Tag;
        internal readonly int Number;
        internal bool Available { get { return Number > Build; } }
        internal string Page { get { return Available ? Releases + "/tag/" + Tag : Releases; } }

        ReleaseCheck(int number, string version, string tag)
        {
            Number = number;
            Version = version;
            Tag = tag;
        }

        static object Field(Dictionary<string,object> map, string name)
        {
            object value;
            return map != null && map.TryGetValue(name, out value) ? value : null;
        }

        internal static ReleaseCheck Parse(string json)
        {
            if (String.IsNullOrEmpty(json) || Encoding.UTF8.GetByteCount(json) > MaxBytes)
                throw new InvalidDataException();
            var reader = new JavaScriptSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 8 };
            var root = reader.DeserializeObject(json) as Dictionary<string,object>;
            if (!Object.Equals(Field(root, "schema"), 1)) throw new InvalidDataException();
            var entry = Field(root, "windows");
            if (entry == null) return new ReleaseCheck(0, null, null);
            var windows = entry as Dictionary<string,object>;
            var number = Field(windows, "build");
            var tag = Field(windows, "tag") as string;
            var version = Field(windows, "version") as string;
            if (!(number is int) || (int)number <= 0 ||
                !Regex.IsMatch(version ?? "", @"\A[0-9]{1,4}(\.[0-9]{1,4}){1,3}\z") ||
                !Regex.IsMatch(tag ?? "", @"\Awindows-[0-9][a-z0-9.-]{0,62}\z") ||
                tag.Contains("..") || tag.EndsWith(".", StringComparison.Ordinal))
                throw new InvalidDataException();
            return new ReleaseCheck((int)number, version, tag);
        }

        internal static async Task<string> Fetch()
        {
            try { return await FetchIndex().ConfigureAwait(false); }
            catch (HttpRequestException) { }
            catch (TaskCanceledException) { }
            catch (InvalidDataException) { }
            // A private installation can opt into the already authenticated CLI.
            // No token is read by RipStream and no sign-in prompt is allowed.
            return await FetchPrivateIndex().ConfigureAwait(false);
        }

        static async Task<string> FetchIndex()
        {
            using (var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            using (var client = new HttpClient(handler) {
                Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = MaxBytes })
            using (var response = await client.GetAsync(Feed).ConfigureAwait(false))
            {
                if (response.StatusCode != HttpStatusCode.OK) throw new InvalidDataException();
                return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
        }

        internal static async Task<string> FetchPrivateIndex()
        {
            // Only run the verified portable CLI explicitly placed beside the app.
            // Never search the current working directory or PATH for executables.
            var folder = Path.GetDirectoryName(typeof(ReleaseCheck).Assembly.Location);
            var cli = Path.Combine(folder, "Optional", "gh.exe");
            using (var file = File.OpenRead(cli))
            using (var sha = SHA256.Create())
            {
                if (BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "") !=
                    "76F889FFBBAE5EA459B92E11208BCF1D88A60F915655B5C39100E4033D900CF3")
                    throw new InvalidDataException();
                var info = new ProcessStartInfo(cli,
                    "api --hostname github.com repos/Reliant2099/RipStream/contents/updates/versions.json --jq .content") {
                    UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                info.EnvironmentVariables["GH_PROMPT_DISABLED"] = "1";
                info.EnvironmentVariables["GH_NO_UPDATE_NOTIFIER"] = "1";
                using (var proc = Process.Start(info))
                {
                    proc.BeginErrorReadLine();
                    var content = proc.StandardOutput.ReadToEndAsync();
                    if (!proc.WaitForExit(8000))
                    {
                        proc.Kill();
                        throw new TimeoutException();
                    }
                    if (proc.ExitCode != 0) throw new IOException();
                    var encoded = await content.ConfigureAwait(false);
                    if (encoded.Length > MaxBytes * 2) throw new InvalidDataException();
                    return Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
                }
            }
        }

        // A null result means verification failed, never that this build is current.
        internal static async Task<ReleaseCheck> Read(string cache, bool manual, Func<Task<string>> fetch)
        {
            if (!manual)
            {
                try {
                    var file = new FileInfo(cache);
                    var age = DateTime.UtcNow - file.LastWriteTimeUtc;
                    if (file.Exists && age >= TimeSpan.Zero && age < TimeSpan.FromDays(1) && file.Length <= MaxBytes)
                    {
                        if (file.Length != 0) return Parse(File.ReadAllText(cache));
                        if (age < TimeSpan.FromHours(1)) return null;
                    }
                } catch (Exception) { /* A bad or missing cache should trigger a fresh check. */ }
            }
            string json = "";
            ReleaseCheck result = null;
            try {
                string downloaded = await fetch().ConfigureAwait(false);
                result = Parse(downloaded);
                json = downloaded;
            } catch (Exception) { /* Offline or invalid feed. Allow manual retry. */ }
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(cache));
                File.WriteAllText(cache, json, new UTF8Encoding(false));
            } catch (Exception) { /* Checking works with a read-only profile. */ }
            return result;
        }
    }
}
