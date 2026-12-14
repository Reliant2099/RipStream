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

The unsigned check creates pack\RipStream-unsigned.apk and verifies
its structure without accessing a key. Omit -Unsigned to produce
pack\RipStream.apk and verify its signature. If you need to update an
installed copy, read the signing section in the parent README before
using the signed build. Build directories named run-* may be
discarded after the build. Keep pack\local private. It contains a generated
debug key for test installs and uses a standard public test password. Do
not publish this key or use it to sign a production release. APK updates
require the same signing certificate as the version already installed.

This build targets Android 15 and requires Android 10 or newer on ARM64.
The native media packages have been checked statically. Test on your
device before relying on this build for an archive. Some FFmpeg libraries
use 4 KB ELF alignment and may fail on Android devices using 16 KB pages.

For source distribution, include Build.ps1, PackApk.java, dependencies.lock
and notices under pack alongside the source project. Do not include
generated files, cached tools, temporary directories or private keys.
