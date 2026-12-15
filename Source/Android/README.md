# RipStream Android 0.4 development build

A standalone Java application for Android 10 and newer on ARM64.
Open the project folder for the app source. No PC service, API key,
browser profile or account credentials are needed. Google handles sign-in
for owner exports. The Windows edition is separate.

Version 0.4 (build 4) keeps the app ID `app.cutroom.phone` for in-place upgrades.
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
**View releases**. Access to the private repository may require signing in
on GitHub. The app never downloads or installs an APK automatically.
Use only an APK signed with the original key and keep the old app installed.
The check requires a published feed. This source change publishes no files.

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

The released APK uses Android ID `app.cutroom.phone`, version code 3,
version name 0.3, minimum API 29, target API 35 and ABI `arm64-v8a`.
Its public signing certificate SHA-256 is
`79d1d578e171cf234178c400e9066801bd1c2bfb55a41b42ef3907b476b555ff`.

For in-place updates, the owner can separately transfer the original
`pack/local/cutroom-debug.p12` using encrypted removable storage.
Place it under the same relative path here before the first signed build.
The key is absent from this handoff. Keep it private and out of chat,
source control, cloud sync and project archives. Preserve the existing
app ID and increment versionCode in both AndroidManifest.xml and the
app Gradle file for a new release. Update versionName and the About text.

    & .\pack\Build.ps1 -Offline

The signed build creates `pack/RipStream.apk`. Without the old key this
command creates a fresh private test key. An APK signed with a new key
cannot update the previous installation. Uninstalling the existing app
would erase local settings and completed-batch history. Verify the printed
certificate fingerprint before installing an update. The test key uses a
public debug password and is unsuitable for publishing.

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

