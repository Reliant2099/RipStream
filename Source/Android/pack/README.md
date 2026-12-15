# Build RipStream Android 0.5.3 on Windows

For a phone, use the [signed preview and installation instructions](../README.md#installing-the-public-preview).
For verification, use Windows x64, PowerShell, OpenJDK 17 and Python 3.12.
Keep `project` beside `pack`, including the pinned yt-dlp 2026.12.12
zipapp at `project\app\src\main\res\raw\ytdlp`. Set `JAVA_HOME` to
the JDK directory or pass that directory to `-JavaHome`. Use
`-Python C:\Path\python.exe` if you don’t use the Windows `py` launcher.

## Prepare the offline manual

The [application source ZIP](https://github.com/Reliant2099/RipStream/releases/download/android-0.5.3/RipStream-Android-0.5.3-App-Sources.zip)
includes `RipStream User Manual.html` and `proof.pdf` in `Source/Manual`.
Keep both files there to reproduce the packaged guide. To regenerate
them from a checkout, follow the [manual prerequisites](../../Manual/README.md#pdf-and-browser-checks)
and run these commands in `Source/Manual`.

    py -3.12 .\build.py
    node .\qa.cjs

To use an existing pair elsewhere, pass `-ManualDir C:\Path\To\Manual`
to the Android build. PackApk checks the 14-chapter HTML and PDF, then
verifies that the APK entries `assets/manual/index.html` and
`assets/manual/RipStream-User-Manual.pdf` match the inputs byte for byte.
Use trusted, reviewed inputs. The HTML contains the guide’s own script.

## Verify a local build

Run from `Source/Android`. The first run needs internet access to populate
`pack\deps`. Add `-Offline` on later runs to use only cached dependencies.

    & .\pack\Build.ps1 -Unsigned

This runs [the native packer](native/prepare.py) and verifies every native
input by SHA-256. To rebuild the ARM64 components, see [media sources](native/MediaSources.md)
and [Python sources](native/PythonSources.md). The managed classes come
from the JARs and the classes.jar entries in three AARs. The script
verifies these and the build tools against [dependencies.lock](dependencies.lock).
The API 35 `android.jar` comes from a [fixed AOSP revision](https://android.googlesource.com/platform/prebuilts/sdk/+/3af7c93524be6f51e092b87b17f009f13ee98b43).
The script checks its SHA-256 after decoding the Base64 response.
The build uses AAPT2, javac and D8. It checks the manifest, ARM64
payload, yt-dlp resource and Android resource alignment before writing
`pack\RipStream-unsigned.apk`. This file cannot be installed as built.
Run the [Android tests](../README.md#run-the-tests) after the build passes.

Always include `-Unsigned` for local verification. Omitting both signing
switches selects the legacy 0.3 test certificate in `pack\local`.
For authorized [release builds](../README.md#signing-release-candidates),
`-SignPrivateBeta` uses the signing identity introduced in 0.4 and
apksig verifies the certificate and v2/v3 signatures. No build mode
creates keys. Never share keys, password files or local build directories.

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

All 81 ARM64 binaries in the public 0.5.3 runtime passed static 16 KB
alignment checks. An isolated 4 KB device test ran the pinned Python,
QuickJS-NG, yt-dlp, FFmpeg and FFprobe on synthetic data. It checked
the four conversion modes and decoded every output. Native 16 KB
device testing and live provider tests remain outstanding. The older
WebP repair scripts apply only to the previous 0.5 development runtime.

Before sharing an update, follow the [Android page size checks](https://developer.android.com/guide/practices/page-sizes).
Test both a fresh installation and an update over a matching 0.4 or 0.5
build with the same signing identity. Confirm playback after MP3 and
MP4 conversion, original file import, cancellation, retry and preservation
of completion history. Never uninstall 0.3 to test this update.
With the phone offline, open **About RipStream → User manual**. Check
search, screenshots, the **Links**, **Uploads** and **Help** shortcuts,
and **Save PDF**. Open the saved PDF and check its pages.

For source distribution, include Build.ps1, PackApk.java, NativePages.java,
dependencies.lock, native and notices under pack alongside the source project.
Include the editable manual and the two files used to build this APK.
Exclude cached tools, temporary directories, test outputs and private keys.
