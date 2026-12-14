param([switch]$Offline)
$ErrorActionPreference='Stop'
$cache = Join-Path $PSScriptRoot 'local'
$curl = Join-Path $env:SystemRoot 'System32\curl.exe'
New-Item -ItemType Directory -Path $cache -Force | Out-Null
foreach ($row in Get-Content -LiteralPath "$PSScriptRoot\dependencies.lock") {
    if (!$row) { continue }
    $hash,$name,$url = $row -split ' ',3
    if ($hash -notmatch '^[a-f0-9]{64}$' -or $name -notmatch '^[A-Za-z0-9][A-Za-z0-9_.-]*\.(jar|aar)$' -or
        $url -notmatch '^https://(repo\.maven\.apache\.org/maven2|dl\.google\.com/dl/android/maven2)/') {
        throw 'Invalid test dependency lock file'
    }
    $file = Join-Path $cache $name
    if (!(Test-Path -LiteralPath $file)) {
        if ($Offline) { throw "Missing cached test dependency $name" }
        Write-Output "Fetching $name"
        $incoming = "$file.incoming"
        & $curl --disable --silent --fail --show-error --location --retry 2 --max-time 900 --proto '=https' --proto-redir '=https' --output $incoming $url
        if ($LASTEXITCODE) { throw "Download failed for $name" }
        if ((Get-FileHash -LiteralPath $incoming -Algorithm SHA256).Hash -ne $hash) { throw "Bad SHA-256 for $name" }
        Move-Item -LiteralPath $incoming -Destination $file
    }
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $hash) { throw "Bad SHA-256 for cached $name" }
}
Write-Output 'Verified the pinned test dependencies.'
