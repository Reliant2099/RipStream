param([switch]$Offline, [switch]$Install)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\WebpFiles.ps1"
$libraries = @(Get-WebPLibraries)
if ($Install) { Test-WebPLibraries -Libraries $libraries -AllowMissing }
$pack = Split-Path -Parent $PSScriptRoot
$deps = Join-Path $pack 'deps'
$stage = Join-Path $pack ('run-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Force -Path $deps,$stage,"$stage\ndk","$stage\out" | Out-Null

function Get-VerifiedArchive([string]$url,[string]$sha,[string]$name) {
    if (!$name) { $name = $url.Split('/')[-1] }
    $file = Join-Path $deps $name
    if (!(Test-Path -LiteralPath $file)) {
        if ($Offline) { throw "Missing $file" }
        $incoming = Join-Path $stage 'download'
        & "$env:SystemRoot\System32\curl.exe" --disable --silent --fail --show-error --location --retry 2 --max-time 1200 --proto '=https' --proto-redir '=https' --output $incoming $url
        if ($LASTEXITCODE -or (Get-FileHash -LiteralPath $incoming -Algorithm SHA256).Hash -ne $sha) {
            throw "Download or digest check failed for $url"
        }
        Move-Item -LiteralPath $incoming -Destination $file
    }
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $sha) { throw "Bad SHA-256 for $file" }
    return $file
}

$source = Get-VerifiedArchive 'https://storage.googleapis.com/downloads.webmproject.org/releases/webp/libwebp-1.6.0.tar.gz' 'e4ab7009bf0629fd11982d4c2aa83964cf244cffba7347ecd39019a9e38c4564'
$ndk = Get-VerifiedArchive 'https://dl.google.com/android/repository/android-ndk-r30-windows.zip' 'b830098aaf18b67a42eb831c404e15e5f2990a474f054ac145b0bc957ac6d729'
$aar = Get-VerifiedArchive 'https://repo.maven.apache.org/maven2/io/github/junkfood02/youtubedl-android/ffmpeg/0.18.1/ffmpeg-0.18.1.aar' '0a87ffa6cf912b0fe76c1a99b9107f543ee2f247935fae2c71f0822eb7bc5f49' 'ffmpeg.aar'
$tar = Join-Path $env:SystemRoot 'System32\tar.exe'
& $tar -xf $source -C $stage
if ($LASTEXITCODE) { throw 'Could not extract libwebp' }
$base = 'android-ndk-r30/toolchains/llvm/prebuilt/windows-x86_64'
$tools = @('bin/clang.exe','bin/ld.lld.exe','bin/llvm-nm.exe','bin/llvm-readelf.exe','bin/libwinpthread-1.dll','bin/libxml2.dll',
    'lib/clang/21/include','lib/clang/21/lib/linux/libclang_rt.builtins-aarch64-android.a','lib/clang/21/lib/linux/aarch64',
    'sysroot/usr/include','sysroot/usr/lib/aarch64-linux-android/29') | ForEach-Object { "$base/$_" }
& $tar -xf $ndk -C "$stage\ndk" --strip-components 5 @tools
if ($LASTEXITCODE) { throw 'Could not extract Android NDK' }
& $tar -xf $aar -C $stage 'jni/arm64-v8a/libffmpeg.zip.so'
if ($LASTEXITCODE) { throw 'Could not extract the pinned FFmpeg runtime' }
& $tar -xf "$stage\jni\arm64-v8a\libffmpeg.zip.so" -C $stage 'usr/lib/libwebp*.so' 'usr/lib/libsharpyuv.so'
if ($LASTEXITCODE) { throw 'Could not extract original libraries' }

$bin = "$stage\ndk\bin"
function Get-Exports([string]$path) {
    $symbols = & "$bin\llvm-nm.exe" -D --defined-only --format=posix $path
    if ($LASTEXITCODE -or !$symbols) { throw "Could not inspect exports in $path" }
    $symbols | ForEach-Object { ($_ -split ' ')[0,1] -join ' ' } | Sort-Object
}
function Get-Bindings([string]$path) {
    $dynamic = & "$bin\llvm-readelf.exe" -d $path
    if ($LASTEXITCODE) { throw "Could not inspect dependencies in $path" }
    $dynamic | ForEach-Object { if ($_ -match '\((NEEDED|SONAME)\).*\[([^\]]+)\]') { "$($Matches[1]) $($Matches[2])" } } | Sort-Object
}

function Build-WebPLibrary([string]$name, [string[]]$groups, [string[]]$links) {
    $sources = foreach ($group in $groups) {
        # Read the upstream ARM64 source groups, splitting SharpYUV into its own
        # library to match FFmpeg's original SONAMEs. Never evaluate make code.
        $section = [regex]::Match($makefile, "(?ms)^$($group)_srcs := (.*?)(?:\r?\n\r?\n)")
        if (!$section.Success) { throw "Missing source group $group" }
        [regex]::Matches($section.Groups[1].Value, '[A-Za-z0-9_/]+\.c\b') | ForEach-Object { $_.Value }
    }
    $file = "lib$name.so"
    $old = "$stage\usr\lib\$file"
    $new = "$stage\out\$file"
    $flags = @('--target=aarch64-linux-android29','-O3','-DNDEBUG','-fvisibility=hidden','-fPIC',
        '-DHAVE_MALLOC_H','-DHAVE_PTHREAD','-DWEBP_USE_THREAD','-DWEBP_SWAP_16BIT_CSP=1',
        '-D_FORTIFY_SOURCE=2','-fstack-protector-strong','-ffunction-sections','-fdata-sections',
        '-I.','-Isrc','-shared',"-Wl,-soname,$file",'-Wl,-z,max-page-size=16384,-z,relro,-z,now',
        '-Wl,--no-undefined,--gc-sections,--as-needed,--build-id=sha1,-s',"-L$stage\out")
    & "$bin\clang.exe" @flags @sources @links -o $new
    if ($LASTEXITCODE) { throw "Failed to build $file" }
    $expected = @(Get-Exports $old)
    $delta = Compare-Object $expected @(Get-Exports $new)
    if ($delta) { $delta | Format-Table; throw "Export mismatch in $file" }
    $delta = Compare-Object @(Get-Bindings $old) @(Get-Bindings $new)
    if ($delta) { $delta | Format-Table; throw "SONAME or dependency mismatch in $file" }
    Write-Output "$file matches all $($expected.Count) exports and dynamic library names."
    Get-FileHash -LiteralPath $new -Algorithm SHA256 | Format-List
}

Push-Location -LiteralPath "$stage\libwebp-1.6.0"
try {
    $makefile = [IO.File]::ReadAllText("$stage\libwebp-1.6.0\Android.mk").Replace('$(NEON)','c')
    $decoder = @('dec','dsp_dec','utils_dec')
    Build-WebPLibrary 'sharpyuv' @('sharpyuv') @('-lm')
    Build-WebPLibrary 'webp' ($decoder + @('enc','dsp_enc','utils_enc')) @('-lsharpyuv','-lm')
    Build-WebPLibrary 'webpdecoder' $decoder @()
    Build-WebPLibrary 'webpdemux' @('demux') @('-lwebp')
    Build-WebPLibrary 'webpmux' @('mux') @('-lwebp')
} finally { Pop-Location }
foreach ($lib in $libraries) {
    $name = $lib.Name
    if ((Get-FileHash -LiteralPath "$stage\usr\lib\$name" -Algorithm SHA256).Hash -ne $lib.Original -or
        (Get-FileHash -LiteralPath "$stage\out\$name" -Algorithm SHA256).Hash -ne $lib.Rebuilt) {
        throw "Rebuild differs from libraries.lock for $name"
    }
}
Write-Output "Verified rebuild in $stage\out"
if ($Install) {
    # Validate the whole set before installing any file. Never overwrite a local copy.
    Test-WebPLibraries -Libraries $libraries -AllowMissing
    [IO.Directory]::CreateDirectory("$PSScriptRoot\arm64-v8a") | Out-Null
    foreach ($lib in $libraries) {
        if (!(Test-Path -LiteralPath $lib.Path)) {
            [IO.File]::Copy("$stage\out\$($lib.Name)", $lib.Path, $false)
        }
    }
    Test-WebPLibraries -Libraries $libraries
    Write-Output 'Verified five local libraries in pack\webp\arm64-v8a.'
}
