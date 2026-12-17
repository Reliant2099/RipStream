# RipStream for Mac

This checkout builds **0.4.0 (build 6)** for macOS 13 or newer on Apple
silicon and Intel. It opens on **From link** and adds **From file** and
**Channels & playlists** in the same layout as Windows.

The [published 0.2.1 DMG](https://github.com/Reliant2099/RipStream/tree/macos-0.2.1/Source/macOS)
is still the local MP4 and M4A converter. To try downloads, [build this
checkout](#run-on-a-mac). Keep the previous copy until you have tried the new one.

## Set up downloads in 0.4.0

In the test DMG, drag RipStream to Applications, then open the installed
copy. Choose **Set up media tools… → Download and install tools**. You can
return to setup in **Help → Media tools…**. Downloads need internet access.
You do not need a developer account, Xcode, Homebrew or Terminal to use
the installed app.

RipStream downloads about 135 MB for Apple silicon or 150 MB for Intel
directly from these publishers after you choose to install.

- [yt-dlp 2026.12.12](https://github.com/yt-dlp/yt-dlp/releases/tag/2026.12.12)
- [Deno 2.9.9](https://github.com/denoland/deno/releases/tag/v2.9.9)
- [FFmpeg and ffprobe 9.1 for macOS](https://ffmpeg.martin-riedl.de/)

The app checks the release size, the SHA-256 of each download and each
extracted executable, then runs version checks before installing the set in
`~/Library/Application Support/RipStream/Tools`. A failed check stops setup.
The DMG contains the app, the offline user guide and sample, with the media
tools installed separately. Open the **Help** menu for the guide or choose
**Open sample clip** to practice converting the bundled recording.

If you already manage your own tools, RipStream also looks in its Helpers
folder, `/opt/homebrew/bin` and `/usr/local/bin`. For Homebrew, expand
**Other options** or run `brew install yt-dlp ffmpeg deno` and choose
**Check again**.

On older systems where Homebrew lacks a suitable package, use trusted
compatible builds at the paths above. FFmpeg needs libx264 and libmp3lame.
Use a recent yt-dlp with its [YouTube JavaScript components](https://github.com/yt-dlp/yt-dlp/wiki/EJS)
and Deno for YouTube. RipStream disables downloader configuration files,
plugins, disk cache and downloading remote components at runtime.

## Save videos and audio in 0.4.0

1. Choose **From link** (⌘L), then **Paste** a video you own or have
   permission to save from YouTube, Facebook, Instagram, TikTok, X or
   Vimeo. Recognition happens on this Mac. On YouTube, **Watch now**
   opens your browser. The browser extension can also send a video or
   collection through `cutroom://` to the installed app for review.
   Open **RipStream Help** (F1 or ⌘?) to check or change which copy opens
   links. Turning off **Accept browser links** ignores links for this Mac
   account. macOS retains its default association.
2. Choose **MP4** and a resolution limit, or **MP3** and an audio bitrate.
   **Trim clip** accepts seconds, M:SS or H:MM:SS. Leave **End** blank to
   keep the rest. RipStream retrieves the full recording before trimming.
3. Check **Save to** and click **Download MP4** or **Download MP3** (⌘Return).
   A successful download clears the link. Choose **Show in Finder** to
   locate the file. A failed or canceled download keeps the link for retry.
   If a short link fails, copy the full address from the video page.

**From file** (⌘O) also accepts a dropped recording. MP3 and resolution
controls use FFmpeg. M4A and, when FFmpeg is missing, MP4 use Apple’s
AVFoundation with a Save dialog. Files already on disk stay intact.

### Channels & playlists

Paste a YouTube channel or playlist, a TikTok profile or collection, or a
Vimeo channel or showcase. Select **Preview**, review the checked titles,
choose **Video** or **Audio only**, and click **Download**. **Best available**
copies the selected streams. **MP4 for editing** creates H.264 video and AAC
audio where present. **MP3** creates a 320 kbps audio track.

Each title goes into a subfolder named after the collection. **Stop download**
keeps completed files. Hover over **Failed** or **Skipped** for details.
Use **Select unfinished** to retry the remaining titles after a partial run. Retry with the same folder and format to skip
unchanged files. Keep the hidden `.cutroom-batch-v1.tsv` with the files.
A preview can show disabled entries or omit unavailable titles. Duplicate
IDs and live or upcoming streams are skipped.
Sites can restrict access or return partial results.

### One-job sign-in

Downloads start signed out. For a recording you can access through your
account, paste the full address and choose **Sign in…** or **Sign in &
preview**. Install your chosen browser in Applications.

- **Separate Firefox** is the default. Choose **Open Separate Firefox**.
  Sign in to the selected service only and quit that separate copy with
  ⌘Q without signing out. Return to RipStream to confirm.
- **Firefox**, **Brave** and **Chrome** use a regular profile. Choose
  **List profiles** for the selected browser. Select a standard folder,
  open the service and verify the profile and account. Use Firefox outside
  containers. The browser may reuse an open window. If you are unsure
  which account is active, cancel and use Separate Firefox. Some browsers
  restrict access, and macOS may prompt for Keychain permission.

Opening the site does not approve a job. After you confirm, yt-dlp can
read cookies for **all sites in the selected profile**. Approval covers
one video or one preview and one run of the checked titles. Start the
run within 15 minutes. Choose **End session**, change the address or
leave the collection to end access sooner. Temporary data is removed
after use once the separate browser exits. After a crash, cleanup runs
at the next launch. Regular profiles stay intact. Removing a temporary
profile does not revoke a session at the provider. Some services limit or
suspend accounts used with download tools.

The selected folder, format, quality, browser link setting and update cache stay in app preferences.
Addresses passed to a media tool may appear in local process listings.
See the [privacy guide](../../PRIVACY.md).

## Install the public Mac preview

1. Download the [universal DMG for macOS 13 or newer](https://github.com/Reliant2099/RipStream/releases/download/macos-0.2.1/RipStream-macOS-0.2.1-universal.dmg).
   Find the checksum in the [0.2.1 release notes](https://github.com/Reliant2099/RipStream/releases/tag/macos-0.2.1).
2. In Terminal, run `shasum -a 256 RipStream-macOS-0.2.1-universal.dmg`
   in the download folder. If the SHA-256 matches the release notes, open
   the disk image, drag RipStream to Applications, then eject the image.
   To keep the previous test copy, move it to a separate folder before installing.
3. Launch RipStream from Applications. This preview uses an ad hoc
   signature with no Apple Developer ID or notarization. macOS may block it.
   See [Apple's guidance on opening apps safely](https://support.apple.com/en-us/102445).
   Do not proceed if its origin or integrity is uncertain.

## Export a recording in the public 0.2.1 preview

1. Click **Choose File…** or press **⌘O**. Select a local recording
   you have permission to convert. Try the [sample clip](../Manual/sample.mp4)
   to check both formats.
2. Under **Export as**, choose **M4A audio** for an audio track or
   **MP4 video** for a video track. Click **Export…** and save to a
   new filename. RipStream keeps the original and rejects existing names.
3. After **Export complete**, click **Show in Finder** to locate the copy.
   During an export, **Cancel** removes the temporary file.

If a track is missing, choose a recording that contains the requested
audio or video. If AVFoundation cannot convert the file, try a self-contained
local recording in a format supported by your Mac. Keep the suggested
`.m4a` or `.mp4` extension when renaming the output.

## Updates

At launch the app checks a public version file on GitHub without sending
media or filenames. A successful check lasts 24 hours. Choose **Check for
updates** at the top of 0.4.0 or bottom of 0.2.1 to check immediately. Verify the
version and checksum, then download and install any update manually.

- **Public 0.2.1** opens the matching GitHub release when you click **Update**.
  If a check fails, choose **Check for updates** to try again or **View releases**
  to browse GitHub. The app menu also offers **View releases on GitHub…**.
- **Development 0.4.0** opens the [Mac download page](https://reliant2099.github.io/RipStream-Site/#macos)
  from **Update** or **View Mac downloads…** in the app menu. A failed check
  offers **Retry update check** and **View downloads**. The next automatic
  attempt runs at launch after at least an hour.

## Run on a Mac

On a Mac with Xcode 15 or newer selected, open **Build RipStream.command**
in this folder to test, build and reveal the universal disk image in Finder.
Drag RipStream to Applications, open it, then set up media tools.
For a quicker debug run, open Terminal here and use the SwiftPM project.

```sh
swift test
bash script/build_and_run.sh --verify
```

The tests use fake provider output, temporary profiles, a generated tone
and the synthetic clip in `../Manual/sample.mp4`. They cover link and browser
validation, one-job access, queue resume, cancellation and local conversion.
A local test run skips the real codec test if FFmpeg is missing. Set
`RIPSTREAM_REQUIRE_MEDIA_TOOLS=1` to exercise the verified installer in a
temporary directory, then run codec tests with those tools. The hosted
workflow requires this path for both Intel and Apple silicon. The debug script also accepts `--debug`, `--logs` and
`--telemetry`. It stages a local app under `dist`.

For a manual check, drop the sample into **From file**, export M4A and
MP3 and trim an MP4 from 0:01 to 0:04. Play each result and check that
the original stayed intact. Send a video and a playlist through the
extension and confirm each waits for review. Check cancellation, refresh,
duplicate detection, link clearing and session expiry with recordings
you have permission to use. Test on both Intel and Apple silicon before
distributing. Keep account data and media out of test archives.

## Create a universal test app

Run `bash build.sh` from this folder with full Xcode installed. It tests the
host architecture, builds both slices, includes the project icon, applies
an ad hoc signature, creates a read-only DMG and verifies the app after
copying it from the mounted image. It builds the offline HTML guide, and
prints a PDF if Google Chrome is installed in Applications. Each build has its own `dist/build.*/`
folder. The hosted Mac also starts the installed copy as a smoke test.

The [Mac test build](https://github.com/Reliant2099/RipStream/actions/workflows/macos.yml)
can also be started manually from GitHub Actions or by pushing a dedicated
`mac-test-*` tag. Ordinary commits and Windows release tags do not trigger it.
Check the account's included compute usage first. The workflow has read-only access to code, uses no
developer credentials, and retains a test artifact for three days.
It does not publish a release. Apple Developer ID signing, notarization and
physical testing are still needed before wider distribution. Gatekeeper may
block a downloaded test app. The hosted launch check does not simulate
browser quarantine or an identified developer's signature.
