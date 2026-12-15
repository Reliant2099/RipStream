# Run from the checkout root. Supply the same verified candidate used to build Setup.
# No installation actions. Only the clip supplied with the app is opened.
param([Parameter(Mandatory=$true)][string]$Candidate)
$ErrorActionPreference='Stop'
$dest=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs\RipStream'
$menu=Join-Path ([Environment]::GetFolderPath('Programs')) 'RipStream'
$key='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\RipStream.Desktop_is1'
$src=(Resolve-Path -LiteralPath (Join-Path $Candidate 'installed\RipStream')).Path
$un=(Get-ItemProperty -LiteralPath $key)
if ($un.DisplayVersion -ne [Reflection.AssemblyName]::GetAssemblyName("$src\RipStream.exe").Version.ToString(3) -or $un.UninstallString.Trim('"') -ne "$dest\unins000.exe" -or !(Test-Path -LiteralPath "$dest\unins000.exe")){throw 'uninstall record mismatch'}
$ws=New-Object -ComObject WScript.Shell
foreach ($pair in @(@("RipStream","RipStream.exe"),@("RipStream user manual","RipStream User Manual.html"))){
 $link=$ws.CreateShortcut((Join-Path $menu ($pair[0]+'.lnk')))
 if ($link.TargetPath -ne (Join-Path $dest $pair[1])) {throw "Wrong shortcut $($pair[0])"}
 "PASS $($pair[0]) shortcut"
}
if ((Get-FileHash -LiteralPath "$src\CONTENTS.sha256").Hash -ne (Get-FileHash -LiteralPath "$dest\CONTENTS.sha256").Hash) {throw 'inventory mismatch'}
if ((Get-FileHash -LiteralPath "$dest\RipStream.exe").Hash -ne (Get-FileHash -LiteralPath (Join-Path $Candidate 'bin\RipStream.exe')).Hash){throw 'Wrong installed build'}
$checked=0
foreach($line in (Get-Content -LiteralPath "$src\CONTENTS.sha256")){
 if ($line -notmatch '^([a-f0-9]{64})  (.+)$'){throw 'bad inventory record'}
 $expected=$Matches[1]; $name=$Matches[2]
 if ($name -match '\.\.|^[/\\]|:') {throw 'Invalid relative path'}
 if ((Get-FileHash -LiteralPath (Join-Path $dest $name)).Hash -ne $expected){throw "Mismatch $name"}
 $checked++
}
"PASS $checked installed files, inventory and uninstaller"
if ((Get-Content -LiteralPath "$dest\RipStream.install" -Raw).Trim() -ne 'RipStream.Desktop'){throw 'bad marker'}
'Protocol registered: ' + (Test-Path 'HKCU:\Software\Classes\cutroom')
'Desktop shortcut: ' + (Test-Path -LiteralPath (Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'RipStream.lnk'))
$work=Join-Path $env:TEMP ('RipStream-Installed-'+[guid]::NewGuid())
New-Item -ItemType Directory -Path $work | Out-Null
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf=Join-Path $framework WPF
$h="$work\InstalledSample.exe"
& "$framework\csc.exe" /nologo /codepage:65001 /platform:x64 /r:System.Xaml.dll "/r:$wpf\PresentationCore.dll" "/r:$wpf\PresentationFramework.dll" "/r:$wpf\WindowsBase.dll" "/out:$h" Source\Windows\tests\PlaylistReviewView.cs Source\Windows\tests\Guard.cs
if ($LASTEXITCODE) {throw 'Compile failed'}
& $h "$dest\RipStream.exe" "$work\results" (Resolve-Path Source\Windows\tests\fixtures\playlist-review.tsv).Path "$dest\Samples\Sample clip.mp4" --installed-sample
if ($LASTEXITCODE){throw 'Installed conversion did not pass'}
$media=@(Get-ChildItem "$work\results" -Recurse -File | Where-Object { $_.Extension -in '.mp3','.mp4' })
if ($media.Count -ne 2){throw 'Unexpected outputs'}
foreach ($item in $media) {
 $info=(& "$dest\tools\ffprobe.exe" -v error -show_entries format=duration:stream=codec_name,sample_rate,channels,width,height -of json $item.FullName | ConvertFrom-Json)
 $info | ConvertTo-Json -Depth 4 -Compress
 $mp4=$item.Extension -eq '.mp4'
 if($mp4){$length=3;if('h264' -notin $info.streams.codec_name -or 'aac' -notin $info.streams.codec_name){throw 'bad MP4'}}
 else {$length=5;if ('mp3' -notin $info.streams.codec_name){throw 'bad MP3'}}
 if ([Math]::Abs([double]$info.format.duration-$length) -gt 0.1){throw "wrong duration"}
 & "$dest\tools\ffmpeg.exe" -v error -xerror -i $item.FullName -f null -
 if($LASTEXITCODE){throw 'decode failed'}
}
"PASS MP3 and trimmed MP4 decoded"
"Temporary sample outputs under $work\results"
