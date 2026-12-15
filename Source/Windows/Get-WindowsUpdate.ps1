# Get the newest private Windows ZIP without replacing or launching any app.
[CmdletBinding()]
param(
    [string]$Destination,
    [switch]$CheckOnly
)

$ErrorActionPreference = 'Stop'

function Get-RipStreamDigest([string]$FilePath) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $stream = [IO.File]::OpenRead($FilePath)
        try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
        finally { $stream.Dispose() }
    } finally { $sha.Dispose() }
}

$repo = 'Reliant2099/RipStream'
if (!$Destination) { $Destination = Join-Path $PSScriptRoot '..\..' }
$folder = (Resolve-Path -LiteralPath $Destination).Path
$portable = Join-Path $PSScriptRoot 'obj\github-cli-2.107.0\bin\gh.exe'
if ((Test-Path -LiteralPath $portable -PathType Leaf) -and
    (Get-RipStreamDigest $portable) -eq '76f889ffbbae5ea459b92e11208bcf1d88a60f915655b5c39100e4033d900cf3') {
    $cli = $portable
} else {
    $cli = (Get-Command gh.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
}
if (!$cli) { throw 'GitHub CLI unavailable. Use the release page to download the ZIP.' }

$releases = & $cli api --hostname github.com "repos/$repo/releases?per_page=100"
if ($LASTEXITCODE -ne 0) { throw 'Could not read private releases. Check GitHub sign-in.' }
$release = ($releases | ConvertFrom-Json) |
    Where-Object { !$_.draft -and !$_.prerelease -and $_.tag_name -cmatch '^windows-[0-9][0-9a-z.-]*$' } |
    Sort-Object published_at -Descending | Select-Object -First 1
if (!$release) { throw 'No published Windows release found.' }
$assets = @($release.assets | Where-Object {
    $_.state -eq 'uploaded' -and $_.name -cmatch '^RipStream-Windows-x64-[0-9][a-z0-9.-]*\.zip$'
})
if ($assets.Count -ne 1 -or $assets[0].digest -notmatch '^sha256:[0-9a-f]{64}$') {
    throw 'The release needs one Windows ZIP with a SHA-256 checksum.'
}
$asset = $assets[0]
$path = Join-Path $folder $asset.name
$expected = $asset.digest.Substring(7)
Write-Host "Latest Windows download   $($asset.name)"
if (Test-Path -LiteralPath $path) {
    if ((Get-RipStreamDigest $path) -ne $expected) {
        throw 'The existing ZIP has a different checksum. Left it untouched.'
    }
    Write-Host 'You already have this verified ZIP.'
} elseif ($CheckOnly) {
    Write-Host 'This ZIP is available for download.'
    return
} else {
    $temp = Join-Path $folder ('.ripstream-' + [Guid]::NewGuid().ToString('N') + '.part')
    try {
        Write-Host 'Downloading and checking the ZIP...'
        & $cli release download $release.tag_name --repo "github.com/$repo" --pattern $asset.name --output $temp
        if ($LASTEXITCODE -ne 0 -or (Get-RipStreamDigest $temp) -ne $expected) {
            throw 'The download failed verification.'
        }
        [IO.File]::Move($temp, $path)
    } finally {
        if (Test-Path -LiteralPath $temp -PathType Leaf) { Remove-Item -LiteralPath $temp }
    }
}
Write-Host $path
Write-Host 'To install, close RipStream and extract the whole ZIP to a new folder.'
Write-Host 'Open RipStream\RipStream.exe there. Keep the old folder until you have tested the new version.'
