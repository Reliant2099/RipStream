# RipStream 1.6.4 for Windows x64 (development)

The editable WPF project lives in `Source\Windows`. The original handoff
supplies the tools and sample under `Apps\Windows`. Build into this project to keep the
supplied release intact. The build needs Windows x64 with .NET Framework
4.8, its C# compiler, PowerShell and an interactive Windows desktop. No
SDK download or NuGet restore is needed. Extract the whole handoff to a
short writable path to leave room for test filenames.

## Windows availability and updates

The [public installer](https://reliant2099.github.io/RipStream-Site/#windows) is unsigned. It installs for your account and downloads up to 188 MB of verified tools from their publishers. Watch now opens your browser. For a fresh source checkout, create
`Apps\Windows\tools` at the repository root. Obtain the four executables
listed in [Components.txt](Components.txt) from the upstream releases there.
Verify their hashes and include the license files. Copy [sample.mp4](../Manual/sample.mp4)
to `Apps\Windows\Sample clip.mp4`. Then follow [Build, test and run](#build-test-and-run).

The title bar checks GitHub for Windows updates when RipStream starts.
The app caches the version list for a day in `%LOCALAPPDATA%\Cutroom\updates-v2.json`.
After a failed check it retries on the next launch after an hour. Choose
**Check for updates** or **Retry update check** to check immediately.
**View update** opens the Windows tab of the [download page](https://reliant2099.github.io/RipStream-Site/#windows).
Older links to unpublished ZIPs may return 404. For a published ZIP, verify the
checksum, close the app and extract the archive to a new folder. RipStream never installs an update during a conversion.
Version 1.6.4 is build 6. It declares .NET Framework 4.8 explicitly for
system TLS defaults and uses a new cache file so a 1.6.3 connection
failure cannot suppress the first check. If an older version shows
**Retry update check**, download the current installer from the Windows tab.
On a successful launch the normal button says **Check for updates**.
A manual check bypasses the cache and shows **Up to date** for this build.

To verify a completed build against the live public feed, run
`.\tests\verify_update.ps1 -AppPath PATH_TO_VERIFIED_EXE` with the
matching inventory beside the EXE. This optional check needs internet
access and does not need GitHub sign-in.

The previous r3 kit includes the portable GitHub CLI 2.107.0 in `Optional`,
with its license. If the shared index cannot be reached, the Windows
app verifies the CLI binary's SHA-256 and runs a fixed read-only GitHub API
request using the computer's existing GitHub CLI sign-in. It never starts
a sign-in flow. Omitting `Optional/gh.exe` disables this fallback.

From the checkout root, double-click **Check for Windows updates.cmd**.
It checks the latest published Windows **download**, even if a different
platform has a newer release. It does not inspect or replace a running app.
The shortcut uses an authenticated GitHub CLI or opens the releases page.
To check from PowerShell without downloading, run
`./Source/Windows/Get-WindowsUpdate.ps1 -CheckOnly`.

For a future Windows release, test the build and package it separately.
Keep the DLLs, tools and their licenses together. Exclude settings, personal
media, sessions, history and signing material. Use a fresh tag like
`windows-2026.12.14-r2` and one ZIP named
`RipStream-Windows-x64-2026-12-14-r2.zip` with the corresponding date and
revision. A draft lets you check the asset and its SHA-256 against the
local file before publication. The shortcut searches the 100 most recent
GitHub releases, skips drafts and prereleases, and verifies GitHub's asset
digest. Use a new filename for every update. Keep prior downloads for rollback.

## Build, test and run

Start PowerShell in the root of the extracted handoff. Run these commands
in order. Copying the tools takes roughly 330 MiB and includes the license
files. Repeat the copy step whenever the supplied tools change.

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
  naming, link validation,
  queue selection, cancellation, repeat downloads, session boundaries,
  container copying and FFmpeg encoding. Additional suites cover review
  persistence, ranking, local attachment validation and MP3 export. The sign-in tests use synthetic
  data. They never launch Firefox or use saved browser profiles. RegistrationTests
  uses an in-memory registry to exercise fresh registration, a moved or missing
  app, rollback, cancellation, write failures and unrelated handlers.
- The optional UI suite runs against the newly built executable. It opens
  invisible WPF windows with isolated fixtures under `obj\ui`. QueueView
  checks the dark rows, scrolling and disabled selection during transfers.
  HandoffView checks valid and malformed browser arguments, hidden Paste
  buttons and the absence of automatic downloads. Both tests use the
  Windows desktop session and leave browser registration unchanged. PlaylistReviewView
  uses the built app's WPF startup, an isolated preferences folder, the TSV fixture
  and the supplied sample clip. It checks manual MP4 and MP3 conversion,
  original file preservation and ordered playlist exports in a separate folder.
  It supplies the results of the native pickers directly. To check an extracted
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

RipStream accepts one video post from YouTube, Facebook, Instagram, TikTok,
X or Vimeo. Detection runs locally as you type. After you click Download,
the app resolves short links on the same service and calls the appropriate
yt-dlp extractor. Each job requests the first video entry. Normal conversions
run signed out. Sites can restrict access or change their link formats.
A recognized link does not guarantee an available file.

## Browser links

F1 offers per-user registration of the cutroom URI scheme. The browser
extension supplies one URL and the requested mode. The desktop app validates
the mode and rebuilds the HTTPS URL using its supported single-video and
collection parsers. Incoming links can populate a field or open the batch
page. They cannot start downloads, choose files or grant account access.

For a fresh installation, press **F1** and choose **Enable browser links**.
After an upgrade or move, close the previous copy and press **F1** in the
copy you want to use. Choose **Switch browser links…**, check both paths
and confirm. This works even if the old folder is gone. To roll back to
a version without the switch button, disable browser links in the current
copy first, then enable them in the older version.

RipStream leaves other applications’ registrations and unrecognized
settings alone. If browser links are unavailable, use **Copy link** in
the extension and paste the link into RipStream.

## Playlist review

1. Start `bin\RipStream.exe` and open **Review playlist…**. Choose **Import file…**
   and select [ten-songs.tsv](tests/fixtures/ten-songs.tsv) to try ten fictional songs.
   You can also paste tab-separated columns from a spreadsheet. Plain lists append
   to the current playlist in order, including repeats. **Manage playlists…**
   lets you start a new list or reopen an earlier one.
2. Select **Harbor Lights**. Compare the artist, title, duration and version warnings.
   **Prefer lyric videos** breaks ties and adds “lyrics” to browser searches.
   **Search YouTube** opens a search for that artist and title in your browser.
   Use **Add match…** to enter a result or your recording’s details, edit it
   if needed, then choose **Accept match** or **Skip track**. Ranking uses
   the matches in the list or editor. Unmatched tracks stay pending.
3. On an accepted match, choose **Attach file…**. For the offline
   smoke test choose `..\..\Apps\Windows\Sample clip.mp4`. Use a recording
   you own or have permission to convert. Accepting a match only records
   your decision. The export queue reads the local files you attached.
4. Choose **Review MP3s** and check the tracks. Under **Save to**, use
   **Choose folder…** to select a local folder for this queue. Your regular conversion
   folder stays the same.
5. Click **Export**. The queue saves a stereo 320 kbps MP3 per selected track
   under `Reviewed tracks`, tagged with the accepted title and artist and
   the track's original position. The UTF-8 `.m3u8` playlist uses relative
   filenames in review order. Completed partial runs include successful
   exports. Canceled jobs keep completed media and skip playlist publication.
   Run it again with the same sources and destination to see **Already saved**.

### Spotify and Apple Music

Paste a full Spotify or Apple Music playlist URL into the main link field and
choose **Review**. To use it without a developer account, pick **Import file…**
or **Paste track list…** on the provider page. Use rows with title, artist and
optional duration separated by tabs. RipStream saves the provider and playlist
ID alongside that import. Paste the link again and choose **Continue review**.
This opens the last imported version. To refresh it, save a new copy. Earlier
reviews remain under **Manage playlists…**. No changes sync back.
Try either local fixture below.

- **Spotify** accepts `Playlist*.json` from an account data export. Select one
  playlist when a file contains several. Try [spotify-playlists.json](tests/fixtures/spotify-playlists.json).
- **Apple Music or iTunes** accepts a tab-separated text export with English
  `Name`, `Artist` and optional `Time` columns in UTF-8 or BOM-marked UTF-16.
  Try [apple-music.txt](tests/fixtures/apple-music.txt).

Each provider import starts a separate review. A complete saved playlist JSON
response from either service can also supply metadata. A partial page or a
missing track reports an error so the user can supply the complete list.
File imports accept up to 16 MiB. Each playlist holds up to 2,000 tracks.

### Find video links without a developer account

For a quick live check, start an empty playlist, import
[public-song.tsv](tests/fixtures/public-song.tsv) and choose **Find matches…**.
Confirm **Search this track** or search a batch. This sends the title and artist
to [MusicBrainz](https://musicbrainz.org/doc/MusicBrainz_API), checking up to
three video recordings per distinct query for community-listed YouTube links.
Coverage varies. Check the artist, duration and version before accepting. Use
**Search YouTube** for other results. The app never uses these links as sources
for conversion. No playback starts on its own.

Each batch looks up to ten pending songs in order, skipping previous lookups.
Cancel keeps completed results. A busy service may interrupt the batch.
Retry later or repeat an individual search. The synthetic example names
in ten-songs.tsv are for offline review tests and may have no results.
The optional live WPF test is `powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\ui.ps1 -PublicSong`.
It searches for one public song in a separate test library.

### Optional developer tools

Build with `powershell -NoProfile -ExecutionPolicy Bypass -File .\PlaylistTools\build.ps1 -Test`.
The tests use fake services. Neither tool requires, invokes or sends results
to the downloader. Open them separately from the bin folder. These personal
prototypes have no automatic transfer between services. Keep all developer
credentials on your machine, outside the repo, logs and shared folders.

- **PlaylistReader.exe** reads metadata for a playlist you own. Spotify needs
  [Personal tier access](https://developer.spotify.com/personal/documentation/web-api/concepts/access-tiers),
  the public app client ID and a [registered redirect](https://developer.spotify.com/personal/documentation/web-api/concepts/redirect_uri)
  of `http://127.0.0.1:8000/callback`. It uses browser sign-in with PKCE and
  checks the signed-in owner. Apple requires a [signed developer token](https://developer.apple.com/documentation/applemusicapi/generating-developer-tokens)
  and a public, user-shared catalog playlist. You confirm ownership yourself.
  Private Apple library links and editorial lists are unsupported. No private
  signing key or password belongs in the tool. Copying text puts it on your
  Windows clipboard, which may retain or sync it. Close to end the session.
- **PlaylistMatches.exe** is a watch-only client. Open your own track list,
  then use **Search YouTube** in the browser or enter a restricted
  [YouTube Data API v3 key](https://developers.google.com/youtube/data/getting-started)
  in the window. **Find matches** sends up to ten unique song queries per
  batch to Google. Review up to five results per song in YouTube order.
  The [default daily search quota](https://developers.google.com/youtube/data/determine_quota_cost)
  is 100 calls per project. Decisions and results are session-only. They
  disappear when you close the window or open another list.

### Pasted lists and local state

Track lines use `title<TAB>artist[<TAB>duration]`. Durations accept whole
seconds or `m:ss`. Optional candidate lines directly below a track use
`@candidate<TAB>title<TAB>artist[<TAB>duration[<TAB>YouTube watch URL]]`.
Leave the duration column empty to supply only the URL. The shorter
[three-track fixture](tests/fixtures/playlist-review.tsv) includes a synthetic
watch URL for offline testing. Imported metadata cannot attach local media.

Decisions and local attachments are saved after each change to
`%LOCALAPPDATA%\Cutroom\playlist-review-v1.json`. One review window can
edit the library at a time. Reopening restores the last playlist and selects
its first pending track. The library has a 16 MiB total limit. Editing
the accepted match requires a fresh decision and attachment. The existing
preferences and output-folder batch journal retain their formats.

## Watch now

Paste a YouTube video URL and click **Watch now**, or choose a match
with a watch link. When installed, the optional player opens YouTube's own watch page
in a private WebView2 window. **Open on YouTube** is available for restricted
videos, sign-in or playback errors. A registered Windows package can use the
official embed with its registered name. Playback never queues a conversion.

The core build opens the default browser if the optional player is missing
or incomplete. The offline UI suite checks this fallback with a simulated
browser and verifies the player entry point when the package includes it.
To build the helper beside the developer executable, run
`powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-WatchPlayer.ps1 -CheckRuntime`.
The first run retrieves the pinned WebView2 SDK and verifies its hash. Use
`-Offline -CheckRuntime` once the package is cached. The runtime check opens
an isolated blank page without playing a video.

## Convert a local file

1. Choose **From file** and use **Browse…** or drop a recording you have
   permission to convert.
2. Choose **MP4** for video or **MP3** for audio and select the quality.
   Turn on **Trim clip** if you want only part of the recording.
3. Under **Save to**, use **Choose folder…** to pick the output folder. RipStream
   remembers this folder for future single-file conversions.
4. Click **Convert to MP4** or **Convert to MP3**. Once conversion finishes,
   choose **Show file** to find the copy. The original stays in place.

## Channels and playlists

**Preview** and downloads from a public preview run signed out.
For a private collection you have permission to save, choose
**Sign in & preview**. This option is in the Windows development build.
It also appears on the main page for a collection-only link.
YouTube channel links
are normalized to the channel root to request uploads, Shorts and finished
streams. A watch link with a playlist ID can be used in either mode. The
main converter handles one video and the batch page uses the playlist.
Both pages use the same desktop window. The queue remains scrollable during
transfers. Only selection controls are locked in the list.
You can paste a YouTube Studio video or playlist editor link, a regular
playlist link, Watch Later or Liked videos. For a YouTube channel, a signed-in
preview also checks its uploads playlist if the channel ID is available.
Vimeo channels and showcases and TikTok profiles and collections depend
on what the service returns. Some titles may still be missing. Deleted,
unavailable, live, upcoming, premium and subscriber-only entries remain
skipped. A private entry may show its ID until the service checks access.

The queue deduplicates by service ID and processes one recording at a time.
Best available selects uncapped streams and uses FFmpeg stream copy. Video
goes into MP4 or MKV. Audio uses M4A, Opus, MP3 or MKA depending on codec.
MP4 for editing and MP3 instead run the encoder. Files are verified before
publication. A hidden .cutroom-batch-v1.tsv beside the downloads records
the service, format, ID, filename, byte count and last write time for each
completed file. Rerunning in the same folder skips unchanged files. The
app does not resume within an unfinished file.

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

