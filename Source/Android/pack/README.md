# Build a private Android test APK on Windows

Use PowerShell and a 64-bit OpenJDK 17 installation. The project needs the
standard Android source and resources under app\src\main, including the
verified yt-dlp 2026.12.12 zipapp at res\raw\ytdlp. The line below assumes
the source project and pack are sibling folders. Set JAVA_HOME to the
JDK installation directory or pass -JavaHome with the JDK path.

    & .\pack\Build.ps1 -Unsigned

Only Java sources are compiled. The script checks the SHA-256 fingerprints
in dependencies.lock and downloads missing dependencies from the AOSP
public SDK repository, Google Maven and Maven Central using Windows curl.
It invokes AAPT2, javac, D8 and apksig. The app uses a separate local
Android test certificate and the script verifies the signed package,
manifest, ARM64 payload, yt-dlp resource and Android resource alignment.
Use -Offline on subsequent runs to forbid network access.

The unsigned check creates pack\RipStream-unsigned.apk without a signing
key. Use -SignPrivateBeta -Offline for the signed 0.4 line on its original
Windows account. Signing material stays in local application data. The
default signing mode is reserved for the original 0.3 test certificate
in pack\local. No build mode creates keys. Missing or mismatched signing
material stops the build. See the parent README for update compatibility.
Never share keys, password files or the local build directories.

This build targets Android 15 and requires Android 10 or newer on ARM64.
The native media packages have been checked statically. Test on your
device before relying on this build for an archive. Some FFmpeg libraries
use 4 KB ELF alignment and may fail on Android devices using 16 KB pages.

For source distribution, include Build.ps1, PackApk.java, dependencies.lock
and notices under pack alongside the source project. Do not include
generated files, cached tools, temporary directories or private keys.
