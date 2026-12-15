# Fetch the announced public installer. Never launch it or replace an existing file.
[CmdletBinding()]
param(
    [string]$Destination,
    [switch]$CheckOnly
)

$ErrorActionPreference = 'Stop'
if (!$Destination) { $Destination = Join-Path $PSScriptRoot '..\..' }
$folder = (Get-Item -LiteralPath $Destination -Force).FullName
if (!(Test-Path -LiteralPath $folder -PathType Container)) { throw 'Choose a download folder.' }

$repo = 'Reliant2099/RipStream'
$feed = 'https://raw.githubusercontent.com/Reliant2099/RipStream-Updates/main/versions.json'
$options = @{ UseBasicParsing = $true; TimeoutSec = 30; UserAgent = 'RipStream-Windows-Update' }
$index = Invoke-RestMethod -Uri $feed @options
$entry = $index.windows
# PowerShell 5.1 and 7 can parse the same JSON integer as Int32 or Int64.
if ($index.schema -ne 1 -or ($entry.build -isnot [int] -and $entry.build -isnot [long]) -or
    $entry.build -lt 1 -or $entry.build -gt [int]::MaxValue -or
    $entry.version -isnot [string] -or $entry.version -cnotmatch '\A[0-9]+(\.[0-9]+){1,3}\z' -or
    $entry.tag -isnot [string] -or $entry.tag -cnotmatch '\Awindows-[0-9][a-z0-9.-]{0,62}\z' -or
    $entry.tag.Contains('..') -or $entry.tag.EndsWith('.')) {
    throw 'No valid Windows update is listed.'
}

# The feed may select a preview. Only accept the exact file from this public release.
$tag = $entry.tag
$name = "RipStream-Setup-$($entry.version)-x64.exe"
$url = "https://github.com/$repo/releases/download/$tag/$name"
$release = Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/tags/$tag" @options
$assets = @($release.assets | Where-Object { $_.name -ceq $name })
if ($release.draft -isnot [bool] -or $release.draft -or $release.tag_name -cne $tag -or $assets.Count -ne 1 -or
    $assets[0].state -cne 'uploaded' -or $assets[0].browser_download_url -cne $url -or
    $assets[0].size -le 0 -or $assets[0].digest -cnotmatch '\Asha256:[0-9a-f]{64}\z') {
    throw 'Could not verify the Windows release details.'
}
$expected = $assets[0].digest.Substring(7)
$path = Join-Path $folder $name
Write-Host "Windows preview $($entry.version)"
Write-Host "SHA-256  $expected"
if (Test-Path -LiteralPath $path) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf) -or
        (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $expected) {
        throw 'A different file already exists with that name. Choose another folder.'
    }
    Write-Host 'This installer is already downloaded and verified.'
} elseif ($CheckOnly) {
    Write-Host $url
    return
} else {
    $temp = Join-Path $folder ('.ripstream-' + [Guid]::NewGuid().ToString('N') + '.part')
    try {
        Write-Host 'Downloading the installer...'
        Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 180 -OutFile $temp
        if ((Get-Item -LiteralPath $temp).Length -ne $assets[0].size -or
            (Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -ne $expected) {
            throw 'The download failed verification.'
        }
        [IO.File]::Move($temp, $path)
    } finally {
        if (Test-Path -LiteralPath $temp -PathType Leaf) { Remove-Item -LiteralPath $temp }
    }
}
Write-Host $path
Write-Host 'Close RipStream and run the verified installer to update.'
