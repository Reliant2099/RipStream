param([string]$Destination = "$PSScriptRoot\bin", [string]$BuildDir = "$PSScriptRoot\obj")
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$wpf = Join-Path $framework 'WPF'
New-Item -ItemType Directory -Force -Path $Destination, $BuildDir | Out-Null
$common = @('/nologo','/platform:x64','/codepage:65001','/optimize+','/r:System.Xaml.dll','/r:System.Web.Extensions.dll',
    "/r:$wpf\PresentationFramework.dll","/r:$wpf\PresentationCore.dll","/r:$wpf\WindowsBase.dll","/resource:$PSScriptRoot\Main.xaml,Cutroom.Main.xaml")
$source = @('Cutroom.cs','FolderPicker.cs','Conversion.cs','MediaNames.cs','SocialLink.cs','ShareResolver.cs','Encoder.cs','Runner.cs','LoginSession.cs','SignInDialog.cs') | ForEach-Object {Join-Path $PSScriptRoot $_}
$source += @('CollectionLink.cs','BrowserRegistration.cs','BrowserProfile.cs','Batch.cs','BatchStore.cs','BatchDialog.cs') | ForEach-Object {Join-Path $PSScriptRoot $_}
$source += @('PlaylistReview.cs','PlaylistReviewStore.cs','PlaylistReviewDialog.cs','MusicPlaylist.cs','MusicBrainzVideos.cs','WatchNow.cs') | ForEach-Object {Join-Path $PSScriptRoot $_}
$source += @('ReleaseCheck.cs','UpdateBar.cs') | ForEach-Object {Join-Path $PSScriptRoot $_}
$common += '/r:System.Net.Http.dll'
$common += "/resource:$PSScriptRoot\PlaylistReviewDialog.xaml,Cutroom.PlaylistReviewDialog.xaml"
$common += "/resource:$PSScriptRoot\Batch.xaml,Cutroom.Batch.xaml"
& $csc @common /target:exe /main:Inspect "/out:$BuildDir\Inspect.exe" @source "$PSScriptRoot\Inspect.cs"
if ($LASTEXITCODE) { throw 'Preview build failed' }
& "$BuildDir\Inspect.exe" $BuildDir
if ($LASTEXITCODE) { throw 'Could not render the main window' }
& $csc @common /target:winexe "/out:$Destination\RipStream.exe" "/win32icon:$BuildDir\RipStream.ico" "/win32manifest:$PSScriptRoot\app.manifest" @source
if ($LASTEXITCODE) { throw 'Build failed' }
Get-Item -LiteralPath "$Destination\RipStream.exe" | Select-Object FullName,Length

