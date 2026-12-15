# Opt-in live check. Run only against a trusted, verified Windows candidate.
# .\tests\verify_update.ps1 -AppPath C:\QA\RipStream\RipStream.exe
# Use -RequireCurrent after the matching feed is published and propagated.
param(
    [Parameter(Mandatory=$true)][string]$AppPath,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedSha256,
    [switch]$RequireCurrent
)
$ErrorActionPreference = 'Stop'
$app = Get-Item -LiteralPath $AppPath
if ($app.Name -ine 'RipStream.exe' -or $app.FullName.StartsWith('\\') -or
    $app.Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw 'Supply the local, trusted RipStream.exe, not the installer.'
}
if (!$ExpectedSha256) {
    $inventory = Join-Path $app.DirectoryName 'CONTENTS.sha256'
    $rows = @(Get-Content -LiteralPath $inventory | Where-Object { $_ -match '^[0-9a-f]{64}  RipStream\.exe$' })
    if ($rows.Count -ne 1) { throw 'Expected one RipStream.exe hash in the verified inventory.' }
    $ExpectedSha256 = $rows[0].Substring(0,64)
}

# Match the application's target framework in a separate process. PowerShell's
# network settings can hide a missing TargetFrameworkAttribute in the EXE.
$source = @'
using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Threading.Tasks;

[assembly: TargetFramework(".NETFramework,Version=v4.8")]

internal static class UpdateProbe {
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    static void Check(bool ok, string message) {
        if (!ok) throw new InvalidDataException(message);
    }

    static int Main(string[] args) {
        try {
            byte[] image = File.ReadAllBytes(args[0]);
            using (var sha = SHA256.Create()) {
                string digest = BitConverter.ToString(sha.ComputeHash(image)).Replace("-", "");
                Check(String.Equals(digest, args[1], StringComparison.OrdinalIgnoreCase), "EXE checksum mismatch");
            }
            var app = Assembly.Load(image);
            var target = app.GetCustomAttribute<TargetFrameworkAttribute>();
            Check(target != null && target.FrameworkName == ".NETFramework,Version=v4.8" &&
                target.FrameworkName == AppDomain.CurrentDomain.SetupInformation.TargetFrameworkName,
                "RipStream and the probe must both target .NET Framework 4.8");
            var tls = ServicePointManager.SecurityProtocol;
            Check(tls == SecurityProtocolType.SystemDefault || (tls & SecurityProtocolType.Tls12) != 0,
                "Legacy TLS defaults in the probe process");
            Console.WriteLine("PASS verified EXE, {0}, TLS {1}", target.FrameworkName, tls);

            var type = app.GetType("Cutroom.ReleaseCheck", true);
            int installed = (int)type.GetField("Build", Static).GetRawConstantValue();
            string localVersion = app.GetName().Version.ToString(3);
            Check((string)type.GetField("Feed", Static).GetRawConstantValue() ==
                "https://raw.githubusercontent.com/Reliant2099/RipStream-Updates/main/versions.json",
                "Unexpected public feed URL");
            // Use only the actual public downloader. Do not run the app entry point,
            // its settings code, or the optional authenticated GitHub CLI fallback.
            var fetch = (Func<Task<string>>)Delegate.CreateDelegate(typeof(Func<Task<string>>),
                type.GetMethod("FetchIndex", Static));
            string cache = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-feed.json");
            var read = type.GetMethod("Read", Static);
            Func<bool,Func<Task<string>>,object> checkFeed = (manual, get) => {
                var task = (Task)read.Invoke(null, new object[] {cache, manual, get});
                task.GetAwaiter().GetResult();
                return task.GetType().GetProperty("Result").GetValue(task);
            };
            int requests = 0;
            Func<Task<string>> request = async () => {
                requests++;
                try { return await fetch(); }
                catch (Exception error) {
                    var failure = error.GetBaseException() as WebException;
                    Console.Error.WriteLine("Public feed request failed ({0})",
                        failure == null ? error.GetBaseException().GetType().Name : failure.Status.ToString());
                    throw;
                }
            };
            File.WriteAllText(cache, ""); // simulate a recent failed update check
            object result = checkFeed(true, request);
            Check(result != null && requests == 1 && new FileInfo(cache).Length > 0,
                "Public feed request or validation failed during manual retry");
            int remote = (int)type.GetField("Number", Instance).GetValue(result);
            string remoteVersion = (string)type.GetField("Version", Instance).GetValue(result);
            bool newer = (bool)type.GetProperty("Available", Instance).GetValue(result);
            Check(remote > 0 && newer == (remote > installed), "Missing Windows record or wrong update decision");
            Check(remote != installed || remoteVersion == localVersion,
                "The live Windows build number matches but its version does not");
            Check((string)type.GetProperty("Page", Instance).GetValue(result) ==
                "https://reliant2099.github.io/RipStream-Site/#windows", "Unexpected update destination");
            object cached = checkFeed(false, () => { requests++; throw new Exception("Unexpected second request"); });
            Check(cached != null && requests == 1 &&
                (int)type.GetField("Number", Instance).GetValue(cached) == remote,
                "Cached startup check did not reuse the verified public feed");
            Console.WriteLine("PASS retry and cached startup. Local {0} ({1}), feed {2} ({3}). {4}",
                localVersion, installed, remoteVersion, remote, newer ? "Update available" :
                remote < installed ? "Candidate ahead of feed" : "Up to date");
            if (args[2] == "exact") Check(remote == installed && remoteVersion == localVersion,
                "Feed does not match the candidate version and build");
            return 0;
        } catch (Exception error) {
            Console.Error.WriteLine(error.GetBaseException().Message);
            return 1;
        }
    }
}
'@
$work = Join-Path ([IO.Path]::GetTempPath()) ('RipStreamFeed-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $probe = Join-Path $work 'UpdateProbe.exe'
    $file = Join-Path $work 'UpdateProbe.cs'
    [IO.File]::WriteAllText($file, $source)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /platform:x64 /optimize+ /codepage:65001 "/out:$probe" $file
    if ($LASTEXITCODE) { throw 'Probe compilation failed.' }
    $mode = if ($RequireCurrent) { 'exact' } else { 'compare' }
    & $probe $app.FullName $ExpectedSha256 $mode
    if ($LASTEXITCODE) { throw 'The public Windows update check failed.' }
} finally {
    foreach ($name in 'UpdateProbe.cs','UpdateProbe.exe','test-feed.json') {
        [IO.File]::Delete((Join-Path $work $name))
    }
    [IO.Directory]::Delete($work)
}
