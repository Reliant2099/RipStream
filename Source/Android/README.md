# RipStream Android 0.5.3 · ARM64 preview

Save a public video or audio track on **Android 10 or newer, ARM64**.
RipStream runs on your phone and downloads links while signed out.
For private YouTube uploads, [import files you exported](#import-your-own-youtube-uploads).

[Download the signed APK](https://github.com/Reliant2099/RipStream/releases/download/android-0.5.3/RipStream-Android-0.5.3-arm64.apk) · [Checksums and matching sources](https://github.com/Reliant2099/RipStream/releases/tag/android-0.5.3)

## Installing the public preview

1. Compare the SHA-256 of `RipStream-Android-0.5.3-arm64.apk` with the
   [published checksum](https://reliant2099.github.io/RipStream-Site/#checksums).
   Stop if they differ. Keep Play Protect enabled.
2. Open the signed APK in Files. Tap **Install** for a new installation or
   **Update** over a matching 0.4 or 0.5 build to keep your batch history.
3. If Android reports a signature conflict, keep the existing app installed.
   Version 0.3 used a different signing key and cannot update in place.
   The unsigned APK from a local build is for verification only.

## Read the manual offline

In 0.5.3, tap **About RipStream → User manual**. The guide opens at
the Android chapter. Use **Links** for Reel addresses, **Uploads** for
your own recordings or **Help** for troubleshooting. Search or open the
chapter menu to browse all 14 chapters. Tap **Close** to return to the app.

Tap **Save PDF** and choose a location in the system file picker to keep
a copy for reading or printing. You can save the PDF even if Android’s
web viewer is unavailable. Both editions come with the app. The reader
keeps web links and browser downloads disabled.

## Sharing a video on Android

1. Open a public video you have permission to save. Tap **Share** and
   choose **RipStream** if Android offers it. If no link comes through,
   choose **Copy link** on the video and tap **Paste** in RipStream.
2. Check the link under **One video**. Choose **Video** or **Audio**.
   Keep **Best available** to copy the selected streams without re-encoding, or choose
   **MP4 for editing** or **MP3 · 320 kbps** for a specific format.
3. Tap **Download video** or **Download audio track**. Sharing alone never
   starts a download. Tap **Open downloads** to find the result in `Downloads/RipStream`.

After a successful single download, RipStream clears the link, brings back **Paste**
and keeps the result visible. A stopped or failed download keeps the link for retry.
Wait for the current transfer to finish before sharing another video.

### When RipStream asks for a direct video link

Stay in **One video** for Reels. Older versions may say “Paste a direct
video link or choose channel and playlist mode.” **Channel or playlist**
is for YouTube collections.

In 0.5.2 and later, a tip under the field explains recognized share, chat and feed
links. **Download** stays disabled until you replace the flagged link.
Tap **Paste** beside the link. If **Paste** is hidden, clear the field first.

| What you see | Where to get the video link |
| --- | --- |
| **Facebook** · `facebook.com/share/r/…` | Facebook’s **Share → Copy link** in Brave can give you a short link. Open the Reel on its own page in Brave. Once it loads, copy the URL from **Brave’s address bar** or use **Brave’s Share menu**. Look for `facebook.com/reel/` followed by digits. |
| **Instagram** · `instagram.com/direct/t/…` | This address opens a conversation. Open the Reel in the chat, then use the Reel’s **Share** or **⋯** menu and choose **Copy link**. In Brave, look for **Share to → Copy link**. A Reel address looks like `instagram.com/reel/…`. Keep chat links private. |
| **Instagram** · `instagram.com/reels/` with no code | This opens the feed. Choose one Reel and copy its link from the Reel’s menu. |
| **Other short links** · `fb.watch/…`, `instagram.com/share/…`, `vm.tiktok.com/…`, `vt.tiktok.com/…` or `tiktok.com/t/…` | Open the link in a browser. If it takes you to an individual public video, copy the full address after the page loads. |

If the link is accepted but the download fails, check whether the video
plays while signed out and whether there’s room for both the temporary
and finished files. A site can still restrict downloads.

## Save a public YouTube collection

1. Choose **Channel or playlist**, paste a public YouTube channel or
   playlist link and tap **Preview recordings**.
2. Tap **Review titles** to change the selection, then **Apply**.
3. Choose a format and check the number of items on the download button
   before tapping it.

The preview skips duplicate IDs, private videos and live or upcoming
streams. For lists over 10,000 entries, use smaller playlists.

## Import your own YouTube uploads

1. Tap **Sign in · My uploads**. Use **YouTube Studio** to save a recording
   or **Google Takeout** to export videos, video metadata and playlists as
   ZIP files. Google handles sign-in.
2. In RipStream, tap **Choose ZIPs or videos** and select the recording
   or all ZIP parts together. Check **Review titles** and tap **Apply**.
3. Choose **Video → Original file** for an unchanged copy, or choose a
   conversion format, then tap the save button. **Back to links** returns
   to public downloads.

## Batch recovery

- After a successful batch the link and selection stay in place. If a batch finishes with errors, review the failed titles that remain selected and retry. A stopped job or a connection failure can leave the original selection in place. Retry in the same format to skip unchanged files previously saved by this installation in `Downloads/RipStream` or the older `Downloads/Cutroom` folder.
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

The [application source ZIP](https://github.com/Reliant2099/RipStream/releases/download/android-0.5.3/RipStream-Android-0.5.3-App-Sources.zip)
includes both generated manuals. From a Git checkout, [prepare the manual
files](pack/README.md#prepare-the-offline-manual) before building.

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

RipStream’s original code is licensed under [GNU GPL version 3](LICENSE)
only. See the [project license](../../README.md#license). Third-party
components retain their own licenses and attribution notices.

The [0.5.3 release](https://github.com/Reliant2099/RipStream/releases/tag/android-0.5.3)
includes four source ZIPs. Download the App, Managed, Media and Python
source packages to obtain the corresponding source.
Build recipes and component hashes are documented separately for
[the media tools and QuickJS-NG](pack/native/MediaSources.md),
[Python and its libraries](pack/native/PythonSources.md) and
[the Java, Kotlin and yt-dlp components](pack/native/ManagedSources.md).
The app displays the license texts in **About RipStream → Notices**.

## Run the tests

Run the unsigned build first, then run the following in this folder.

    & .\check\library.ps1
    & .\check\check.ps1

The first command downloads test dependencies from Google Maven and
Maven Central. It checks the 40 hashes in `check/dependencies.lock`.
Run it again with `-Offline` to check the local cache without a network
connection. No Gradle installation is needed.
The second command runs 28 Android 15 Robolectric tests and three Java
tests of the APK and scanner. Look for `OK (31 tests)`. Rendered PNGs appear
under `check/`. Tests cover UI, app shares, Reel link guidance, clearing
the field after a successful download, Takeout imports, cancellation,
failed batches, replaced documents, record recovery, update checks,
offline chapter navigation, blocked web requests and PDF export.
They do not run the ARM64 media tools. Test conversion and playback on
real devices with 4 KB and 16 KB pages. The [strict APK check](pack/README.md#native-compatibility)
passes for all 81 native files in 0.5.3. The earlier 0.4 APK has
five incompatible libraries on 16 KB devices.

## Signing release candidates

Version 0.5.3 (build 8) keeps the app ID `app.cutroom.phone` and uses
the same native runtimes as 0.5.2.

The signing certificate used since 0.4 has SHA-256 fingerprint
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
component notices before copying `pack/RipStream-Android-0.5.3-arm64.apk`. It never generates
a replacement key. The 0.3 signing identity is separate and only relevant
to the old handoff. Never share either key or its password in chat.

## Source

- MainActivity.java handles typed, pasted and shared text, format choice,
  the review checklist and the progress display.
- ManualDialog.java opens the bundled HTML with network, filesystem and
  content-provider access disabled in the viewer. The manual’s script
  supports chapter navigation and search without a native bridge. Only
  **Save PDF** asks the system for a destination.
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

