# Android ARM64 media sources for RipStream 0.5.3

The [media source archive](https://github.com/Reliant2099/RipStream/releases/download/android-0.5.3/RipStream-Android-0.5.3-Media-Sources.zip)
contains the twelve source archives below, the selected unmodified upstream scripts,
the native notices and a preparation helper. It covers FFmpeg, ffprobe, their codec
and support libraries, and QuickJS-NG. The Android application and Python runtime
are separate parts of the [release](https://github.com/Reliant2099/RipStream/releases/tag/android-0.5.3).

The original executables and scripts are from
[youtubedl-android-next v1.5.0](https://github.com/hussain-najeb/youtubedl-android-next/tree/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2),
revision `ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2`.
The four input files and six upstream script or license files were checked against
the Git blob IDs from that revision. The original native runtime archive contains
eight files under `usr/lib/`. If an APK build repacks this archive, compare its
unpacked contents against the individual hashes below.

## Rebuild the media components

Use a fresh disposable Linux x86-64 build directory with no spaces in its path.
The upstream build uses Bash, Python 3.11 or newer for the preparation helper,
a JDK with `java` on PATH, an Android SDK directory, and
[Android NDK r30](https://github.com/android/ndk/releases/tag/r30) revision
`30.0.16248370`. Install GNU tar, gzip, bzip2, XZ with the ARM64 filter, GNU Make,
a C/C++ build toolchain, binutils, file, patchelf, pkg-config, Autoconf, Automake,
Libtool, CMake, Meson, Ninja, NASM, Git and standard shell utilities.
Use a clean environment with no custom compiler flags or cross-compiler overrides.

1. Download the media source ZIP above and compare it to the release checksum.
   Extract it into an empty directory. Open a terminal in the folder containing
   `MediaSources.md`. The included `SHA256SUMS` covers every other file.
2. Obtain [Google's Linux NDK r30](https://dl.google.com/android/repository/android-ndk-r30-linux.zip).
   Check the published size of 738,633,529 bytes and SHA-1
   `5107f898313790e449e87eee2183d9a20602dee9` against the NDK release page.
   Extract it separately. Set the absolute SDK and NDK paths below.
3. Verify the inputs and prepare the scripts. The helper expects a new
   `build-media` directory and refuses an existing one. The source archives
   are included, so these media build steps need no repository credentials.

```bash
sha256sum --check SHA256SUMS
export ANDROID_SDK_ROOT="$HOME/Android/Sdk"
export TERMUX_NDK_ROOT="$HOME/android-ndk-r30"
python3 prepare.py
bash 01-ffmpeg.sh
bash 02-quickjs.sh
bash 03-payload.sh
cd build-media/payload/natives/src/main/jniLibs/arm64-v8a
readelf -d libffmpeg.so libffprobe.so libqjs-cli.so
tar -tJf libffmpeg.tar.xz.so
```

Each command must succeed before continuing. The three generated shell scripts
are derived from the originals in `upstream/`. The original scripts assume a
full upstream checkout, including additional runtimes and Gradle modules.
The helper limits the work to these media components. It replaces Git resets
and remote downloads with the source archives, points each maker download hook
at its pre-extracted tree, and skips a redundant change of directory inside
Mbed TLS. The payload stage uses the original `install_ffmpeg` and
`install_quickjs` functions without packaging unrelated programs or an AAR.
No signing key is required. The helper is supplied under GPL-3.0 with the
original scripts and their license.

The archive contains the following build configuration.

- `common.sh` supplies the upstream defaults. This recipe builds `arm64-v8a`
  using API level 24 for the native tools. The application's minimum Android
  version is a separate requirement.
- `60-build-ffmpeg.sh` patches the pinned maker scripts. It selects FFmpeg
  9.0.2, all nine external libraries in the table below, JNI, MediaCodec, small
  builds, runtime CPU detection for libvpx, and the Mbed TLS HTTPS integration.
  The maker enables GPL for x264 and x265. The Mbed TLS build enables version 3.
  It links the external codecs statically into FFmpeg's shared libraries.
  FreeType is not among the selected libraries. The script changes FFmpeg's
  build metadata to `Android build` and sets `$ORIGIN` on the two executables.
- `70-build-quickjs.sh` builds `qjs_exe` with CMake and Ninja, the static
  QuickJS-NG library and its libc support, ThinLTO and 16 KB page alignment.
  Use the exact commit shown below. The upstream version string is 0.18.0,
  but the Git tag `v0.18.0` resolves to a different commit.
- `90-install-payloads.sh` copies the executables, strips the NDK's
  `libc++_shared.so` and packages the eight shared libraries with tar and XZ.
  Separately provided Android platform libraries used at runtime are
  `libandroid.so`, `libcamera2ndk.so`, `libmediandk.so`, `libz.so`, `libc.so`,
  `libdl.so` and `libm.so`. No separate zlib build is bundled here.

## Upstream archives

The checksums apply to the copies in `sources/`. The original source filename is
also a direct upstream link. The wrapper's QuickJS and maker revisions come
from `common.sh`. The library versions come from each pinned maker
`scripts/<library>/download.sh`. The LAME archive was retrieved over HTTPS.
The Mbed TLS v3.6.3 snapshot includes its framework and has no Git submodules
at [commit 22098d41](https://github.com/Mbed-TLS/mbedtls/tree/22098d41c6620ce07cf8a0134d37302355e1e5ef).
Use the archived copy if a hosting service changes its compression or metadata.

| Source | Revision | Archive | SHA-256 |
| --- | --- | --- | --- |
| FFmpeg Android maker | dd72b161ae5c759fd25a5cab971a3ff710f0bdba | [ffmpeg-android-maker-dd72b161ae5c759fd25a5cab971a3ff710f0bdba.tar.gz](https://codeload.github.com/Javernaut/ffmpeg-android-maker/tar.gz/dd72b161ae5c759fd25a5cab971a3ff710f0bdba) | `db97841b634f41105b464d99313816891707b7d5502d4c1f992986a9c771a8a0` |
| QuickJS-NG | v0.18.0 at e22ce4de4362dc5fd4794cfa3c03fc7fdba5f015 | [quickjs-e22ce4de4362dc5fd4794cfa3c03fc7fdba5f015.tar.gz](https://codeload.github.com/quickjs-ng/quickjs/tar.gz/e22ce4de4362dc5fd4794cfa3c03fc7fdba5f015) | `4dc769aa04c47ca5272540cde67b69807d5b7d8199bc4b5041a51005b56fb28e` |
| FFmpeg | 9.0.2 | [ffmpeg-9.0.2.tar.bz2](https://www.ffmpeg.org/releases/ffmpeg-9.0.2.tar.bz2) | `ee80a25a5621df84498cef46917be87eab3b4f01951e85c2c7cbe5c94914ee70` |
| dav1d | 1.5.3 | [dav1d-1.5.3.tar.gz](https://code.videolan.org/videolan/dav1d/-/archive/1.5.3/dav1d-1.5.3.tar.gz) | `cbe212b02faf8c6eed5b6d55ef8a6e363aaab83f15112e960701a9c3df813686` |
| LAME | 3.100 | [lame-3.100.tar.gz](https://downloads.videolan.org/pub/contrib/lame/lame-3.100.tar.gz) | `ddfe36cab873794038ae2c1210557ad34857a4b6bdc515785d1da9e175b1da1e` |
| Opus | 1.6.1 | [opus-1.6.1.tar.gz](https://downloads.xiph.org/releases/opus/opus-1.6.1.tar.gz) | `6ffcb593207be92584df15b32466ed64bbec99109f007c82205f0194572411a1` |
| libvpx | v1.16.0 | [v1.16.0.tar.gz](https://chromium.googlesource.com/webm/libvpx/+archive/v1.16.0.tar.gz) | `f24fadee20962ef90b2fda152596a4a7fac81c642e662f628cdf7bdb5be45889` |
| libwebp and SharpYUV | 1.6.0 | [libwebp-1.6.0.tar.gz](https://storage.googleapis.com/downloads.webmproject.org/releases/webp/libwebp-1.6.0.tar.gz) | `e4ab7009bf0629fd11982d4c2aa83964cf244cffba7347ecd39019a9e38c4564` |
| x264 | b35605ace3ddf7c1a5d67a2eb553f034aef41d55 | [x264-b35605ace3ddf7c1a5d67a2eb553f034aef41d55.tar.gz](https://code.videolan.org/videolan/x264/-/archive/b35605ace3ddf7c1a5d67a2eb553f034aef41d55/x264-b35605ace3ddf7c1a5d67a2eb553f034aef41d55.tar.gz) | `cd71a7515b0e9a012e1ac9b1f8415bebcaf6fc97d4db32286642ac4c0fbe24f9` |
| x265 | 4.1 | [x265_4.1.tar.gz](https://bitbucket.org/multicoreware/x265_git/downloads/x265_4.1.tar.gz) | `a31699c6a89806b74b0151e5e6a7df65de4b49050482fe5ebf8a4379d7af8f29` |
| libxml2 | 2.13.6 | [libxml2-v2.13.6.tar.gz](https://gitlab.gnome.org/GNOME/libxml2/-/archive/v2.13.6/libxml2-v2.13.6.tar.gz) | `14eecb2aede31022010dae180b6625fd468a226e4c02d48b27a2783dd3661da8` |
| Mbed TLS | v3.6.3 | [mbedtls-3.6.3.tar.gz](https://codeload.github.com/Mbed-TLS/mbedtls/tar.gz/refs/tags/v3.6.3) | `e69c4c13377e89b9d696006ef9c8258e3be75b6dbd464cfd573360482b1a1f4e` |

## Original build scripts

The links point at the original repository layout. The source archive places
the scripts and their license together under `upstream/`. The toolchain setup
script is included for reference. A Linux host with the SDK and NDK already
installed can follow the three build stages above without the other runtimes.

| File | SHA-256 |
| --- | --- |
| [LICENSE](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/LICENSE) | `3972dc9744f6499f0f9b2dbf76696f2ae7ad8af9b23dde66d6af86c9dfb36986` |
| [common.sh](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/build-scripts/dl-scripts/common.sh) | `91a63ba2f047c5761a45899dc4d1ae5cd18aee89d22e83afa156f21037c50e3e` |
| [00-setup-toolchains.sh](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/build-scripts/dl-scripts/00-setup-toolchains.sh) | `264594ef63168d1260d0acfaa10bcabf7389c24b4f2e31af98a0bfacc5cce8e9` |
| [60-build-ffmpeg.sh](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/build-scripts/dl-scripts/60-build-ffmpeg.sh) | `a1641c51928d8aff7615a3ccf4cac34c40acdd54731120deccc4ed33174f5d9a` |
| [70-build-quickjs.sh](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/build-scripts/dl-scripts/70-build-quickjs.sh) | `63f56b033b1a94f040dbccacb42e2bbf9188ed490f8a05646066e6fd79a49aeb` |
| [90-install-payloads.sh](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/build-scripts/dl-scripts/90-install-payloads.sh) | `14ae30b0b2a50a5ca56399eb53b6c7f51edabf49aa6b6b0b1c8ab74e88758c61` |

## Payload verification

The following digests identify the original upstream inputs. A new build can
differ because of host tools, build paths, timestamps, stripping and archive
metadata. The published payload was inspected without rebuilding the native
tools on Linux. These checksums do not assert a bit-for-bit rebuild.

| Original input | SHA-256 |
| --- | --- |
| [libffmpeg.so](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/natives/src/main/jniLibs/arm64-v8a/libffmpeg.so) | `f3fd5545bef8afdad5b702c8a678f1f9d02c73d8348eb344153384c1779d5b11` |
| [libffprobe.so](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/natives/src/main/jniLibs/arm64-v8a/libffprobe.so) | `29b2f959f82d170ae9bba43a208a5d65b8fd5c03e3d7f0fb549de183194ee06c` |
| [libffmpeg.tar.xz.so](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/natives/src/main/jniLibs/arm64-v8a/libffmpeg.tar.xz.so) | `55aafff3daf5c40fb2abc14f49e34b768e63d67907c37e543d67cfdb89924f03` |
| [libqjs-cli.so](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/natives/src/main/jniLibs/arm64-v8a/libqjs-cli.so) | `deb12e616f70be291516c54ae5a174d40389047ef7b5bcccfc5cb304d2d65b8d` |

| FFmpeg runtime member | SHA-256 |
| --- | --- |
| `usr/lib/libavdevice.so` | `28d4a59e34d3cd8765f40aa514c3d9fad5411fa26d03809188df8924b9840937` |
| `usr/lib/libavfilter.so` | `abbb80ed30c792ec206563d681d58d8efc2a047e01a1d2a478401eeae07d712c` |
| `usr/lib/libavformat.so` | `08d87391a68e4d9de1864ae4971c9d67896ccf9a1c25f7621bd991d71237650f` |
| `usr/lib/libavcodec.so` | `acbca98e7e3ad181f42ba80a4d8c863c72737480c17ee99bfd44dcf381816bfd` |
| `usr/lib/libswresample.so` | `1ffc964c3b5831973b8c1a9b3e930c446ba5c8e85eb27981e9696bdc96ee4bc1` |
| `usr/lib/libswscale.so` | `5e1d118d8bd3ce91297e1748d07b220430952ef14030b9141f9b1e1434a796d2` |
| `usr/lib/libavutil.so` | `356dc1edd998a65c46371e482146a755656bb681e9c3f1a93305628280c860c5` |
| `usr/lib/libc++_shared.so` | `b5d97c38a728afe28d341cda3369f512d35eaf9c680c1b0563cd6a63e395230f` |

The packaged LLVM runtime and the NDK r30 ARM64 `libc++_shared.so`
share GNU build ID `48896bc02543d915439f872cc76d2a751e62fd98` and
`.text` SHA-256 `e739767eb409c652a3a067ee32784ae562df63e0770a7049f9edfaf9b63e0054`.
The comparison used the [NDK r30 Windows archive](https://dl.google.com/android/repository/android-ndk-r30-windows.zip)
with SHA-256 `b830098aaf18b67a42eb831c404e15e5f2990a474f054ac145b0bc957ac6d729`.
The supplied NDK toolchain NOTICE is reproduced in `NativeAV.txt`.
Compiler stamps in the packaged library reference Android LLVM revisions
[9f872551](https://android.googlesource.com/toolchain/llvm-project/+/9f872551d3c681d06fd303b36f16ed5c274735eb/)
and [97a699bf](https://android.googlesource.com/toolchain/llvm-project/+/97a699bf4812a18fb657c2779f5296a4ab2694d2/).
The QuickJS executable also references
[2d65e410](https://android.googlesource.com/toolchain/llvm-project/+/2d65e4108033380e6fe8e08b1f1826cd2bfb0c99/).

The original `libavutil.so` reports GPL version 3 or later. See the included
`NativeAV.txt` for attribution and licensing, including the Independent JPEG
Group, LLVM runtime notices and codec licenses. The original source notices
are retained in each archive. The Android build guide covers APK assembly
and device checks separately.
