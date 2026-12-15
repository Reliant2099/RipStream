# Android 0.5.2 Java, Kotlin and yt-dlp sources

The [managed source archive](https://github.com/Reliant2099/RipStream/releases/download/android-0.5.2/RipStream-Android-0.5.2-Managed-Sources.zip)
contains editable sources for the Java and Kotlin runtime dependencies,
the Android wrapper, yt-dlp and its JavaScript dependencies. The matching
[release](https://github.com/Reliant2099/RipStream/releases/tag/android-0.5.2)
provides RipStream's application source and the separate native media
and Python sources. This archive has no APK, compiled JARs, Android
libraries, signing keys or native executables.

## Verify the files

1. Compare the ZIP's SHA-256 against the release checksum. For example,
   run `Get-FileHash .\RipStream-Android-0.5.2-Managed-Sources.zip` in
   PowerShell. Use a short extraction path to allow for Java package names.
2. From the extracted folder run `py -3.12 -B verify-managed.py`.
   The script reads the complete per-file inventory in `SHA256SUMS.txt`.
   On Linux or macOS the same script runs with Python 3.12.
3. To check the actual APK inputs, start from the release's application
   source. Follow `Source/Android/README.md` for a Windows unsigned build
   with JDK 17. After restoring dependencies, run
   `py -3.12 -B verify-managed.py --android C:\R\Source\Android`
   in the extracted sources, substituting your own checkout path. This
   additional check compares the lock file, all twelve Maven runtime
   artifacts in `pack/deps` and every file in the bundled yt-dlp zipapp.
   The checks run offline and never execute the downloaded libraries.

## Java and Kotlin

The release uses the runtime artifacts recorded in
`Source/Android/pack/dependencies.lock`. The Windows build script extracts
`classes.jar` from the three AARs. D8 converts these, the nine runtime
JARs and the app classes to DEX. The SDK stub, AAPT2, R8 and apksig
are build tools. They are outside this runtime inventory.

| Maven components | Version | Source folder |
| --- | --- | --- |
| youtubedl-android library, common, ffmpeg | 0.18.1 | `wrapper/` and `maven/` |
| Kotlin standard library | 1.9.25 | `maven/kotlin-stdlib-1.9.25/` |
| JetBrains annotations | 24.1.0 | `maven/annotations-24.1.0/` |
| Apache Commons IO, Lang, Compress, Codec | 2.20.0, 3.18.0, 1.28.0, 1.19.0 | `maven/commons-*/` |
| Jackson core, annotations, databind | 2.18.6 | `maven/jackson-*/` |

The archive's `maven.tsv` lists each Maven Central runtime URL, its
matching `-sources.jar` and POM URLs, all three SHA-256 digests and
the count of Java and Kotlin files. The unmodified source JAR contents
are expanded under `maven/<artifact>-<version>/sources/` beside each
`pom.xml`. In all, there are 2,075 Java or Kotlin source files. The
runtime files matched the pinned SHA-256 values. All 36 runtime, source
and POM files were also compared with Maven Central's SHA-1 sidecars.

Use the POM's project and SCM references and the upstream build system
to rebuild a library independently. A Maven source JAR can omit the
parent project, build plugins and test fixtures. To reproduce RipStream's
normal build, the unsigned pack script fetches the pinned releases.
An independently rebuilt artifact can differ byte for byte. Review any
change to a dependency before updating the local lock.

## Android wrapper

`wrapper/` contains the source, Gradle configuration, upstream native
build notes and license at [youtubedl-android 0.18.1](https://github.com/yausername/youtubedl-android/tree/d725d5c9a18c3a99a13ee0308bf78275dc310760).
All 93 included files matched their Git blob IDs in `wrapper-files.tsv`.
The 16 production Kotlin files matched the three Maven source JARs exactly.
The wrapper carries its own GPLv3 terms in `wrapper/LICENSE`.

To build its managed libraries separately, use JDK 17, Android SDK 34 and
an installed Gradle 8.14.3. Place the verified RipStream resource
`project/app/src/main/res/raw/ytdlp` at `wrapper/library/src/main/res/raw/ytdlp`.
From `wrapper/` run
`gradle :common:assembleRelease :library:assembleRelease :ffmpeg:assembleRelease`.
Use the resulting `classes.jar` files for comparison. No publishing or
signing task is needed. The example app's PNG assets, Gradle wrapper
JAR, upstream native binaries and older bundled yt-dlp were omitted.
The APK uses its own raw resource and the separately documented
native runtime preparation in `Source/Android/pack/native/`.

## yt-dlp and JavaScript

RipStream uses the [2026.12.12 Python zipapp](https://github.com/yt-dlp/yt-dlp/releases/tag/2026.12.12).
Its SHA-256 is `64dc23fcd1838b1c085d20b4e60c63add7d8847f93348f58f28dc91ddf9a07cf`,
matching the publisher's release checksum. The archive's
`zipapp-files.tsv` maps each of its 1,052 files to the matching bytes.

- 1,044 files matched [yt-dlp revision 0a046790](https://github.com/yt-dlp/yt-dlp/tree/0a046790f7f0bbf3b8e8e5d518ed3e1d4f7beb2e),
  counting the copy of `yt_dlp/__main__.py` at the zipapp root. The
  source, Makefile, build scripts, license and third-party notices are in
  `yt-dlp/`. The two generated Python files for version metadata and
  lazy extraction are preserved under `release-generated/`.
- Six files matched the [yt-dlp-ejs 0.9.0 wheel](https://pypi.org/project/yt-dlp-ejs/0.9.0/#files)
  pinned by the upstream Makefile. Its SHA-256 is
  `26645e3c6ef8cf9fe1ecd99fbbc56c4e2571ee00d0e405bf042b8ceeed55659b`.
  The editable TypeScript, Python, build scripts, lock files and license
  in `ejs/` came from the PyPI source distribution with SHA-256
  `2a2c83c142f2db31bb088bbd40eb29ea3cd4740d501d7d4d895a7d29f3582561`.
  The two matching generated JavaScript files are also included.
- `js/` contains [Meriyah 7.4.2](https://github.com/meriyah/meriyah/tree/1029b9b038b6459e217ec5d25e62b07296230cee)
  and [Astring 1.9.0](https://github.com/davidbonnet/astring/tree/96dfb2b347fc7e4f359b26579198097b9f0b1256)
  sources, build files and licenses. The npm archives matched the
  SHA-512 integrity values in `ejs/package-lock.json`. The repository
  revisions come from the respective npm release metadata. Preserve
  the ISC, MIT and Unlicense notices in the sources and `licenses/`.

To regenerate the JavaScript, follow `ejs/README.md` and run
`python hatch_build.py` with a supported JavaScript runtime. For an
upstream-style zipapp build, use a disposable Unix build folder with
Python 3, pip, GNU Make, zip and unzip. Copy the two generated files
from `release-generated/` into the matching paths in a working copy
of `yt-dlp/`, then run `make yt-dlp-extra` there. This target gets
the pinned EJS wheel. Comparing the file contents avoids relying on
compression or timestamp details. The source checks above did not
recompile every Maven artifact or regenerate the JavaScript bundles.
