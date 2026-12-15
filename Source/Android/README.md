# RipStream Android 0.5.2 · ARM64 preview

A standalone Java application for Android 10 and newer on ARM64.
Open the project folder for the app source. No PC service, API key,
browser profile or account credentials are needed. Google handles sign-in
for owner exports. The Windows edition is separate.

[Download the signed APK](https://github.com/Reliant2099/RipStream/releases/download/android-0.5.2/RipStream-Android-0.5.2-arm64.apk) · [Checksums and matching sources](https://github.com/Reliant2099/RipStream/releases/tag/android-0.5.2)

Version 0.5.2 (build 7) keeps the app ID `app.cutroom.phone`. It adds
link guidance for social apps and browsers and clears the field after
a successful single download. The native runtimes are unchanged from 0.5.1.
Use the signed APK for installation. The unsigned APK is for verification only.
The earlier 0.4 beta (build 4) started a new signing identity for fresh installs.
It cannot upgrade the original 0.3 APK.
New files go to Downloads/RipStream. Batch resume still recognizes
unchanged files previously saved by this installation in Downloads/Cutroom.

## Sharing a video on Android

1. Open an individual public video in the social app. Tap **Share** and choose **RipStream** if Android offers it. Otherwise, look for **Copy link** on the video and tap **Paste** in RipStream. Menu names vary by app.
2. Check the link under **One video**. Choose **Video** or **Audio**, then tap **Download video** or **Download audio track**. Sharing alone never starts a download.
3. Tap **Open downloads** and look in the RipStream folder.

### When RipStream asks for a direct video link

Stay in **One video** if you see “Paste a direct video link or choose channel and playlist mode.” **Channel or playlist** is for YouTube playlists and channels.

| What you see | Where to get the video link |
| --- | --- |
| **Facebook** · `facebook.com/share/r/…` | Facebook’s **Share → Copy link** can give you a short link. If you’re in the app, try pasting that link into Brave and opening it. Once the Reel is playing on its own page, copy the URL from **Brave’s address bar** or use **Brave’s Share menu**. Look for `facebook.com/reel/` followed by digits. |
| **Instagram** · `instagram.com/direct/t/…` | This address opens a conversation. Open the Reel in the chat, then use the Reel’s **Share** or **⋯** menu and choose **Copy link**. In Brave, look for **Share to → Copy link**. A Reel address looks like `instagram.com/reel/…`. Keep chat links private. |
| **Instagram** · `instagram.com/reels/` with no code | This opens the feed. Choose one Reel and copy its link from the Reel’s menu. |
| **Other short links** · `fb.watch/…`, `instagram.com/share/…`, `vm.tiktok.com/…` or `vt.tiktok.com/…` | Open the link in a browser. If it takes you to an individual public video, copy the full address after the page loads. |

Tap **Paste** to replace the link. In 0.5.1 and earlier, clear the field first to bring **Paste** back. If RipStream accepts the link but the download fails, check whether the video plays while signed out. RipStream cannot use your social app’s sign-in.

**In 0.5.2**, RipStream shows tips under the field for recognized short links, Instagram chats and the Reels feed. You can tap **Paste** right there. A successful single video or audio download clears the field and keeps the result visible. A stopped or failed download keeps the link for retry. Batch selections are unchanged.

## Batch recovery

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
The app never downloads or installs an APK automatically.
Future updates must use the same certificate as the installed beta.
Keep the app installed to preserve its settings and batch history.

## First build without a signing key

Use Windows x64, OpenJDK 17, Python 3.12 and the built-in curl and tar.
Set JAVA_HOME to the JDK directory. Open PowerShell in `Source/Android`.
Use a short checkout path and plain ASCII characters for the test runner.

    & "$env:JAVA_HOME\bin\javac.exe" -version
    & .\pack\Build.ps1 -Unsigned

The pack script checks the 16 SHA-256 values in `pack/dependencies.lock`
and six ARM64 inputs in [prepare.py](pack/native/prepare.py).
It uses the AARs for managed classes only. It obtains native files
from a separate pinned revision, normalizes their filenames and
repackages the two runtime archives without changing the executables.
On a populated cache add `-Offline`. Pass `-Python C:\Path\python.exe`
if you do not use the Windows `py` launcher.

For an unsigned build, inspect `pack/RipStream-unsigned.apk`. You can
sign your own build with your own Android certificate to install it on
a separate test device. The Gradle project is for IDE use. Only the
[pack script](pack/README.md) prepares the verified public runtime
and the complete notices. Do not distribute a Gradle-generated APK.

## License and corresponding source

The original RipStream Android application code in this directory is
licensed under [GNU GPL version 3](LICENSE) only. You may redistribute
it and modified versions, including commercially, under those terms.
There is no warranty. This grant is specific to Android. Third-party
works retain their own licenses and attribution notices.

The [0.5.2 release](https://github.com/Reliant2099/RipStream/releases/tag/android-0.5.2)
offers the exact application source in the tagged repository plus three
source packages. Download all four to obtain the corresponding source.
Build recipes and component hashes are documented separately for
[the media tools and QuickJS-NG](pack/native/MediaSources.md),
[Python and its libraries](pack/native/PythonSources.md) and
[the Java, Kotlin and yt-dlp components](pack/native/ManagedSources.md).
The app displays the license texts in **About RipStream \u2192 Notices**.

## Run the tests

Run the unsigned build first, then run the following in this folder.

    & .\check\library.ps1
    & .\check\check.ps1

The first command downloads test dependencies from Google Maven and
Maven Central. It checks the 40 hashes in `check/dependencies.lock`.
Run it again with `-Offline` to check the local cache without a network
connection. No Gradle installation is needed.
The second command runs 25 Android 15 Robolectric tests and three Java
tests of the APK and scanner. Look for `OK (28 tests)`. Rendered PNGs appear
under `check/`. Tests cover UI, app shares, Reel link guidance, clearing
the field after a successful download, Takeout imports, cancellation,
failed batches, replaced documents, record recovery and update checks.
They do not run the ARM64 media tools. Test conversion and playback on
real devices with 4 KB and 16 KB pages. The [strict APK check](pack/README.md#native-compatibility)
passes for all 81 native files in 0.5.2. The earlier 0.4 APK has
five incompatible libraries on 16 KB devices.

## Installing the public preview

On Android 10+ ARM64, verify the checksum of the signed APK
`RipStream-Android-0.5.2-arm64.apk`. Open it in Files and choose Update over
a matching 0.4 or 0.5 beta or Install for a new device. Keep Play Protect enabled. If Android
reports a signature conflict, stop and keep the existing installation.

The 0.4 signing certificate SHA-256 is
`e0d96d026a9ad24ff987b30f477d4dc98ec6d0ec71d3eb301ce8ba966d5e116d`.
This is a public fingerprint. The private key and its Windows account
protected password stay under `%LOCALAPPDATA%\Cutroom\AndroidSigning`,
outside OneDrive, release archives and Git. Keep that directory and Windows
account intact. Before migrating or resetting the PC, arrange an encrypted,
recoverable offline key backup. A copy of the protected password alone
cannot be decrypted under an unrelated account.

Keep versionCode and versionName in AndroidManifest.xml and the Gradle file
in sync with the pack script, notices and About for later releases.
When authorized to prepare a signed candidate
after the unsigned checks, use the same Windows user to run

    & .\pack\Build.ps1 -SignPrivateBeta -Offline -Require16K

The build checks the pinned certificate, v2/v3 signatures, payload and
component notices before copying `pack/RipStream-Android-0.5.2-arm64.apk`. It never generates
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
  components. Open **About RipStream → Notices** in the installed app
  to read the bundled notices offline. See pack\notices\Components.txt
  and the license files for the source copies.

## Handoff changes

The original handoff shipped Android 0.3. The Windows
scripts use JAVA_HOME, support unsigned verification and omit
the unused demo path. The test library lock reflects the Gradle 8.11.1
resolution of `check/build.gradle`. Generated files, test caches and signing keys
are excluded from the handoff. The licensed raw yt-dlp zipapp remains
in `project/app/src/main/res/raw/ytdlp` because the app requires it.

