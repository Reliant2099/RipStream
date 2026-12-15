# RipStream Android 0.5 · private development build

A standalone Java application for Android 10 and newer on ARM64.
Open the project folder for the app source. No PC service, API key,
browser profile or account credentials are needed. Google handles sign-in
for owner exports. The Windows edition is separate.

Version 0.5 (build 5) keeps the app ID `app.cutroom.phone`. This repository
offers Android source only. The unsigned APK is for verification only.
The earlier 0.4 beta (build 4) started a new signing identity for fresh installs.
It cannot upgrade the original 0.3 APK.
New files go to Downloads/RipStream. Batch resume still recognizes
unchanged files previously saved by this installation in Downloads/Cutroom.

## Batch recovery in the development build

These changes are new in 0.5.

- If a batch finishes with errors, review the failed titles that remain selected and retry. A stopped job or a connection failure can leave the original selection in place. Retry in the same format to skip completed items.
- After an interruption, choose the files or link again. Before the next job, RipStream checks the last save, removes its own incomplete copy or verifies the published bytes and repairs batch history. It keeps no permanent permission to the source documents.
- For individually selected files, RipStream reads each selected recording into temporary storage and checks its SHA-256 digest. This detects replacements even if the filename and length stay the same. Allow space for this check. For older 0.4 entries, original copies can be verified byte for byte. A converted recording from that version may be saved once more because its source digest is unknown.

## Checking for updates

At launch the app checks a public [version file](https://raw.githubusercontent.com/Reliant2099/RipStream-Updates/main/versions.json)
in the background. A successful check is cached for 24 hours. After a
failure the app retries on the next launch at least an hour later.
Tap **Check for updates** beside **About RipStream** to check immediately.
The request contains no credentials, links, export files or download history.

When a newer Android build is listed, tap **Update to …** to
open the Android tab on the RipStream download page. If the feed is unavailable,
the manual check offers **View downloads**. Check the version and hash there.
The public repository currently offers Android source only. The app never downloads or installs an APK automatically.
Future updates must use the same certificate as the installed beta.
Keep the app installed to preserve its settings and batch history.

## First build without a signing key

Use 64-bit Windows, PowerShell, OpenJDK 17 and the Windows curl.exe and
tar.exe tools. Set JAVA_HOME to the JDK directory. Open PowerShell in
this Source/Android folder. Keep the checkout path short and use plain
ASCII characters for the Android test runner.

    & "$env:JAVA_HOME\bin\javac.exe" -version
    & .\pack\webp\Rebuild.ps1 -Install
    & .\pack\Build.ps1 -Unsigned

The WebP step downloads the pinned WebP source, the Windows NDK r30
archive (728 MB) and the FFmpeg package. It builds and verifies
[five ARM64 libraries](pack/webp/README.md) in the checkout. Git ignores
these generated files. Run this step once per checkout. Existing files
are preserved. With a populated cache, add `-Offline` to both scripts.

The APK step downloads any missing files from the 16 entries in
`pack/dependencies.lock` over HTTPS and checks their SHA-256 hashes.
For later builds, use `& .\pack\Build.ps1 -Unsigned -Offline`. The output
`pack/RipStream-unsigned.apk` is for verification only. This step skips
key generation and signing. No separate Android SDK, Android Studio or
Gradle installation is needed. The Gradle project under `project/`
is for IDE use. Only the [Windows pack script](pack/README.md) prepares
the corrected nested FFmpeg runtime and bundles all third-party notices.

## Run the tests

Run the unsigned build first, then run the following in this folder.

    & .\check\library.ps1
    & .\check\check.ps1

The first command downloads test dependencies from Google Maven and
Maven Central. It checks the 40 hashes in `check/dependencies.lock`.
Run it again with `-Offline` to check the local cache without a network
connection. No Gradle installation is needed.
The second command runs 19 Android 15 Robolectric tests and three Java
tests of the APK and scanner. Look for `OK (22 tests)`. Rendered PNGs appear
under `check/`. Tests cover UI, sharing, Takeout imports, cancellation,
failed batches, replaced documents, record recovery and update checks.
They do not run the ARM64 media tools. Test conversion and playback on
real devices with 4 KB and 16 KB pages. The [strict APK check](pack/README.md#native-compatibility)
passes for the 0.5 development build. The earlier 0.4 APK has
five incompatible libraries on 16 KB devices.

## Installing a private test build

On Android 10+ ARM64, verify the checksum of the signed private APK
`RipStream-Android-0.5-arm64.apk`. Open it in Files and choose Update over
0.4 or Install for a new device. Keep Play Protect enabled. If Android
reports a signature conflict, stop and keep the existing installation.

The 0.4 signing certificate SHA-256 is
`e0d96d026a9ad24ff987b30f477d4dc98ec6d0ec71d3eb301ce8ba966d5e116d`.
This is a public fingerprint. The private key and its Windows account
protected password stay under `%LOCALAPPDATA%\Cutroom\AndroidSigning`,
outside OneDrive, release archives and Git. Keep that directory and Windows
account intact. Before migrating or resetting the PC, arrange an encrypted,
recoverable offline key backup. A copy of the protected password alone
cannot be decrypted under an unrelated account.

The 0.5 candidate already advances versionCode to 5 in AndroidManifest.xml
and the Gradle file. Keep those values, versionName and About in sync
for later releases. When authorized to prepare a signed private candidate
after the unsigned checks, use the same Windows user to run

    & .\pack\Build.ps1 -SignPrivateBeta -Offline -Require16K

The build checks the pinned certificate, v2/v3 signatures, payload and
component notices before copying `pack/RipStream.apk`. It never generates
a replacement key. The 0.3 signing identity is separate and only relevant
to the old handoff. Never share either key or its password in chat.

## Source

- MainActivity.java handles typed, pasted and shared text, format choice,
  the review checklist and the progress display.
- AppUpdates.java reads up to 16 KiB from the fixed HTTPS feed, rejects
  redirects and validates the Android version and release tag. The app
  compares numeric build codes with the installed package version code.
- DownloadService.java manages one foreground transfer at a time. Its
  notification hides links and recording titles. Jobs stay in memory.
- OwnerArchive.java indexes user-selected YouTube Takeout ZIP parts and
  saved media. It matches playlist entries by ID or unambiguous title,
  checks archive paths and reads selected members in order. The original
  copy mode preserves the member data. Android grants URI access through
  its system picker. The application stores no permanent URI grants for
  the source files. Owner imports do not need a signed-in browser profile.
- MediaEngine.java validates the supported URLs and builds a public list
  with yt-dlp. It uses FFmpeg to package streams or convert one recording
  at a time. It writes through MediaStore.Downloads, keeps the row pending
  during the copy and removes canceled rows. A local preference maps
  completed batch IDs and formats to the file URI, name, size and date.
- PendingSave.java records the in-progress output URI, optional batch key,
  byte count and content digest in app-private storage. Recovery runs
  before a new job. It never resumes a source download automatically.
- The raw yt-dlp resource and native media packages are third-party
  components. Open **About RipStream → Notices** in the development build
  to read the bundled notices offline. See pack\notices\Components.txt
  and the license files for the source copies.

## Handoff changes

The original handoff shipped Android 0.3. The Windows
scripts use JAVA_HOME, support unsigned verification and omit
the unused demo path. The test library lock reflects the Gradle 8.11.1
resolution of `check/build.gradle`. Generated files, test caches and signing keys
are excluded from the handoff. The licensed raw yt-dlp zipapp remains
in `project/app/src/main/res/raw/ytdlp` because the app requires it.

