# Build a private Android test APK on Windows

Use PowerShell and a 64-bit OpenJDK 17 installation. The project needs the
standard Android source and resources under project\app\src\main, including the
verified yt-dlp 2026.12.12 zipapp at res\raw\ytdlp. The line below assumes
the source project and pack are sibling folders. Set JAVA_HOME to the
JDK installation directory or pass -JavaHome with the JDK path.

Run these commands from `Source/Android` on a fresh checkout.

    & .\pack\webp\Rebuild.ps1 -Install
    & .\pack\Build.ps1 -Unsigned

The first command builds [five ARM64 libraries](webp/README.md) from
source with the pinned NDK (728 MB download). The libraries remain local
and can be reused for later APK builds. Add `-Offline` to each command
if all pinned inputs are cached. The second command compiles Java,
checks the generated libraries and verifies the SHA-256 fingerprints
in dependencies.lock and downloads missing dependencies from the AOSP
public SDK repository, Google Maven and Maven Central using Windows curl.
The API 35 `android.jar` comes from a [fixed AOSP revision](https://android.googlesource.com/platform/prebuilts/sdk/+/3af7c93524be6f51e092b87b17f009f13ee98b43).
The script checks its SHA-256 after decoding the Base64 response.
It invokes AAPT2, javac, D8 and apksig. The app uses a separate local
Android test certificate and the script verifies the signed package,
manifest, ARM64 payload, yt-dlp resource and Android resource alignment.
Use -Offline on subsequent runs to forbid network access.

The unsigned check creates pack\RipStream-unsigned.apk without a signing
key. Use -SignPrivateBeta -Offline for the signing identity introduced with 0.4 on its original
Windows account. Signing material stays in local application data. The
default signing mode is reserved for the original 0.3 test certificate
in pack\local. No build mode creates keys. Missing or mismatched signing
material stops the build. See the parent README for update compatibility.
Never share keys, password files or the local build directories.

## Native compatibility

This build targets Android 15 and requires Android 10 or newer on ARM64.
Every build checks the ELF load segments of native binaries, including
the libraries in the nested Python and FFmpeg archives. The check is strict
by default. To make this explicit, run the following from the Android
source folder.

    & .\pack\Build.ps1 -Unsigned -Offline -Require16K

An incompatible build stops before copying the new APK. A previous APK
in the output folder may still exist. Check the exact candidate separately
using the JDK 17 source launcher.

    & "$env:JAVA_HOME\bin\java.exe" .\pack\NativePages.java .\pack\RipStream-unsigned.apk

The scanner returns 0 on success, 2 for incompatible load segments and
1 for an unreadable or malformed payload. A clean scan still requires
conversion and playback tests on 4 KB and 16 KB ARM64 devices.

Both local 0.5 APKs passed inspection on 15 December 2026. All 256 ARM64
binaries met the 16 KB alignment requirement, including the five
[WebP replacements](webp/README.md) inside `libffmpeg.zip.so`. The
[upstream issue](https://github.com/yausername/youtubedl-android/issues/365)
still affects the original 0.4 package.

Before sharing an update, follow the [Android page size checks](https://developer.android.com/guide/practices/page-sizes).
Test both a fresh installation and an update over 0.4 with the same
signing identity. Confirm playback after MP3 and
MP4 conversion, original file import, cancellation, retry and preservation
of completion history. Never uninstall 0.3 to test this update.

For source distribution, include Build.ps1, PackApk.java, NativePages.java,
dependencies.lock, webp and notices under pack alongside the source project. Do not include
generated files, cached tools, temporary directories or private keys.
