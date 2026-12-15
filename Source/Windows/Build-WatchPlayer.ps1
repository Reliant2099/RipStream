param([switch]$Offline, [switch]$CheckRuntime,
      [string]$Destination = "$PSScriptRoot\bin")
$ErrorActionPreference = 'Stop'
$version = '1.0.4370.26'
$hash = '1C0DACAC84B70109B3FD42F90C53A0BA942ABC3A87590D7A4E0CCD86E4A06CF4'
$package = Join-Path $PSScriptRoot "obj\WebView2-$version.nupkg"
$stage = Join-Path $PSScriptRoot 'obj\WatchPlayer'
New-Item -ItemType Directory -Force -Path $stage,$destination | Out-Null
if (!(Test-Path -LiteralPath $package -PathType Leaf)) {
    if ($Offline) { throw "WebView2 SDK $version is missing. Run this script once without -Offline." }
    $download = Join-Path $stage ([guid]::NewGuid().ToString('N') + '.nupkg')
    try {
        $url = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg"
        Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $download
        if ((Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash -ne $hash) { throw 'Unexpected WebView2 package hash.' }
        [IO.File]::Move($download, $package)
    } finally { if ([IO.File]::Exists($download)) { [IO.File]::Delete($download) } }
}
if ((Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -ne $hash) { throw 'Unexpected cached WebView2 package hash.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$files = @{
    'Microsoft.Web.WebView2.Core.dll' = 'lib/net462/Microsoft.Web.WebView2.Core.dll'
    'Microsoft.Web.WebView2.Wpf.dll' = 'lib/net462/Microsoft.Web.WebView2.Wpf.dll'
    'WebView2Loader.dll' = 'build/native/x64/WebView2Loader.dll'
    'WebView2-LICENSE.txt' = 'LICENSE.txt'
}
$zip = [IO.Compression.ZipFile]::OpenRead($package)
try {
    foreach ($name in $files.Keys) {
        [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($files[$name]), (Join-Path $stage $name), $true)
    }
} finally { $zip.Dispose() }
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$wpf = Join-Path $framework 'WPF'
$arguments = @('/nologo','/codepage:65001','/platform:x64','/optimize+','/r:System.Xaml.dll',
    "/r:$wpf\PresentationFramework.dll","/r:$wpf\PresentationCore.dll","/r:$wpf\WindowsBase.dll",
    "/r:$stage\Microsoft.Web.WebView2.Core.dll","/r:$stage\Microsoft.Web.WebView2.Wpf.dll",
    "$PSScriptRoot\WatchPlayer.cs","$PSScriptRoot\MediaNames.cs")
& $compiler /target:library "/out:$stage\RipStream.WatchPlayer.dll" @arguments
if ($LASTEXITCODE) { throw 'Watch player build failed.' }
& $compiler /target:exe "/out:$stage\WatchPlayerTests.exe" @arguments "$PSScriptRoot\tests\WatchPlayerTests.cs"
if ($LASTEXITCODE) { throw 'Watch player test build failed.' }
if ($CheckRuntime) { & "$stage\WatchPlayerTests.exe" --check-runtime }
else { & "$stage\WatchPlayerTests.exe" }
if ($LASTEXITCODE) { throw 'Watch player checks failed.' }
foreach ($name in @($files.Keys) + 'RipStream.WatchPlayer.dll') {
    Copy-Item -LiteralPath (Join-Path $stage $name) -Destination $destination -Force
}
