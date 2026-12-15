# Both the source rebuild and the APK build use the same five pinned inputs.
function Get-WebPLibraries {
    $expected = @('libsharpyuv.so','libwebp.so','libwebpdecoder.so','libwebpdemux.so','libwebpmux.so')
    $seen = @{}
    foreach ($row in Get-Content -LiteralPath "$PSScriptRoot\libraries.lock") {
        $original,$rebuilt,$name = $row -split ' '
        if ($original -cnotmatch '^[a-f0-9]{64}$' -or $rebuilt -cnotmatch '^[a-f0-9]{64}$' -or
            $name -cnotin $expected -or $seen.ContainsKey($name)) {
            throw 'Invalid entry in pack\webp\libraries.lock.'
        }
        $seen[$name] = $true
        [pscustomobject]@{
            Name = $name
            Original = $original
            Rebuilt = $rebuilt
            Path = Join-Path $PSScriptRoot "arm64-v8a\$name"
        }
    }
    if ($seen.Count -ne $expected.Count) { throw 'Incomplete pack\webp\libraries.lock.' }
}

function Test-WebPLibraries($Libraries, [switch]$AllowMissing) {
    $command = 'From Source\Android run & .\pack\webp\Rebuild.ps1 -Install'
    foreach ($lib in $Libraries) {
        if (!(Test-Path -LiteralPath $lib.Path)) {
            if ($AllowMissing) { continue }
            throw "Missing $($lib.Name). $command"
        }
        if (!(Test-Path -LiteralPath $lib.Path -PathType Leaf) -or
            (Get-FileHash -LiteralPath $lib.Path -Algorithm SHA256).Hash -ne $lib.Rebuilt) {
            throw "Unexpected local file. Move it aside first: $($lib.Path). $command"
        }
    }
}
