# RipStream for Mac · early test build

The native Mac app converts a local recording to M4A audio or MP4 video with
Apple's AVFoundation. Use **Choose File**, pick a format and choose **Export**.
Save to a new name. **Show in Finder** reveals the result. Canceling an export
removes the temporary file. The app menu links to private GitHub releases.

Version 0.2.0 (build 2) targets macOS 13 and later on Intel and Apple silicon.
It has no web media retrieval, MP3 encoding, playlist features or browser
extension integration. Supported input formats depend on macOS.

## Updates

At launch the app checks the public RipStream-Updates version file on GitHub
without signing in. It remembers each attempt for 24 hours, even if offline.
Use **Check for updates** to retry anytime. **Update** opens the newer Mac
release in your browser. If the check fails, **View releases** opens the list.
Sign in there with an account that can access the private repository.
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

Run `bash build.sh` from this folder with full Xcode installed. The script
tests the host architecture, builds both slices, verifies them with `lipo`,
and places a new app and ZIP under `dist/build.*/`. Each build has its own folder.

The [Mac test build](https://github.com/Reliant2099/RipStream/actions/workflows/macos.yml)
can also be started manually from GitHub Actions or by pushing a dedicated
`mac-test-*` tag. Ordinary commits and Windows release tags do not trigger it.
Check the account's included compute usage first. The workflow has read-only access to code, uses no
developer credentials, and retains a private test artifact for three days.
It does not publish a release. Apple Developer ID signing, notarization and
physical testing are still needed before wider distribution. Gatekeeper may
block a downloaded test app. Use the local source build for development.
