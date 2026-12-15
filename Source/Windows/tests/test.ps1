param([string]$ToolsPath = "")
$ErrorActionPreference = 'Stop'
$src = Split-Path -Parent $PSScriptRoot
$tests = Join-Path $src 'obj\tests'
if (!$ToolsPath) { $ToolsPath = Join-Path $src 'bin\tools' }
$ToolsPath = (Resolve-Path -LiteralPath $ToolsPath).Path
New-Item -ItemType Directory -Force -Path $tests | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$files = @('Conversion.cs','Runner.cs','Encoder.cs','MediaNames.cs','SocialLink.cs','ShareResolver.cs','LoginSession.cs') | ForEach-Object {Join-Path $src $_}
$files += @('CollectionLink.cs','BrowserProfile.cs','Batch.cs','BatchStore.cs') | ForEach-Object {Join-Path $src $_}
Push-Location -LiteralPath $tests
try {
    foreach ($suite in 'ReleaseTests','NameTests','SocialTests','LoginTests','AccessTests','CollectionTests','BrowserTests','RegistrationTests','StoreTests','EngineCheck','CopyTests','QueueTests','PlaylistReviewTests','MusicPlaylistTests','MusicBrainzVideoTests','LocalQueueTests') {
        $exe = Join-Path $tests "$suite.exe"
        $inputs = switch ($suite) {
            'ReleaseTests' { '/r:System.Net.Http.dll'; Join-Path $src 'ReleaseCheck.cs' }
            'RegistrationTests' { Join-Path $src 'BrowserRegistration.cs' }
            'NameTests' { Join-Path $src 'MediaNames.cs' }
            'SocialTests' { @('MediaNames.cs','SocialLink.cs','ShareResolver.cs') | ForEach-Object { Join-Path $src $_ } }
            { $_ -in 'CollectionTests','BrowserTests' } { @('CollectionLink.cs','SocialLink.cs','MediaNames.cs') | ForEach-Object { Join-Path $src $_ } }
            'StoreTests' { @('MediaNames.cs','BatchStore.cs') | ForEach-Object { Join-Path $src $_ } }
            'PlaylistReviewTests' { @('MediaNames.cs','PlaylistReview.cs','PlaylistReviewStore.cs') | ForEach-Object { Join-Path $src $_ } }
            'MusicPlaylistTests' { @('MediaNames.cs','PlaylistReview.cs','MusicPlaylist.cs') | ForEach-Object { Join-Path $src $_ } }
            'MusicBrainzVideoTests' { '/r:System.Net.Http.dll'; @('MediaNames.cs','PlaylistReview.cs','MusicBrainzVideos.cs') | ForEach-Object { Join-Path $src $_ } }
            default { $files }
        }
        & $csc /nologo /platform:x64 /codepage:65001 /define:CUTROOM_TESTS /r:System.Web.Extensions.dll "/out:$exe" $inputs "$PSScriptRoot\$suite.cs"
        if ($LASTEXITCODE) { throw "Compilation failed for $suite" }
        if ($suite -in 'EngineCheck','CopyTests','LocalQueueTests') { & $exe $ToolsPath }
        elseif ($suite -eq 'PlaylistReviewTests') { & $exe (Join-Path $PSScriptRoot 'fixtures\playlist-review.tsv') }
        else { & $exe }
        if ($LASTEXITCODE) { throw "$suite failed" }
    }
} finally { Pop-Location }

