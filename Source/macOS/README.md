# RipStream for Mac

Convert a local recording to M4A audio or MP4 video on **macOS 13 or
newer** with Apple silicon or Intel. Both the public preview and this
checkout use Apple’s AVFoundation. Neither supports web links, MP3 export,
playlists or the browser extension.

The public DMG is **0.2.1 (build 3)**. See its [matching source](https://github.com/Reliant2099/RipStream/tree/macos-0.2.1/Source/macOS).
This checkout builds **0.2.2 (build 4)** with [different update controls](#updates).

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

## Export a recording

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
updates** at the bottom of the window to check immediately. Verify the
version and checksum, then download and install any update manually.

- **Public 0.2.1** opens the matching GitHub release when you click **Update**.
  If a check fails, choose **Check for updates** to try again or **View releases**
  to browse GitHub. The app menu also offers **View releases on GitHub…**.
- **Development 0.2.2** opens the [Mac download page](https://reliant2099.github.io/RipStream-Site/#macos)
  from **Update** or **View Mac downloads…** in the app menu. A failed check
  offers **Retry update check** and **View downloads**. The next automatic
  attempt runs at launch after at least an hour.

## Run on a Mac

Open Terminal in this folder on a Mac with Xcode 15 or newer selected.

```sh
swift test
swift run RipStream
```

The tests use a generated tone and the synthetic clip in `../Manual/sample.mp4`.
For an end-to-end check, open that clip, export both formats and play them
in QuickTime Player. Confirm that the original still plays and that an
existing destination stays unchanged. Try Cancel with a longer local clip.

## Create a universal test app

Run `bash build.sh` from this folder with full Xcode installed. It tests the
host architecture, builds both slices, includes the project icon, applies
an ad hoc signature, creates a read-only DMG and verifies the app after
copying it from the mounted image. Each build has its own `dist/build.*/`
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
