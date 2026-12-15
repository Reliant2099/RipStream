# RipStream for Mac · early test build

The native Mac app converts a local recording to M4A audio or MP4 video with
Apple's AVFoundation. Use **Choose File**, pick a format and choose **Export**.
Save to a new name. **Show in Finder** reveals the result. Canceling an export
removes the temporary file. The app menu opens the Mac download page.

Development version 0.2.2 (build 4) targets macOS 13 and later on Intel and Apple silicon.
It has no web media retrieval, MP3 encoding, playlist features or browser
extension integration. Supported input formats depend on macOS.

## Install the public Mac preview

1. Download the [universal DMG for macOS 13 or newer](https://github.com/Reliant2099/RipStream/releases/download/macos-0.2.1/RipStream-macOS-0.2.1-universal.dmg).
   The [0.2.1 release notes](https://github.com/Reliant2099/RipStream/releases/tag/macos-0.2.1) list the checksum and tested hardware.
2. Verify the SHA-256 against the release notes. Open the disk image, drag
   RipStream to Applications, then eject the image. To keep the previous test
   copy, move it to a separate folder before installing.
3. Launch RipStream from Applications. This personal build uses an ad hoc
   signature with no Apple Developer ID or notarization. macOS may block it.
   See [Apple's guidance on opening apps safely](https://support.apple.com/en-us/102445).
   Do not proceed if its origin or integrity is uncertain.

## Updates

At launch the app checks the public RipStream-Updates version file on GitHub
without signing in. It reuses a valid check for 24 hours. If a check fails,
it clears the previous offer and retries on the next launch after an hour.
Choose **Check for updates** or **Retry update check** to check immediately.
**Update** opens the newer Mac
download tab in your browser. If the check fails, **View downloads** opens the same page.
Check the version and checksum on the Mac tab.
Download and install the app manually. The check sends no media or filenames.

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
