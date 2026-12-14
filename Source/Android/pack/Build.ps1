param(
    [string]$Project = (Join-Path $PSScriptRoot '..\project'),
    [string]$JavaHome = $env:JAVA_HOME,
    [switch]$Unsigned,
    [switch]$Offline
)
$ErrorActionPreference = 'Stop'
$pack = $PSScriptRoot
$deps = Join-Path $pack 'deps'
$stage = Join-Path $pack ('run-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
$main = (Resolve-Path -LiteralPath (Join-Path $Project 'app\src\main')).Path
$out = Join-Path $pack 'RipStream.apk'
$builtApk = Join-Path $stage 'verified.apk'
if ($Unsigned) {
    $out = Join-Path $pack 'RipStream-unsigned.apk'
    $builtApk = Join-Path $stage 'unsigned.apk'
}
$manifest = Join-Path $main 'AndroidManifest.xml'
$yt = Join-Path $main 'res\raw\ytdlp'
if (!(Test-Path -LiteralPath $manifest)) { throw 'Missing app manifest' }
if (!$JavaHome -or !(Test-Path -LiteralPath "$JavaHome\bin\javac.exe")) {
    throw 'Use -JavaHome with the path to a local 64-bit OpenJDK 17 installation.'
}
$jdk = (Resolve-Path -LiteralPath "$JavaHome\bin").Path
$tar = Join-Path $env:SystemRoot 'System32\tar.exe'
$curl = Join-Path $env:SystemRoot 'System32\curl.exe'
$utf8 = [Text.UTF8Encoding]::new($false)
$isolated = Join-Path $pack 'local'
New-Item -ItemType Directory -Force -Path $isolated,$stage,$deps,"$stage\dex","$stage\java","$stage\classes","$stage\signer" | Out-Null
$jvm = @("-Duser.home=$isolated","-Djava.io.tmpdir=$isolated")
$compilerVM = @("-J-Duser.home=$isolated","-J-Djava.io.tmpdir=$isolated")

# Only the pinned AOSP public stubs, tools and runtime dependencies are needed.
# No SDK installation, Gradle daemon, cloud service or personal key is used.
$runtime = @()
foreach ($row in Get-Content -LiteralPath "$pack\dependencies.lock") {
    if (!$row) { continue }
    $hash,$name,$url = $row -split ' ',3
    if ($hash -notmatch '^[a-f0-9]{64}$' -or $name -notmatch '^[A-Za-z0-9_-]+\.(aar|jar)$' -or
        $url -notmatch '^https://(repo\.maven\.apache\.org|dl\.google\.com|android\.googlesource\.com)/') {
        throw 'Invalid dependency lock file'
    }
    $file = Join-Path $deps $name
    if (!(Test-Path -LiteralPath $file)) {
        if ($Offline) { throw "Missing cached dependency $name" }
        Write-Output "Fetching $name"
        $incoming = Join-Path $stage ($name + '.incoming')
        & $curl --disable --silent --fail --show-error --location --retry 2 --max-time 300 --proto '=https' --proto-redir '=https' --output $incoming $url
        if ($LASTEXITCODE) { throw "Download failed for $name" }
        if ($name -eq 'android.jar') {
            $bytes = [Convert]::FromBase64String([IO.File]::ReadAllText($incoming))
            [IO.File]::WriteAllBytes($incoming,$bytes)
        }
        if ((Get-FileHash -LiteralPath $incoming -Algorithm SHA256).Hash -ne $hash) { throw "Bad SHA-256 for $name" }
        Copy-Item -LiteralPath $incoming -Destination $file
    }
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $hash) { throw "Bad SHA-256 for cached $name" }
    if ($name.EndsWith('.aar')) {
        $artifact = [IO.Path]::GetFileNameWithoutExtension($name)
        $lib = Join-Path $stage $artifact
        New-Item -ItemType Directory -Path $lib | Out-Null
        & $tar -xf $file -C $lib 'classes.jar'
        if ($LASTEXITCODE) { throw "Could not unpack $name" }
        $runtime += "$lib\classes.jar"
        if ($artifact -ne 'common') {
            & $tar -xf $file -C $stage 'jni/arm64-v8a/*'
            if ($LASTEXITCODE) { throw "Could not unpack $name native libraries" }
        }
    } elseif ($name -notin 'android.jar','r8.jar','aapt2.jar','apksig.jar') {
        $runtime += $file
    }
}
if ((Get-FileHash -LiteralPath $yt -Algorithm SHA256).Hash -ne '64dc23fcd1838b1c085d20b4e60c63add7d8847f93348f58f28dc91ddf9a07cf') {
    throw 'Check the yt-dlp raw resource against the 2026.12.12 official release.'
}
$resources = Join-Path $main 'res'
& $tar -xf "$deps\aapt2.jar" -C $stage 'aapt2.exe'
if ($LASTEXITCODE) { throw 'Could not extract AAPT2' }
$android = "$deps\android.jar"
$aapt = "$stage\aapt2.exe"
$xml = [IO.File]::ReadAllText($manifest)
if ($xml -notmatch '<manifest\b[^>]*\bpackage\s*=') {
    $xml = $xml -replace '<manifest\b', '<manifest package="app.cutroom.phone"'
}
if ($xml -notmatch '<application\b[^>]*\bandroid:extractNativeLibs\s*=') {
    $xml = $xml -replace '<application\b','<application android:extractNativeLibs="true"'
}
if ($xml -notmatch '\bandroid:extractNativeLibs\s*=\s*"true"') { throw 'Media tools require extractNativeLibs=true.' }
[IO.File]::WriteAllText("$stage\AndroidManifest.xml", $xml, $utf8)
Write-Output 'Compiling resources and generating Java resource IDs'
& $aapt compile --dir $resources -o "$stage\res.zip"
if ($LASTEXITCODE) { throw 'AAPT2 compile failed' }
$link = @('link','-I',$android,'--manifest',"$stage\AndroidManifest.xml",'--min-sdk-version','29','--target-sdk-version','35',
    '--extra-packages','com.yausername.youtubedl_android:com.yausername.ffmpeg','--java',"$stage\java",'-o',"$stage\resources.apk")
if ($xml -notmatch 'android:versionCode\s*=') { $link += @('--version-code','3') }
if ($xml -notmatch 'android:versionName\s*=') { $link += @('--version-name','0.3') }
if (Test-Path -LiteralPath "$main\assets") { $link += @('-A',"$main\assets") }
$link += "$stage\res.zip"
& $aapt @link
if ($LASTEXITCODE) { throw 'AAPT2 link failed' }

Write-Output 'Compiling phone app'
$javaSources = @(Get-ChildItem -LiteralPath "$stage\java","$main\java" -Recurse -Filter '*.java' -File | Select-Object -ExpandProperty FullName)
$cp = (@($android) + $runtime) -join ';'
& "$jdk\javac.exe" @compilerVM -proc:none -source 17 -target 17 -encoding UTF-8 -g:source,lines -classpath $cp -d "$stage\classes" @javaSources
if ($LASTEXITCODE) { throw 'Java compilation failed' }
& "$jdk\jar.exe" @compilerVM cf "$stage\app.jar" -C "$stage\classes" .
if ($LASTEXITCODE) { throw 'Java archive failed' }
Write-Output 'Generating Android bytecode'
& "$jdk\java.exe" @jvm -Xmx2048m -cp "$deps\r8.jar" com.android.tools.r8.D8 --release --min-api 29 --thread-count 4 --lib $android --output "$stage\dex" "$stage\app.jar" @runtime
if ($LASTEXITCODE) { throw 'D8 failed' }

$key = Join-Path $isolated 'cutroom-debug.p12'
if ($Unsigned) {
    $key = '--unsigned'
} elseif (!(Test-Path -LiteralPath $key)) {
    & "$jdk\keytool.exe" @compilerVM -genkeypair -alias cutroomdebug -keyalg RSA -keysize 3072 -validity 10000 -storetype PKCS12 -keystore $key -storepass android -keypass android -dname 'CN=RipStream Local Debug,O=RipStream,C=US' -noprompt
    if ($LASTEXITCODE) { throw 'Local debug signing key could not be created' }
}
& "$jdk\javac.exe" @compilerVM -proc:none -encoding UTF-8 -cp "$deps\apksig.jar" -d "$stage\signer" "$pack\PackApk.java"
if ($LASTEXITCODE) { throw 'Signing helper compilation failed' }
& "$jdk\java.exe" @jvm -cp "$stage\signer;$deps\apksig.jar" PackApk $stage $key "$pack\notices" $yt @runtime
if ($LASTEXITCODE) { throw 'APK packaging or verification failed' }
$badging = & $aapt dump badging $builtApk
if ($LASTEXITCODE) { throw 'Unreadable APK' }
$badging | Set-Content -LiteralPath "$stage\badging.txt" -Encoding UTF8
$badging | Select-String '^(package:|minSdkVersion:|targetSdkVersion:|launchable-activity:|native-code:)'
foreach ($required in "^package: name='app.cutroom.phone'","^minSdkVersion:'29'","^targetSdkVersion:'35'","^launchable-activity:","^native-code: 'arm64-v8a'") {
    if (!($badging -match $required)) { throw "Failed APK check $required" }
}
Copy-Item -LiteralPath $builtApk -Destination $out -Force
Get-FileHash -LiteralPath $out -Algorithm SHA256 | Format-List

