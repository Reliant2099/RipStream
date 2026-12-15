# Offline checks for the public Windows download helper. No installer is run.
$ErrorActionPreference = 'Stop'
$helper = Join-Path $PSScriptRoot '..\Get-WindowsUpdate.ps1'
$work = Join-Path ([IO.Path]::GetTempPath()) ('RipStreamUpdate-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$sample = Join-Path $work 'sample'
$filename = 'RipStream-Setup-1.2.3-x64.exe'
$output = Join-Path $work $filename
$assetUrl = "https://github.com/Reliant2099/RipStream/releases/download/windows-123/$filename"
$calls = @{ downloads=0 }

function Invoke-RestMethod($Uri, $UseBasicParsing, $TimeoutSec, $UserAgent) {
    if ($Uri -ceq 'https://raw.githubusercontent.com/Reliant2099/RipStream-Updates/main/versions.json') {
        return @{schema=1; windows=$record}
    }
    if ($Uri -ceq 'https://api.github.com/repos/Reliant2099/RipStream/releases/tags/windows-123') {
        return $metadata
    }
    throw 'Unexpected metadata URL'
}

function Invoke-WebRequest($Uri, [switch]$UseBasicParsing, $TimeoutSec, $OutFile) {
    if ($Uri -cne $assetUrl) { throw 'Unexpected download URL' }
    $calls.downloads++
    Copy-Item -LiteralPath $sample -Destination $OutFile
}

function Confirm-Rejection([string]$Reason) {
    try { & $helper -Destination $work }
    catch {
        if ($_.Exception.Message -notlike "*$Reason*") { throw }
        return
    }
    throw "Expected rejection for $Reason"
}

try {
    [IO.File]::WriteAllText($sample, 'synthetic installer')
    $digest = 'sha256:' + (Get-FileHash -LiteralPath $sample).Hash.ToLowerInvariant()
    $record = @{tag='windows-123'; version='1.2.3'; build=1}
    $item = @{name=$filename; digest=$digest; state='uploaded'; browser_download_url=$assetUrl; size=(Get-Item $sample).Length}
    $metadata = @{tag_name='windows-123'; draft=$false; prerelease=$true; assets=@($item)}
    & $helper -Destination $work -CheckOnly
    if ($calls.downloads -or (Test-Path -LiteralPath $output)) { throw 'CheckOnly downloaded a file' }
    $record.tag = 'windows-1/other'
    Confirm-Rejection 'No valid Windows update'
    $record.tag = 'windows-123'
    $metadata.draft = $true
    Confirm-Rejection 'release details'
    $metadata.draft = $false
    $item.browser_download_url = 'https://example.invalid/setup.exe'
    Confirm-Rejection 'release details'
    $item.browser_download_url = $assetUrl
    if ($calls.downloads) { throw 'Unexpected download' }
    $item.digest = 'sha256:' + ('0' * 64)
    Confirm-Rejection 'failed verification'
    if ((Test-Path -LiteralPath $output) -or (Get-ChildItem -LiteralPath $work -Force -Filter '*.part')) {
        throw 'Failed download left a file'
    }
    $item.digest = $digest
    & $helper -Destination $work
    & $helper -Destination $work
    if ($calls.downloads -ne 2 -or (Get-FileHash -LiteralPath $output).Hash -ne $digest.Substring(7)) {
        throw 'Expected one failed download and one verified download'
    }
    [IO.File]::WriteAllText($output, 'keep this file')
    Confirm-Rejection 'already exists'
    if ([IO.File]::ReadAllText($output) -ne 'keep this file') { throw 'Existing file changed' }
    Write-Host 'PASS public preview selection, check-only, invalid releases, verification and existing files'
} finally {
    [IO.File]::Delete($sample)
    [IO.File]::Delete($output)
    [IO.Directory]::Delete($work)
}
