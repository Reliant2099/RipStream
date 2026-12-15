# RipStream 1.6.1 for Windows x64

The editable WPF project lives in `Source\Windows`. The original handoff
supplies the tools and sample under `Apps\Windows`. Build into this project to keep the
supplied release intact. The build needs Windows x64 with .NET Framework
4.8, its C# compiler, PowerShell and an interactive Windows desktop. No
SDK download or NuGet restore is needed. Extract the whole handoff to a
short writable path to leave room for test filenames.

## Windows availability and updates

Windows is currently available as source only. For a fresh checkout, create
`Apps\Windows\tools` at the repository root. Obtain the four executables
listed in [Components.txt](Components.txt) from the upstream releases there.
Verify their hashes and include the license files. Copy [sample.mp4](../Manual/sample.mp4)
to `Apps\Windows\Sample clip.mp4`. Then follow [Build, test and run](#build-test-and-run).

The title bar checks GitHub for Windows updates when RipStream starts.
The app caches the version list for a day in `%LOCALAPPDATA%\Cutroom\updates-v1.json`.
After a failed check it retries on the next launch after an hour. Choose
**Check for updates** or **Retry update check** to check immediately.
**Update to…** opens the matching release in your browser.
Older links to unpublished ZIPs may return 404. For a published ZIP, verify the
checksum, close the app and extract the archive to a new folder. RipStream never installs an update during a conversion.
The current Windows update build number is 3.

The earlier test kit includes the portable GitHub CLI 2.107.0 in `Optional`,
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
conversion, choose **Local file** and select the sample clip provided in
`Apps\Windows`. Keep deno.exe, ffmpeg.exe, ffprobe.exe and yt-dlp.exe
together in `bin\tools`. See Components.txt for versions and hashes.

The build renders the layout, creates the app icon and compiles
`bin\RipStream.exe`. It writes previews to `obj`. It does not register a
browser protocol or contact any service. Generated previews may show the
local output path. Leave `bin` and `obj` out of a source handoff.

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
  data. They never launch Firefox or use saved browser profiles.
- The optional UI suite runs against the newly built executable. It opens
  invisible WPF windows with isolated fixtures under `obj\ui`. QueueView
  checks the dark rows, scrolling and disabled selection during transfers.
  HandoffView checks valid and malformed browser arguments, hidden Paste
  buttons and the absence of automatic downloads. Both tests use the
  Windows desktop session and leave browser registration unchanged. PlaylistReviewView
  uses the built app's WPF startup, an isolated preferences folder, the TSV fixture
  and the supplied sample clip. It exercises the review and export buttons and
  supplies the results of the native pickers directly.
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
X or Vimeo. Detection runs locally as you type. After you click Convert,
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
Disable browser links before moving the executable, then enable them again
at its new location. This avoids taking over a scheme used by another app.

## Playlist review

1. Start `bin\RipStream.exe` and open **Playlist review…**. Choose **Import file…**
   and select [ten-songs.tsv](tests/fixtures/ten-songs.tsv) to try ten fictional songs.
   You can also paste tab-separated columns from a spreadsheet. Plain lists append
   to the current playlist in order, including repeats. **Switch or create playlist…**
   lets you start a new list or reopen an earlier one.
2. Select **Harbor Lights**. Compare the artist, title, duration and version warnings.
   **Prefer lyric videos** breaks ties and adds “lyrics” to browser searches.
   **Search YouTube** opens a search for that artist and title in your browser.
   Use **Add candidate** to enter a result or your recording’s details, edit it
   if needed, then choose **Accept candidate** or **Skip track**. Ranking uses
   the candidates in the list or editor. Unmatched tracks stay pending.
3. On an accepted candidate, choose **Attach local file…**. For the offline
   smoke test choose `..\..\Apps\Windows\Sample clip.mp4`. Use a recording
   you own or have permission to convert. Accepting a candidate only records
   your decision. The export queue reads the local files you attached.
4. Choose **Review exports**, check the tracks and destination, then click
   **Export**. The queue saves a stereo 320 kbps MP3 per selected track
   under `Reviewed tracks`, tagged with the accepted title and artist and
   the track's original position. The UTF-8 `.m3u8` playlist uses relative
   filenames in review order. Completed partial runs include successful
   exports. Canceled jobs keep completed media and skip playlist publication.
   Run it again with the same sources and destination to see **On disk**.
5. To prepare files for a Jellyfin Music library, use **Keep in Jellyfin…**
   in that queue. Select a local staging folder and review the displayed
   path before clicking **Export**. A Jellyfin server must separately be
   configured to read and scan the completed files.

### Spotify and Apple Music

Paste a full Spotify or Apple Music playlist URL into the main link field and
choose **Review**. To use it without a developer account, pick **Choose export…**
or **Paste track list…** on the provider page. Use rows with title, artist and
optional duration separated by tabs. RipStream saves the provider and playlist
ID alongside that import. Paste the link again and choose **Resume local copy**.
This opens the last imported version. To refresh it, save a new copy. Earlier
reviews remain under **Switch or create playlist…**. No changes sync back.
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
[public-song.tsv](tests/fixtures/public-song.tsv) and choose **Find videos…**.
Confirm **Selected song only** or search a batch. This sends the title and artist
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

## Watch now and Keep in Jellyfin

Paste a YouTube video URL and click **Watch now**, or choose a review candidate
with a watch link. When installed, the optional player opens YouTube's own watch page
in a private WebView2 window. **Open on YouTube** is available for restricted
videos, sign-in or playback errors. A registered Windows package can use the
official embed with its registered name. Playback never queues a conversion.

The core build opens the default browser when the optional player is absent.
To build the helper beside the developer executable, run
`powershell -NoProfile -ExecutionPolicy Bypass -File .\Build-WatchPlayer.ps1 -CheckRuntime`.
The first run retrieves the pinned WebView2 SDK and verifies its hash. Use
`-Offline -CheckRuntime` once the package is cached. The runtime check opens
an isolated blank page without playing a video.

To stage a single recording, choose **Local file**, select a file you have
permission to keep, and use **Keep in Jellyfin…**. Choose a local folder,
review MP4 or MP3 and any trim settings, then choose **Export**. Switching
sources restores your usual destination. Use a staging folder accessible to
the appropriate Jellyfin library. Library scans and temporary playback are
outside the desktop export process.

## Channels and playlists

**Preview** and batch downloads always run signed out. RipStream reads
public metadata through yt-dlp. YouTube channel links
are normalized to the channel root to request uploads, Shorts and finished
streams. A watch link with a playlist ID can be used in either mode. The
main converter handles one video and the batch page uses the playlist.
Both pages use the same desktop window. The queue remains scrollable during
transfers. Only selection controls are locked in the list.
Vimeo channels and showcases and TikTok profiles and collections depend
on what the service makes public. A site may omit recordings or return
unavailable titles. If a recording you have permission to save requires
an account, open its direct video link in the main converter and choose
**Sign in & convert**.

The queue deduplicates by service ID and processes one recording at a time.
Best available selects uncapped streams and uses FFmpeg stream copy. Video
goes into MP4 or MKV. Audio uses M4A, Opus, MP3 or MKA depending on codec.
MP4 for editing and MP3 instead run the encoder. Files are verified before
publication. A hidden .cutroom-batch-v1.tsv beside the downloads records
the service, format, ID, filename, byte count and last write time for each
completed file. Rerunning in the same folder skips unchanged files. The
app does not resume within an unfinished file.

## One-time sign-in

**Sign in & convert** uses the Windows installation of Mozilla Firefox under
Program Files. RipStream creates a separate, temporary Firefox profile under
%LOCALAPPDATA%\Cutroom\OneTime. A fixed HTTPS sign-in page opens in Firefox.
RipStream does not display a credential form or read passwords. After the
window closes, the user must confirm before the bundled yt-dlp process
can use that profile's cookies for one video. No account data is
included in preferences. Only the explicitly selected service is enabled.
The app resolves short links without a session. Use a direct video address
when a short link cannot open without a login.

The profile is removed after retrieval, failure or cancellation. An open
temporary Firefox window can delay removal. RipStream retries abandoned profiles
at startup without touching active sessions. Removing a profile clears
local data and does not revoke a login listed on the provider's servers.
Some sites can restrict or suspend accounts used with download tools.
See https://github.com/yt-dlp/yt-dlp/wiki/Extractors for service limitations.

## Where to edit

- Main.xaml defines the layout, styles, vector icons and controls.
- Cutroom.cs handles user actions, display state, help and preferences.
- Batch.xaml and BatchDialog.cs implement preview, selection and progress.
- CollectionLink.cs recognizes channel, playlist and desktop extension links.
- Batch.cs reads preview entries and runs a cancellable download queue.
- BatchStore.cs records finished files and prevents concurrent folder writes.
- SignInDialog.cs implements the optional sign-in and confirmation steps.
- LoginSession.cs owns the temporary Firefox profile and its cleanup.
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

