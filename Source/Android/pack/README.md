# Build a private Android test APK on Windows

The files in this folder build **Android 0.4 (build 4)**. For a phone,
[install the signed 0.5.2 preview](../README.md#installing-the-public-preview).
For that version’s exact sources, use the [0.5.2 release](https://github.com/Reliant2099/RipStream/releases/tag/android-0.5.2).
The [current Android source](https://github.com/Reliant2099/RipStream/tree/codex/ripstream-source-preview/Source/Android)
has its own build instructions and native checks.

## Verify a local build

Use Windows x64, PowerShell and OpenJDK 17. Keep the checkout path short
and use plain ASCII characters. Set `JAVA_HOME` to the JDK directory.
The build also accepts `-JavaHome` with the path, but the test scripts
read `JAVA_HOME`. Keep `project` beside `pack`, including the pinned
yt-dlp 2026.12.12 zipapp at `project\app\src\main\res\raw\ytdlp`.

Run the following from `Source/Android`. The first run needs internet
access to populate `pack\deps`.

    & .\pack\Build.ps1 -Unsigned

The script uses Windows curl and tar to fetch and unpack the dependencies
from the AOSP SDK repository, Google Maven and Maven Central. It checks
all 16 hashes in [dependencies.lock](dependencies.lock) and extracts the
Java classes and bundled ARM64 libraries from the Android archives. It
uses AAPT2, javac and D8 to build the Java app. No separate Android SDK
or Gradle installation is required.

[PackApk.java](PackApk.java) checks the native payload, component notices,
yt-dlp resource and Android resource alignment. [Build.ps1](Build.ps1)
checks the package ID, launcher, API levels and architecture before copying
`pack\RipStream-unsigned.apk`. This APK is for verification only. Run
[the 0.4 tests](../README.md#run-the-tests) after the build passes.

With a populated cache, run `& .\pack\Build.ps1 -Unsigned -Offline`.
If the script reports a missing dependency, rerun without `-Offline`.
If a SHA-256 differs, stop and check the named file against the lock.

## Native compatibility

This build targets Android 15 and requires Android 10 or newer on ARM64.
Some FFmpeg libraries in 0.4 use 4 KB ELF alignment and may fail on
devices with 16 KB memory pages. The resource check above covers APK
packaging. It cannot establish native 16 KB compatibility. Test with a
short synthetic recording on a separate device before trying a batch.

## Signing a private build

Always pass `-Unsigned` for verification. For an authorized private
build on the original Windows account, `-SignPrivateBeta -Offline` uses
the [signing identity introduced in 0.4](../README.md#installing-a-private-test-build).
The script checks the certificate and v2/v3 signatures with apksig.
Omitting both signing switches selects the original 0.3 test certificate
in `pack\local`. Missing or mismatched signing material stops the build.
No build mode creates keys.

For this archive, keep Build.ps1, PackApk.java, dependencies.lock and
the [component notices](notices/Components.txt) with the source project.
Exclude generated files, cached tools, temporary directories, signing
keys and password files.
