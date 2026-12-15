$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
$check = $PSScriptRoot
$deps = (Resolve-Path '..\pack\deps').Path
$apk = (Resolve-Path '..\pack\RipStream-unsigned.apk').Path
$main = (Resolve-Path '..\project\app\src\main').Path
if (!$env:JAVA_HOME -or !(Test-Path -LiteralPath "$env:JAVA_HOME\bin\javac.exe")) { throw 'Set JAVA_HOME to a JDK 17 directory.' }
if (!(Test-Path -LiteralPath "$check\local\junit-4.13.2.jar")) { throw 'Run check\library.ps1 before running tests.' }
$java = Join-Path $env:JAVA_HOME 'bin'
New-Item -ItemType Directory -Path "classes\com\android\tools\test_config",gen,tmp -Force | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Expand-TestEntry([string]$archive,[string]$entry,[string]$dest) {
    $zip=[IO.Compression.ZipFile]::OpenRead($archive)
    try { [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($entry),$dest,$true) }
    finally { $zip.Dispose() }
}
Expand-TestEntry "$deps\aapt2.jar" 'aapt2.exe' "$check\aapt2.exe"
foreach ($aar in Get-ChildItem -LiteralPath "$check\local" -Filter *.aar) {
    Expand-TestEntry $aar.FullName 'classes.jar' "$check\local\$($aar.BaseName)-classes.jar"
}
& "$check\aapt2.exe" compile --dir "$main\res" -o "$check\res.zip"
if($LASTEXITCODE){throw "Compile resources"}
& "$check\aapt2.exe" link --manifest "$main\AndroidManifest.xml" -I "$deps\android.jar" --java "$check\gen" -o "$check\resources.ap_" "$check\res.zip"
if($LASTEXITCODE){throw "Link resources"}
# Use the verified APK's real assets, including notices assembled after AAPT2.
$config = @("android_resource_apk=$apk","android_custom_package=app.cutroom.phone","android_merged_manifest=$main\AndroidManifest.xml","android_merged_resources=$main\res")
Set-Content -LiteralPath "classes\com\android\tools\test_config.properties" -Value ($config.Replace('\','/')) -Encoding ascii
foreach ($lib in 'common','ffmpeg','library') {
    Expand-TestEntry "$deps\$lib.aar" 'classes.jar' "$check\gen\$lib.jar"
}
$cp = "classes;local\*;gen\*;$deps\kotlin-stdlib.jar;$deps\commons-compress.jar;$deps\commons-io.jar;$deps\commons-codec.jar;$deps\commons-lang3.jar"
$files = @(Get-ChildItem -LiteralPath "$main\java\app\cutroom\phone" -Filter *.java | Select-Object -ExpandProperty FullName)
& "$java\javac.exe" "-J-Duser.home=$check" "-J-Djava.io.tmpdir=$check\tmp" -encoding UTF-8 -proc:none -d classes -cp $cp @files gen\app\cutroom\phone\R.java UiTest.java OwnerTest.java RecoveryTest.java ..\pack\NativePages.java NativePagesTest.java
if($LASTEXITCODE){throw "Compile tests"}
& "$java\java.exe" "-Duser.home=$check" "-Djava.io.tmpdir=$check\tmp" '--add-opens=java.base/java.io=ALL-UNNAMED' -cp $cp '-Drobolectric.graphicsMode=NATIVE' '-Drobolectric.offline=true' '-Drobolectric.usePreinstrumentedJars=false' "-Drobolectric.dependency.dir=$check\local" '-Dfile.encoding=UTF-8' org.junit.runner.JUnitCore app.cutroom.phone.UiTest app.cutroom.phone.OwnerTest app.cutroom.phone.RecoveryTest NativePagesTest
if($LASTEXITCODE){throw "JVM tests failed"}
} finally { Pop-Location }
