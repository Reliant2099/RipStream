# RipStream for Mac · early test build

Convert a local recording to M4A audio or MP4 video on **macOS 13 or
newer** with Apple silicon or Intel. The **0.2.1 preview (build 3)** uses
Apple’s AVFoundation. Web links, MP3 export, playlists and the browser
extension are unavailable on Mac.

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

At launch, RipStream checks the public version file on GitHub without
sending media or filenames. It remembers each attempt for 24 hours,
including failed checks. Choose **Check for updates** at the bottom
of the window to retry immediately.

**Update** opens the newer Mac release in your browser. If the check fails,
choose **View releases** or use **View releases on GitHub…** in the app
menu. Verify the checksum before installing any update manually.

## Run on a Mac

Use this checkout or the [0.2.1 source](https://github.com/Reliant2099/RipStream/tree/macos-0.2.1/Source/macOS).
Open Terminal in `Source/macOS` on a Mac with Xcode 15 or newer selected.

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
Check the account’s included compute usage first. The workflow has
read-only access to code, uses no developer credentials and retains
a test artifact for three days.
It does not publish a release. Apple Developer ID signing, notarization and
physical testing are still needed before wider distribution. Gatekeeper may
block a downloaded test app. The hosted launch check does not simulate
browser quarantine or an identified developer's signature.
