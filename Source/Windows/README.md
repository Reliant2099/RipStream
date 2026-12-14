# RipStream 1.6.0 for Windows x64

The editable WPF project lives in `Source\Windows`. The prebuilt copy and
its tools live in `Apps\Windows`. Build into this project to keep the
supplied release intact. The build needs Windows x64 with .NET Framework
4.8, its C# compiler, PowerShell and an interactive Windows desktop. No
SDK download or NuGet restore is needed. Extract the whole handoff to a
short writable path to leave room for test filenames.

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

- The core suite runs 749 checks across ten programs. It creates synthetic
  recordings under `obj\tests` and exercises naming, link validation,
  queue selection, cancellation, repeat downloads, session boundaries,
  container copying and FFmpeg encoding. The sign-in tests use synthetic
  data. They never launch Firefox or use saved browser profiles.
- The optional UI suite runs against the newly built executable. It opens
  invisible WPF windows with isolated fixtures under `obj\ui`. QueueView
  checks the dark rows, scrolling and disabled selection during transfers.
  HandoffView checks valid and malformed browser arguments, hidden Paste
  buttons and the absence of automatic downloads. Both tests use the
  Windows desktop session and leave browser registration unchanged.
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

## Channels and playlists

Preview reads public metadata through yt-dlp. Sign in & preview uses a
temporary Firefox profile with explicit confirmation. YouTube channel links
are normalized to the channel root to request uploads, Shorts and finished
streams. A watch link with a playlist ID can be used in either mode. The
main converter handles one video and the batch page uses the playlist.
Both pages use the same desktop window. The queue remains scrollable during
transfers. Only selection controls are locked in the list.
Vimeo channels and showcases and TikTok profiles and collections depend
on what the service returns to the selected account or a signed-out user.

An approved channel preview can check the corresponding YouTube Uploads
playlist using its own validated channel ID. Explicit playlists stay scoped
to that list. Only the specific index object that performed the preview can
seal a selection. Each eligible selected URL can use the profile once per
batch. Inaccessible media can still fail. Private and unlisted uploads
may be missing from listings. A Studio Content link with a channel ID can
also be used. No passwords or account data are kept with the download index.

The queue deduplicates by service ID and processes one recording at a time.
Best available selects uncapped streams and uses FFmpeg stream copy. Video
goes into MP4 or MKV. Audio uses M4A, Opus, MP3 or MKA depending on codec.
MP4 for editing and MP3 instead run the encoder. Files are verified before
publication. A hidden .cutroom-batch-v1.tsv beside the downloads records
the service, format, ID, filename, byte count and last write time for each
completed file. Rerunning in the same folder skips unchanged files. The
app does not resume within an unfinished file.

## One-time sign-in

Both sign-in actions use the Windows installation of Mozilla Firefox under
Program Files. RipStream creates a separate, temporary Firefox profile under
%LOCALAPPDATA%\Cutroom\OneTime. A fixed HTTPS sign-in page opens in Firefox.
RipStream does not display a credential form or read passwords. After the
window closes, the user must confirm before the bundled yt-dlp process
can use that profile's cookies for one video or one collection. No account data is
included in preferences. Only the explicitly selected service is enabled.
The app resolves short links without a session. Use a direct video address
when a short link cannot open without a login.

The profile is removed after retrieval, failure or cancellation. A signed-in
batch preview also expires if no download is started in 15 minutes, the
address changes or the user ends the session or leaves the batch page. Open
Firefox windows can delay removal. RipStream retries abandoned profiles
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

