# Online test is opt-in. It sends only one well-known title and artist to MusicBrainz.
param([switch]$PublicSong, [string]$AppPath)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (!$AppPath) { $AppPath = Join-Path $root 'bin\RipStream.exe' }
if (!(Test-Path -LiteralPath $AppPath -PathType Leaf)) { throw "Missing RipStream executable at $AppPath" }
$app = (Resolve-Path -LiteralPath $AppPath).Path
$appFolder = Split-Path -Parent $app
$sample = Join-Path $appFolder 'Samples\Sample clip.mp4'
if (!(Test-Path -LiteralPath $sample -PathType Leaf)) { $sample = Join-Path $root '..\..\Apps\Windows\Sample clip.mp4' }
if (!$PublicSong) {
    foreach ($path in @($sample, (Join-Path $appFolder 'tools\ffmpeg.exe'), (Join-Path $appFolder 'tools\ffprobe.exe'))) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing UI test input at $path" }
    }
}
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$wpf = Join-Path $framework 'WPF'
$out = Join-Path $root 'obj\ui'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$suites = if ($PublicSong) { 'PlaylistReviewView' } else { 'UpdateView','WatchRouting','SignInView','QueueView','HandoffView','PlaylistReviewView' }
foreach ($suite in $suites) {
    $exe = Join-Path $out "$suite.exe"
    & $csc /nologo /codepage:65001 /platform:x64 /r:System.Xaml.dll "/r:$wpf\PresentationCore.dll" "/r:$wpf\PresentationFramework.dll" "/r:$wpf\WindowsBase.dll" "/out:$exe" "$PSScriptRoot\$suite.cs" "$PSScriptRoot\Guard.cs"
    if ($LASTEXITCODE) { throw "Compilation failed for $suite" }
    $fixtures = Join-Path $out $suite
    if ($suite -eq 'PlaylistReviewView') {
        $mode = @()
        if ($PublicSong) { $mode += '--public-song' }
        & $exe $app $fixtures (Join-Path $PSScriptRoot 'fixtures\playlist-review.tsv') $sample @mode
    } else { & $exe $app $fixtures }
    if ($LASTEXITCODE) { throw "UI checks failed for $suite" }
}
