# RipStream 1.6.6 for Windows x64

Use RipStream on Windows 10 or 11 x64 with .NET Framework 4.8.
Choose [From link](#online-video) to save one video or its audio,
[From file](#convert-a-local-file) to convert a recording on your PC, or
[Channels & playlists](#channels-and-playlists) to review a list of videos.
Use recordings you own or have permission to save.

[Install RipStream](../Packaging/Windows-setup.md) · [Connect a browser](#browser-links) · [Sign in for one job](#one-time-sign-in) · [Build from source](#build-test-and-run)

## Windows availability and updates

The [public installer](https://reliant2099.github.io/RipStream-Site/#windows)
is unsigned. Check the EXE’s SHA-256 against the Windows tab before opening it.
Close RipStream and keep any portable copy until you’ve tried the installation.
Setup installs for your account and downloads up to 188 MB of verified tools
from their publishers on GitHub. In Start, open **RipStream** to use the app
or choose **RipStream user manual** (HTML) or **RipStream user manual (PDF)**
to read the guide offline. Both shortcuts are included in 1.6.6 (build 8).

RipStream clears the link after a successful download.
If you cancel or a download fails, the link stays available for retry.

RipStream checks GitHub for Windows updates at launch. It caches the
version list for a day in `%LOCALAPPDATA%\Cutroom\updates-v2.json`. After a
failed check it retries on the next launch after an hour. Choose **Check
for updates** or **Retry update check** in the title bar to bypass the cache.
**View update** opens the Windows tab of the [download page](https://reliant2099.github.io/RipStream-Site/#windows).
If the check keeps failing, go directly to that tab. Close RipStream
before running the verified installer.

To verify a completed build against the live public feed, run
`.\tests\verify_update.ps1 -AppPath PATH_TO_VERIFIED_EXE` with the
matching inventory beside the EXE. This optional check needs internet
access and does not need GitHub sign-in.

Older portable kits may include GitHub CLI 2.107.0 in `Optional`.
If the public feed is unavailable, RipStream checks that copy’s SHA-256
before making a read-only request with an existing GitHub CLI sign-in.
The public installer omits `Optional/gh.exe`, so this fallback is disabled.

From the checkout root, double-click **Check for Windows updates.cmd**.
It downloads the Windows installer listed in the public feed and verifies the size and SHA-256 against the matching GitHub release. It leaves existing files alone and never launches the installer. To check without downloading, run `./Source/Windows/Get-WindowsUpdate.ps1 -CheckOnly`.

For a new preview, test the [public installer](../Packaging/Windows-setup.md) before updating the [feed](../../updates/README.md). Use a new Windows release tag and one matching `RipStream-Setup-VERSION-x64.exe`. Keep settings, downloads, sign-in data and signing keys out of release files.

## Build, test and run

The WPF project needs an interactive Windows desktop, PowerShell and the
.NET Framework 4.8 C# compiler. The core build needs no SDK download or
NuGet restore. Use a short, writable checkout path for the test files.

The portable handoff includes the tools and sample under `Apps\Windows`.
For a fresh checkout, create `Apps\Windows\tools` at the repository root.
Obtain the four executables listed in [Components.txt](Components.txt)
from the linked releases. Verify their hashes and include the license files.
Copy [sample.mp4](../Manual/sample.mp4) to `Apps\Windows\Sample clip.mp4`.

Start PowerShell at the repository root. The copy step takes roughly
330 MiB. Repeat it whenever the supplied tools change.

~~~powershell
Set-Location -LiteralPath .\Source\Windows
.\build.ps1
Copy-Item -LiteralPath ..\..\Apps\Windows\tools -Destination .\bin -Recurse -Force
.\tests\test.ps1
.\tests\ui.ps1
~~~

Launch your local build with `.\bin\RipStream.exe`. For a quick local
conversion, choose **From file** and select the sample clip provided in
`Apps\Windows`. Keep deno.exe, ffmpeg.exe, ffprobe.exe and yt-dlp.exe
together in `bin\tools`. See Components.txt for versions and hashes.

The build renders the layout, creates the app icon and compiles
`bin\RipStream.exe`. It writes previews to `obj`. It does not register a
browser protocol or contact any service. The previews use fictional file
paths and twice the window resolution. Leave `bin` and `obj` out of a source handoff.

For a test-only pass without copying tools, use the following command from
`Source\Windows`. It builds the core tests directly from source.

~~~powershell
.\tests\test.ps1 -ToolsPath ..\..\Apps\Windows\tools
~~~

## Offline test coverage

- The core suites create synthetic recordings under `obj\tests` and exercise
  naming, link validation, queue selection, cancellation, repeat downloads, session boundaries,
  container copying and FFmpeg encoding. The sign-in tests use synthetic
  data. They never launch Firefox or use saved browser profiles. RegistrationTests
  uses an in-memory registry to exercise fresh registration, a moved or missing
  app, rollback, cancellation, write failures and unrelated handlers.
- The optional UI suite runs against the newly built executable. It opens
  invisible WPF windows with isolated fixtures under `obj\ui`. QueueView
  checks link clearing, scrolling and disabled selection during transfers.
  HandoffView checks valid and malformed browser arguments, hidden Paste
  buttons and the absence of automatic downloads. Both tests use the
  Windows desktop session and leave browser registration unchanged.
  ConversionView uses the built app's WPF startup, isolated preferences
  and the supplied sample clip. It checks trimmed MP4 and full MP3 conversion
  and verifies that the source file stays intact. To check an extracted
  release instead, run `.\tests\ui.ps1 -AppPath "C:\Test\RipStream\RipStream.exe"`.
  The suite uses the tools beside that executable and prefers its bundled sample.
- For the matching extension tests and instructions, see
  [Open in RipStream](../Browser/README.md). Run the desktop and extension
  tests together when changing how browser URLs are recognized.

The compatible namespace, per-user storage, registry ownership marker,
protocol and batch journal still use Cutroom identifiers. Keep those
stable unless you also provide a migration. Running the app normally
uses the same local preferences as the prebuilt copy. Close the other
copy before testing live browser links.

## Online video

1. Open a video on YouTube, Facebook, Instagram, TikTok, X or Vimeo.
   Copy its link. For a post with several videos, RipStream requests the first.
2. Choose **From link** and click **Paste**. To replace an existing link,
   press **Ctrl+L**, then **Ctrl+V**. The site name means RipStream recognizes
   the address. It checks access when you start.
3. For video, choose **MP4** and a resolution. For audio only, choose
   **MP3** and a bitrate. To keep part of the recording, turn on **Trim clip**
   and enter **Start** and **End** times. RipStream downloads the full video
   before trimming.
4. Check **Save to**, then choose **Download MP4** or **Download MP3**.
   Once the file is saved, the link clears for your next paste. Choose
   **Show file** to select the result in File Explorer.

**If a link fails**, open the individual video in your browser and copy
its full address. A feed, profile or chat link may leave out the video ID.
For Instagram, try the Reel’s **Copy link** command. RipStream resolves
supported short links on the same service and downloads signed out by
default. If you can access the video only with your account, see
[One-time sign-in](#one-time-sign-in). Sites may still restrict downloads.

## Browser links

The [browser extension](../Browser/README.md#install-or-update) can send
one video or a collection from Brave, Chrome, Edge or Firefox to the
Windows app. It sends a link and a mode through `cutroom://`. RipStream
checks both and opens the matching page for review. You choose when to
sign in, preview or download.

For a fresh installation, press **F1** and choose **Enable browser links**.
After an upgrade or move, close the previous copy and press **F1** in the
copy you want to use. Choose **Switch browser links…**, check both paths
and confirm. This works even if the old folder is gone. To roll back to
a version without the switch button, disable browser links in the current
copy first, then enable them in the older version.

If RipStream is busy or you already have a link in the field, look for
**Open browser link →** in the title bar. Finish the current job, then
click it to open the incoming link. If browser links are unavailable, use
**Copy link** in the extension and paste it into RipStream.

## Watch now

Paste a YouTube video URL and click **Watch now**. The public preview
opens YouTube in your default browser. Playback never starts a download.
Development builds with the optional player open YouTube in a private
WebView2 window. Choose **Open on YouTube** if playback is restricted,
you need to sign in or the player shows an error.

The core build opens the default browser if the optional player is missing
or incomplete. The offline UI suite checks this fallback with a simulated
browser and verifies the player entry point when the package includes it.
To build the helper beside the developer executable, run
`powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-WatchPlayer.ps1 -CheckRuntime`.
The first run retrieves the pinned WebView2 SDK and verifies its hash. Use
`-Offline -CheckRuntime` once the package is cached. The runtime check opens
an isolated blank page without playing a video.

## Convert a local file

1. Choose **From file** and **Browse…**, press **Ctrl+O**, or drop one
   recording onto RipStream. For a practice run, use `Samples\Sample clip.mp4`
   in the installation folder or the [sample clip](../Manual/sample.mp4).
2. Choose **MP4** for video or **MP3** for audio and select the quality.
   To keep three seconds of the sample, turn on **Trim clip**, set **Start**
   to `0:01` and **End** to `0:04`. Leave **End** blank to keep the rest.
3. Under **Save to**, use **Choose folder…** to pick the output folder. RipStream
   remembers this folder for future single-file conversions.
4. Click **Convert to MP4** or **Convert to MP3**. Once conversion finishes,
   choose **Show file** to find the copy. The original stays in place and
   its path stays in the field so you can make another version.

## Channels and playlists

1. Open **Channels & playlists** and paste a YouTube channel or playlist,
   a Vimeo channel or showcase, or a TikTok profile or collection. If a
   YouTube watch link includes a playlist, **From link** saves one video
   and **Channels & playlists** opens the list.
2. Choose **Preview** for a public list. For **Watch Later**, **Liked videos**
   or a private playlist you can access, choose **Sign in & preview** and
   follow the [account confirmation steps](#one-time-sign-in).
3. Available titles start checked. Clear the boxes beside any you want to
   skip. Use the checkbox above the list to select all or clear the selection.
   Choose **Video** or **Audio only**, then pick a format from the table below.
4. Check **Save to**. RipStream adds a subfolder named for the collection
   under the folder you choose. Check the count on the download button
   (for example, **Download 3 videos**), then click it. Choose **Open folder ↗**
   to find the files. Each title gets a separate file.

| Save as | Best available | Converted format |
| --- | --- | --- |
| **Video** | Copy video and the first available audio track into MP4 or MKV without re-encoding. | **MP4 for editing** encodes H.264 at the original resolution with AAC audio when available. |
| **Audio only** | Keep the original audio in M4A, Opus, MP3 or MKA, depending on the codec. | **MP3** encodes stereo audio at 320 kbps. |

**Missing titles.** A YouTube channel preview looks for uploads, Shorts
and finished streams. A signed-in preview also checks the uploads playlist
when the channel ID is available. YouTube Studio playlist editor links work
too. RipStream skips duplicate IDs, deleted or unavailable videos, live and
upcoming streams, and premium or subscriber-only entries. A service can
return a partial list. Use **Refresh** to try a public preview again.

**Stop or retry.** The queue processes one recording at a time. You can
scroll while it runs. **Stop download** keeps completed files. Hover over
**Failed** for details. A stopped or failed run keeps the link. Sign in
again for a private list. Retry with the same folder and format to skip
unchanged files. An unfinished recording starts over. Once all selected
items are saved or already on disk, the link clears and the results stay
visible for review.

Keep the hidden `.cutroom-batch-v1.tsv` beside the downloads. It records
each completed file’s service, format, ID, name, byte count and last write
time so RipStream can recognize it on a later run.

## One-time sign-in

Use **Sign in…** for a video on YouTube, Facebook, Instagram, X,
TikTok or Vimeo. **Sign in & preview** covers supported YouTube, TikTok
and Vimeo collections. If a short share link requires sign-in to redirect,
open it in your browser first and paste the full video address.

- **Firefox**, **Brave** and **Chrome** open the service's home page in
  a regular tab. Choose the browser you already use. If prompted, choose
  the profile folder. Check the account or YouTube channel in that tab
  and return to RipStream. You can leave the tab open. Use Firefox outside
  containers. Only standard Windows installations and profiles are listed.
- **Separate Firefox** opens a fresh profile in %LOCALAPPDATA%\Cutroom\OneTime.
  Sign in there and close that window without signing out, then return to
  RipStream. Use this option to keep regular profiles separate or if a
  browser blocks access. Chrome and Brave may lock or protect a session
  on Windows even when the browser can play a video.

Opening a tab gives no download approval. After confirmation the bundled
yt-dlp process can load cookies for all sites in the selected profile via
[its browser option](https://github.com/yt-dlp/yt-dlp#filesystem-options).
The app pins the job to that profile and service. It never switches profiles
automatically. Keep the account unchanged during a batch. RipStream does
not save a cookie export, browser choice or account data in preferences.

For a video, confirm **Download MP4** or **Download MP3**. For a collection,
confirm **Preview with account**, review the checked titles, then click
**Download**. One approval covers just that preview and one run of the
selected titles. **End session**, switching to a public preview, changing
the link, leaving the page or waiting 15 minutes before starting the batch
ends RipStream's access. Regular browser tabs and sign-ins stay intact.
Sign in again to resume a stopped batch.

Only **Separate Firefox** waits for the temporary profile to close. If the dialog
is still waiting, close any pop-ups from that sign-in and choose **Check again**.
Leave your usual Firefox windows open.
If Firefox closed without saving a session, choose **Retry sign-in**.
A completed login does not guarantee access to any particular recording.
The temporary profile is removed after retrieval, failure or cancellation. An open
temporary Firefox window can delay removal. RipStream retries abandoned profiles
at startup without touching active sessions. Removing a profile clears
local data and does not revoke a login listed on the provider's servers.
Some sites can restrict or suspend accounts used with download tools.
See https://github.com/yt-dlp/yt-dlp/wiki/Extractors for service limitations.

## Where to edit

- Main.xaml defines the layout, styles, vector icons and controls.
- Cutroom.cs handles user actions, display state, help and preferences.
- BrowserRegistration.cs manages the per-user browser link setting in F1.
- Batch.xaml and BatchDialog.cs implement preview, selection and progress.
- CollectionLink.cs recognizes channel, playlist and desktop extension links.
- Batch.cs reads preview entries and runs a cancellable download queue.
- BatchStore.cs records finished files and prevents concurrent folder writes.
- SignInDialog.cs implements the optional sign-in and confirmation steps.
- BrowserProfile.cs lists regular profiles and opens the selected browser.
- LoginSession.cs limits approval to the requested job and cleans up temporary Firefox profiles.
- FolderPicker.cs opens the native Windows folder picker.
- Conversion.cs validates times and manages retrieval, verification and export.
- Encoder.cs sets FFmpeg codec, scaling and stream selection options.
- MediaNames.cs normalizes YouTube links and protects existing files.
- SocialLink.cs recognizes direct links, mobile forms and share codes.
- ShareResolver.cs checks short-link destinations and public canonical links.
- Runner.cs passes arguments directly to child processes and manages cancellation.
- Inspect.cs renders previews and creates the application icon during the build.

New profiles default to Videos\RipStream. Existing installations keep their saved destination.
For compatibility the private settings directory remains %LOCALAPPDATA%\Cutroom.
The code namespace, browser protocol and existing batch index format are also unchanged.
Preferences contain the destination directory, last format and quality
indices only. RipStream uses a unique temporary directory under the selected
output folder so it can publish completed files on the same volume.

