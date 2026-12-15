# RipStream Android 0.4

A standalone Java application for Android 10 and newer on ARM64.
Open the project folder for the app source. No PC service, API key,
browser profile or account credentials are needed. Google handles sign-in
for owner exports. The Windows edition is separate.

Version 0.4 (build 4) keeps the app ID `app.cutroom.phone` and starts a
new signing identity for fresh installs. It cannot upgrade the original 0.3 APK.
New files go to Downloads/RipStream. Batch resume still recognizes
unchanged files previously saved by this installation in Downloads/Cutroom.

## Checking for updates

At launch the app checks a public [version file](https://raw.githubusercontent.com/Reliant2099/RipStream-Updates/main/versions.json)
in the background. A successful check is cached for 24 hours. After a
failure the app retries on the next launch at least an hour later.
Tap **Check for updates** beside **About RipStream** to check immediately.
The request contains no credentials, links, export files or download history.

When a newer Android build is listed, tap **Update to … on GitHub** to
open its release page. If the feed is unavailable, the manual check offers
**View releases**. The [public Android 0.5.1 preview](https://github.com/Reliant2099/RipStream/releases/tag/android-0.5.1)
includes a signed APK and matching sources. Check its [checksum](https://reliant2099.github.io/RipStream-Site/#android),
then open the APK and tap **Update** over a matching 0.4 or 0.5 installation.
The app never downloads or installs an APK automatically.
Future updates must use the same certificate as the installed beta.
Keep the app installed to preserve its settings and batch history.

## First build without a signing key

Use 64-bit Windows, PowerShell, OpenJDK 17 and the Windows curl.exe and
tar.exe tools. Set JAVA_HOME to the JDK directory. Open PowerShell in
this Source/Android folder. Keep the checkout path short and use plain
ASCII characters for the Android test runner.

    & "$env:JAVA_HOME\bin\javac.exe" -version
    & .\pack\Build.ps1 -Unsigned

The first build downloads the 16 tools and libraries in
`pack/dependencies.lock` over HTTPS and checks their SHA-256 hashes.
After that, use `& .\pack\Build.ps1 -Unsigned -Offline`. The output
`pack/RipStream-unsigned.apk` is for verification only. This step skips
key generation and signing. No Android SDK, Android Studio or Gradle
installation is needed for this build. The Gradle project under
`project/` is included for IDE use. The Windows pack script is the
reference build. See `pack/README.md` for troubleshooting.

## Run the tests

Run the unsigned build first, then run the following in this folder.

    & .\check\library.ps1
    & .\check\check.ps1

The first command downloads test dependencies from Google Maven and
Maven Central. It checks the 40 hashes in `check/dependencies.lock`.
Run it again with `-Offline` to check the local cache without a network
connection. No Gradle installation is needed.
The second command runs eleven tests offline with Android 15 Robolectric.
Look for `OK (11 tests)`. The rendered PNGs appear under `check/`. These
tests cover UI, sharing, Takeout imports, cancellation, repeat batches and
update checks using local fixtures.
They do not execute the native ARM64 media tools. Try a short recording
on a real phone before relying on a batch. Some bundled FFmpeg libraries
may be incompatible with devices using 16 KB memory pages.

## Installing a private test build

If you already have the signed 0.4 beta on a fresh Android 10+ ARM64
device, verify its origin and checksum, then open it in Files and choose
Install. Keep Play Protect enabled. If Android
reports a signature conflict, stop and keep the existing installation.

The 0.4 signing certificate SHA-256 is
`e0d96d026a9ad24ff987b30f477d4dc98ec6d0ec71d3eb301ce8ba966d5e116d`.
This is a public fingerprint. The private key and its Windows account
protected password stay under `%LOCALAPPDATA%\Cutroom\AndroidSigning`,
outside OneDrive, release archives and Git. Keep that directory and Windows
account intact. Before migrating or resetting the PC, arrange an encrypted,
recoverable offline key backup. A copy of the protected password alone
cannot be decrypted under an unrelated account.

For the next private beta, increase versionCode in both AndroidManifest.xml
and the Gradle file and update versionName and About. After unsigned checks
and tests, use the same Windows user to run

    & .\pack\Build.ps1 -SignPrivateBeta -Offline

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
- The raw yt-dlp resource and native media packages are third-party
  components. See pack\notices\Components.txt and the license files.

## Handoff changes

The original handoff shipped Android 0.3. The Windows
scripts use JAVA_HOME, support unsigned verification and omit
the unused demo path. The test library lock reflects the Gradle 8.11.1
resolution of `check/build.gradle`. Generated files, test caches and signing keys
are excluded from the handoff. The licensed raw yt-dlp zipapp remains
in `project/app/src/main/res/raw/ytdlp` because the app requires it.

