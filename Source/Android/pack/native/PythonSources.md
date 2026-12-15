# Android ARM64 Python source and notices

RipStream packages a CPython 3.14.10 runtime from [youtubedl-android-next v1.5.0](https://github.com/hussain-najeb/youtubedl-android-next/tree/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2).
Its [ARM64 launcher and runtime](https://github.com/hussain-najeb/youtubedl-android-next/tree/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/natives/src/main/jniLibs/arm64-v8a) come from commit
`ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2`. The Android app uses the
[packing script](prepare.py) to verify the inputs, filter the Python
archive and convert it to the ZIP layout the Android wrapper expects.
The [offline notices](../notices/NativePython.txt) identify the components
and include their license texts. See also [Apache 2.0](../notices/Apache-2.0.txt)
and [GPLv3](../notices/GPL-3.0.txt).

## Source and build instructions

For a normal app build, follow the [Android instructions](../../README.md).
The upstream project uses a Linux host for rebuilding its native libraries.
The Windows APK build uses the pinned results of that separate process.

1. Obtain the [upstream source and build scripts](https://github.com/hussain-najeb/youtubedl-android-next/archive/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2.tar.gz).
   Follow the [host setup guide](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/build-scripts/BUILD.md) on
   a disposable build machine. The [configuration](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/build-scripts/dl-scripts/common.sh)
   selects NDK r30 (30.0.16248370), native API level 24 and the
   [Termux source tree](https://github.com/termux/termux-packages/tree/d08cf6a8e256be9c9fc019430f6af5833d726980) at `d08cf6a8e256be9c9fc019430f6af5833d726980`.
   This native target is distinct from the APK's minimum Android version.
2. From that source tree, enter `build-scripts/dl-scripts` and run
   `bash dev-run.sh arm64-v8a 00 50`. The [stage runner](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/build-scripts/dl-scripts/dev-run.sh)
   starts with [toolchain setup](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/build-scripts/dl-scripts/00-setup-toolchains.sh) and
   [Termux patches](https://github.com/hussain-najeb/youtubedl-android-next/tree/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/build-scripts/dl-scripts/patches/termux).
   [Stage 10](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/build-scripts/dl-scripts/10-build-libffi.sh) builds libffi. Stages 20 through 40
   prepare optional components required by the upstream build.
   [Stage 50](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/build-scripts/dl-scripts/50-build-python.sh) builds Python, stages the
   dependencies, relocates library paths, installs Mutagen and certifi,
   prunes unused files and packages the runtime. The relevant outputs are
   `libpython-3.14.10-arm64-v8a.so` and `libpython-3.14.10-arm64-v8a.tar.xz.so`
   under `out/python/arm64-v8a` in the upstream build directory.
   [Stage 90](https://github.com/hussain-najeb/youtubedl-android-next/blob/ba0ca5e71bdfc5664311aeb0df11a9e70f7c53c2/build-scripts/dl-scripts/90-install-payloads.sh) documents their final names.
3. In [prepare.py](prepare.py), `convert` preserves each retained native
   file's bytes and stores relative symlinks in the ZIP. It omits
   `site-packages/bin`, `site-packages/share`, `cffi`, `curl_cffi`,
   their metadata and `_cffi_backend`. Python's standard `ctypes`
   extension still uses `libffi.so`. The packer also places a byte-for-byte
   copy of certifi's `cacert.pem` at `usr/etc/tls/cert.pem`.
4. To test an independent build, use a separate copy of the packer and
   cache. Review any changes and update the relevant pins in that copy
   before packing changed outputs. Recheck alignment, imports and on-device
   conversions. A source rebuild can differ in archive metadata, compiler
   output and compression.

## Pinned native files

| Input | SHA-256 |
| --- | --- |
| `libpython.so` | `3bb14754d30d7ba58b2ab90d7b39799371cf308c493efd80c0f20a105698e055` |
| `libpython.tar.xz.so` | `40443d45366a74414138d1269e080c3f56886558d3cc8bb934a1f6a49398b853` |

## Sources for the retained runtime

Each source link points to the upstream archive or file. Each recipe link
includes the package's build script and patches. SHA-256 values identify
the source input before patches. The [complete Termux snapshot](https://github.com/termux/termux-packages/archive/d08cf6a8e256be9c9fc019430f6af5833d726980.tar.gz)
includes the package framework and all referenced recipe directories.

| Source | Recipe | SHA-256 |
| --- | --- | --- |
| [CPython 3.14.10](https://www.python.org/ftp/python/3.14.10/Python-3.14.10.tar.xz) | [python](https://github.com/termux/termux-packages/tree/d08cf6a8e256be9c9fc019430f6af5833d726980/packages/python) | `de414a57119abef52784d8993e341d53aed635fc2b05c2607d9f98a2c5b72032` |
| [Debian python3-defaults (debpython), f358ab52](https://salsa.debian.org/cpython-team/python3-defaults/-/archive/f358ab52bf2932ad55b1a72a29c9762169e6ac47/python3-defaults-f358ab52bf2932ad55b1a72a29c9762169e6ac47.tar.gz) | [python](https://github.com/termux/termux-packages/tree/d08cf6a8e256be9c9fc019430f6af5833d726980/packages/python) | `3b7a76c144d39f5c4a2c7789fd4beb3266980c2e667ad36167e1e7a357c684b0` |
| [Android POSIX semaphore 0.1-4](https://raw.githubusercontent.com/termux/termux-packages/d08cf6a8e256be9c9fc019430f6af5833d726980/packages/libandroid-posix-semaphore/semaphore.c) | [libandroid-posix-semaphore](https://github.com/termux/termux-packages/tree/d08cf6a8e256be9c9fc019430f6af5833d726980/packages/libandroid-posix-semaphore) | `333e0027667d8a82568fbe5617b1ef381a8c6a920d1a44a07570fb695a302253` |
| [Termux Android support 29-1](https://github.com/termux/libandroid-support/archive/refs/tags/v29.tar.gz) | [libandroid-support](https://github.com/termux/termux-packages/tree/d08cf6a8e256be9c9fc019430f6af5833d726980/packages/libandroid-support) | `8f74ce0f9cf70ec29f548696c248cac0ba560a2d8916a0fe1cf9316d5f167a80` |
| [Termux wcwidth 4](https://github.com/termux/wcwidth/archive/refs/tags/v4.tar.gz) | [libandroid-support](https://github.com/termux/termux-packages/tree/d08cf6a8e256be9c9fc019430f6af5833d726980/packages/libandroid-support) | `08489e00f797ffb3b71f9c1894c83e5ebe12c90a2ee0e1f9dc7c6eb29a2ff1a8` |
| [bzip2 1.0.8-8](https://fossies.org/linux/misc/bzip2-1.0.8.tar.xz) | [libbz2](https://github.com/termux/termux-packages/tree/d08cf6a8e256be9c9fc019430f6af5833d726980/packages/libbz2) | `47fd74b2ff83effad0ddf62074e6fad1f6b4a77a96e121ab421c20a216371a1f` |
| [Expat 2.10.0](https://github.com/libexpat/libexpat/releases/download/R_2_10_0/expat-2.10.0.tar.bz2) | [libexpat](https://github.com/termux/termux-packages/tree/d08cf6a8e256be9c9fc019430f6af5833d726980/packages/libexpat) | `44e0139015f1c9908d0876b5516235136f16b14932d8f6634a16737a12742f53` |
| [libffi 3.8.0](https://github.com/libffi/libffi/releases/download/v3.8.0/libffi-3.8.0.tar.gz) | [libffi](https://github.com/termux/termux-packages/tree/d08cf6a8e256be9c9fc019430f6af5833d726980/packages/libffi) | `7da3e2d9a171eb0a038f592ecad3ff2bb2550f3496d87b3b29ad0cf4430c0db4` |
| [XZ Utils 5.8.4 (liblzma)](https://github.com/tukaani-project/xz/releases/download/v5.8.4/xz-5.8.4.tar.xz) | [liblzma](https://github.com/termux/termux-packages/tree/d08cf6a8e256be9c9fc019430f6af5833d726980/packages/liblzma) | `4ce24038fd4221e0d13bc1a2de7a4db56e90b92b3bf75321f6c14be73f65de4b` |
| [SQLite 3.54.1-1](https://www.sqlite.org/2026/sqlite-src-3540100.zip) | [libsqlite](https://github.com/termux/termux-packages/tree/d08cf6a8e256be9c9fc019430f6af5833d726980/packages/libsqlite) | `387e7f6cad4797b17848c07d453dc6606917bb356a6cfe5a3abafd38c240c71b` |
| [OpenSSL 3.6.5](https://github.com/openssl/openssl/releases/download/openssl-3.6.5/openssl-3.6.5.tar.gz) | [openssl](https://github.com/termux/termux-packages/tree/d08cf6a8e256be9c9fc019430f6af5833d726980/packages/openssl) | `a2157c2830efdec3788939b00c9b0638306d3f0bbb76dc4832ee503bb397df98` |
| [zlib 1.4](https://github.com/madler/zlib/releases/download/v1.4/zlib-1.4.tar.xz) | [zlib](https://github.com/termux/termux-packages/tree/d08cf6a8e256be9c9fc019430f6af5833d726980/packages/zlib) | `4f11c512053d7bab8d9e9b89bde3575add3e4c50a383b42ef6cb837035fc5a7c` |

### Python packages

The pinned upstream runtime uses the following PyPI releases.
Mutagen is GPL-2.0-or-later. Certifi and the duplicate CA bundle
are covered by [MPL 2.0](https://www.mozilla.org/MPL/2.0/).
The source archives include the readable Python modules and notices.

| Source or wheel | SHA-256 |
| --- | --- |
| [mutagen 1.48.1 source](https://files.pythonhosted.org/packages/df/70/1675da133ea92227da41bf5b24e1c66be597ff736a1533ade41da986852f/mutagen-1.48.1.tar.gz) | `8f95637ab9f6f305cec6bd1294e197debe207998e3e068596563c74f86b0a173` |
| [mutagen 1.48.1 Python wheel](https://files.pythonhosted.org/packages/47/d8/a29e4e3991765e7ce4ed1f7e4074fe1ba9da03e0048639734de60f9cadb9/mutagen-1.48.1-py3-none-any.whl) | `4f077fe87d3fc7fba259aa63d8c026b18382ca6a42ef37c61e16f1b1b5b82fe7` |
| [certifi 2026.10.23 source](https://files.pythonhosted.org/packages/fd/11/b524cbd9bbdaca58608e4cf4053fd463417549e1959fa8d3aa18319f9555/certifi-2026.10.23.tar.gz) | `a9895e6e2758b371e0545e321a3a8fd1fcfd9829ada8824a936dfb16aaaf36cd` |
| [certifi 2026.10.23 Python wheel](https://files.pythonhosted.org/packages/32/d1/a3652fe2c19134d0d15922177821d863cbd7e842d53a21bbe7e8e3a1b5ac/certifi-2026.10.23-py3-none-any.whl) | `e9b54de76e530bb6cf0ccd036787103acb58fd42ba930ea8bf948ddbaa2f61d1` |

## Verification scope

The ARM64 inputs and build scripts were checked against the pinned
Git tree. The source archives above were downloaded and their SHA-256
values checked against the recipes and PyPI records. The bundled
Mutagen and certifi package files matched the official wheels after
accounting for installed paths and generated installation metadata.

The packaged Python runtime contains 70 ARM64 ELF files including
the launcher. Their load segments passed the 16 KB alignment check.
All seven relative symlinks resolve inside the package. The retained
libraries' only external dynamic dependencies are Android's `libc.so`,
`libdl.so`, `liblog.so` and `libm.so`. This is a static check.
Independent native recompilation and on-device behavior require separate tests.
