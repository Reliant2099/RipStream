# Rebuilding WebP for Android ARM64

The [FFmpeg 0.18.1 AAR](https://central.sonatype.com/artifact/io.github.junkfood02.youtubedl-android/ffmpeg/0.18.1)
contains five libraries with 4 KB load alignment inside `libffmpeg.zip.so`.
The [upstream report](https://github.com/yausername/youtubedl-android/issues/365)
names the affected files. RipStream 0.5 uses replacements compiled from
unmodified WebP source. The FFmpeg executable and other codecs are unchanged.

## Inputs

| Input | Verification |
| --- | --- |
| [Google WebP 1.6.0](https://storage.googleapis.com/downloads.webmproject.org/releases/webp/libwebp-1.6.0.tar.gz) | SHA-256 `e4ab7009bf0629fd11982d4c2aa83964cf244cffba7347ecd39019a9e38c4564`, also listed by [Buildroot](https://lists.busybox.net/pipermail/buildroot/2026-January/794888.html) |
| [Android NDK r30 for Windows](https://github.com/android/ndk/releases/tag/r30) | 727,980,788 bytes, published SHA-1 `9bf167a1985fa7d4a036186b78f702eab9179408`. SHA-256 pinned after verification is `b830098aaf18b67a42eb831c404e15e5f2990a474f054ac145b0bc957ac6d729` |
| FFmpeg 0.18.1 | The original `ffmpeg.aar` digest is in [dependencies.lock](../dependencies.lock). |

The [WebP notice](../notices/WebP.txt) includes the upstream license
and patent grant. The app displays it under **About RipStream → Notices**.

## Reproduce the five binaries

The five generated libraries are excluded from Git. Run the following once
per checkout from `Source/Android` on Windows x64 using PowerShell,
Windows tar and curl.

    & .\pack\webp\Rebuild.ps1 -Install

The script downloads any missing pinned inputs into the ignored
`pack/deps` cache. The first restore includes the 728 MB NDK archive.
Use `-Offline` with a populated cache. The compiler and inputs are
extracted into a fresh `pack/run-*` directory.

After checking the entire rebuild, `-Install` copies only missing files
into `pack/webp/arm64-v8a`. It leaves matching files untouched. A file
with an unexpected digest stops installation. Move that file aside for
review and rerun the command. Omit `-Install` for an independent rebuild
that leaves the verified output in `pack/run-*/out` only.

The script reads the source groups from WebP's Android.mk. Clang targets
ARM64 API 29 with 16 KB maximum page size, hidden visibility and explicit
shared-library dependencies. SharpYUV is built separately to match the
FFmpeg runtime. The script compares the shared object name, required
libraries, exported names and symbol types with each original. It checks
both sets of SHA-256 hashes in [libraries.lock](libraries.lock). Each row
lists the original hash, rebuilt hash and filename.

## Packaging and verification

[WebpRuntime.java](WebpRuntime.java) replaces only the five locked entries
in the build's staging directory. It checks entry order, Unix modes
including symlinks and every other member's contents. The archive length
must differ from the original because the pinned Android wrapper uses
length to decide when to refresh the extracted copy after an update.

On 15 December 2026 two builds produced identical replacements. All 186
exported symbols and the original library dependencies matched. The
unsigned APK contained the same 184 nested FFmpeg entries with five
changed files. All 15 WebP functions imported by libavcodec were present.
An independent check covered 910 load segments across 256 ARM64 binaries.

For any future change, review the upstream sources, lock files and notices
together. Repeat the [strict APK and physical device tests](../README.md#native-compatibility)
on the exact package to be shared.
