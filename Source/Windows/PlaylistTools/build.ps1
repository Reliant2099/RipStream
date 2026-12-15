param([switch]$Test)
$ErrorActionPreference = 'Stop'
$src = Split-Path $PSScriptRoot -Parent
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$wpf = Join-Path $framework 'WPF'
$dest = Join-Path $src 'bin'
$work = Join-Path $src 'obj\PlaylistTools'
New-Item -ItemType Directory -Force -Path $dest, $work | Out-Null
$common = @('/nologo','/platform:x64','/codepage:65001','/optimize+','/r:System.Xaml.dll','/r:System.Web.Extensions.dll',
    '/r:System.Net.Http.dll','/r:System.Xml.dll',"/r:$wpf\PresentationFramework.dll","/r:$wpf\PresentationCore.dll",
    "/r:$wpf\WindowsBase.dll","/win32manifest:$src\app.manifest")
$shared = @("$src\MediaNames.cs","$src\PlaylistReview.cs","$src\MusicPlaylist.cs","$PSScriptRoot\ApiHttp.cs")
$reader = @("$PSScriptRoot\AppleReader.cs","$PSScriptRoot\SpotifyReader.cs","$PSScriptRoot\ReaderWindow.cs",
    "/resource:$PSScriptRoot\ReaderWindow.xaml,Cutroom.ReaderWindow.xaml")
$matches = @("$PSScriptRoot\VideoSearch.cs","$PSScriptRoot\MatchQueue.cs","$PSScriptRoot\MatchesWindow.cs",
    "/resource:$PSScriptRoot\MatchesWindow.xaml,Cutroom.MatchesWindow.xaml")
& $csc @common /target:winexe /define:READER "/out:$dest\PlaylistReader.exe" @shared @reader
if ($LASTEXITCODE) { throw 'Playlist reader build failed' }
& $csc @common /target:winexe /define:MATCHES "/out:$dest\PlaylistMatches.exe" @shared @matches
if ($LASTEXITCODE) { throw 'Playlist matches build failed' }
if ($Test) {
    $tests = @('AppleReaderTests.cs','SpotifyReaderTests.cs','VideoSearchTests.cs','ToolTests.cs') |
        ForEach-Object { Join-Path $PSScriptRoot $_ }
    & $csc @common /target:exe /define:READER,MATCHES /main:Cutroom.ToolTests "/out:$work\ToolTests.exe" @shared @reader @matches @tests
    if ($LASTEXITCODE) { throw 'Playlist tests build failed' }
    & "$work\ToolTests.exe" "$src\tests\fixtures" $work
    if ($LASTEXITCODE) { throw 'Playlist tests failed' }
}
