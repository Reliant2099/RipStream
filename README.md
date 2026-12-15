<img src="Source/Manual/logo.png" align="right" width="80" alt="">

# RipStream

Turn a recording into a video for editing or an audio file for listening. Start with a five-second sample on Windows, try a local export on Mac or Linux, or take a recording with you on Android.

[Product page](https://reliant2099.github.io/RipStream-Site/) · [All releases](https://github.com/Reliant2099/RipStream/releases) · [Tester downloads](https://github.com/Reliant2099/RipStream-Testers) · [Build from source](#build-from-source)

## Downloads

| Download | Requirements | What you can try |
| --- | --- | --- |
| [Windows 1.6.1 · ZIP](https://github.com/Reliant2099/RipStream/releases/download/windows-2026.12.14-r3/RipStream-Windows-x64-2026-12-14-r3.zip) | Windows 10 or 11 x64, .NET Framework 4.8 | Trim a clip, convert audio, review a batch or stage files for Jellyfin. |
| [macOS 0.2.1 · DMG](https://github.com/Reliant2099/RipStream/releases/download/macos-0.2.1/RipStream-macOS-0.2.1-universal.dmg) | macOS 13+, Apple silicon or Intel | Export a local recording to M4A or MP4. |
| [Android 0.4 · APK](https://github.com/Reliant2099/RipStream/releases/download/android-0.4/RipStream-Android-0.4-arm64.apk) | Android 10+, ARM64, fresh install | Share a supported link or import your own recordings. |
| [Browser extension 1.1.0 · ZIP](https://github.com/Reliant2099/RipStream/releases/download/browser-1.1.0/RipStream-Browser-1.1.0.zip) | RipStream for Windows with Brave, Chrome, Edge or Firefox 140+ | Send the current tab to the desktop app for review. |
| [Linux 0.1.0 · DEB](https://github.com/Reliant2099/RipStream/releases/download/linux-0.1.0/RipStream-Linux-0.1.0-amd64.deb) | Ubuntu 24.04 desktop, x86-64 | **Preview** · Convert a local file to MP3 or MP4. |
| [Docker 0.1.0 · ZIP](https://github.com/Reliant2099/RipStream/releases/download/docker-0.1.0/RipStream-Docker-0.1.0-experimental.zip) | Linux with Docker Compose v2 | **Experimental** · Check the Jellyfin companion in isolation. |

These are private test builds. Use media you own or have permission to save. Before opening a file, compare its SHA-256 with the same version on the [public product page](https://reliant2099.github.io/RipStream-Site/). Stop if they differ.

**Seeing a 404?** Sign in to GitHub with the account invited to this repository. Friends should accept their separate invitation and use the [tester downloads](https://github.com/Reliant2099/RipStream-Testers). Only invite trusted people to the [tester repository](https://github.com/Reliant2099/RipStream-Testers/settings/access). Collaborators there can also write to it.

## First launch

### Windows

1. Extract the entire ZIP to a new folder. Keep its tools and DLLs beside the unsigned `RipStream\RipStream.exe`. Close other copies and launch it.
2. Choose **Local file**, select `Samples\Sample clip.mp4` and choose a new output folder. Select **MP3** and convert. Play the result to hear a five-second tone.
3. For a library export, **Keep in Jellyfin** saves a copy in a folder you choose. Jellyfin needs separate read access and a library scan. The ZIP includes an illustrated HTML guide and a printable PDF.

### macOS

Open the disk image, drag RipStream to **Applications** and eject it. This build has an ad hoc signature and no Apple notarization. If macOS blocks it, follow [Apple’s guidance](https://support.apple.com/en-us/102445). Stop if you see a malware or corruption warning. Open RipStream from Applications, click **Choose File**, select **M4A** or **MP4** and **Export** to a new filename.

### Android

Open the APK in **Files** and tap **Install**. Keep Play Protect enabled. **0.4 uses a different signing key from 0.3.** If an older copy conflicts, leave it installed to preserve its data. For a first check, use **My uploads**, choose one short recording and look for the result in `Downloads/RipStream`. Some native libraries may be incompatible with devices using 16 KB memory pages.

### Browser extension

Press **F1** in the Windows app and enable browser links. Extract the extension ZIP or use the Windows kit’s `Browser` folder.

- **Brave, Chrome or Edge** · Enable **Developer mode** under Extensions. Choose **Load unpacked** and select the `Brave` folder.
- **Firefox 140+** · Open `about:debugging#/runtime/this-firefox`, choose **Load Temporary Add-on** and select `Firefox/manifest.json`. Repeat after restarting Firefox.

Open a supported video page and click **Open in RipStream** in the popup. Confirm the browser prompt and review the link in Windows. You decide when to start the transfer.

### Linux preview

In the folder with the DEB, run the command below. APT installs the GTK and FFmpeg dependencies. Open **RipStream** from Applications, choose a local recording and save to a new name on a disk that supports hard links.

```sh
sudo apt install ./RipStream-Linux-0.1.0-amd64.deb
```

### Experimental Docker kit

Extract to a new directory away from any live deployment. Follow **First check on Linux** in `START HERE.txt` to prepare empty folders, inspect the mounts and build the image. Run the following check and look for **Validated 0 subscriptions**.

```sh
docker compose run --rm --no-deps ripstream --check
```

Stop there for the first test. This validates settings without connecting to Jellyfin or fetching media. Cleanup starts off. The companion can later save completed videos to a folder Jellyfin scans. Streaming and an in-player button are outside this build.

## Updates and rollback

Windows, macOS and Android check a [public version list](updates/README.md) at launch, usually once a day. Use **Check for updates** in the Windows title bar, at the bottom of the Mac window or next to **About RipStream** on Android. **Update** opens the release in this private repository. Install it manually. Friends should return to the [product page](https://reliant2099.github.io/RipStream-Site/) for their copy. The browser, Linux and Docker kits update manually.

- **Windows** · The checkout’s `Check for Windows updates.cmd` uses a signed-in GitHub CLI to verify and save a new ZIP or opens Releases in a browser. Keep the previous folder for rollback. Disable browser links in the old copy with **F1** before enabling them in the new one. Preserve `%LOCALAPPDATA%\Cutroom` and each folder’s `.cutroom-batch-v1.tsv` for settings and completion history.
- **Android** · Install future updates over 0.4 using the same signing identity. Keep signing material off GitHub.
- **Docker** · Keep configuration, media and state outside version control. Preserve state across upgrades.

## Build from source

Read [AGENTS.md](AGENTS.md) and the matching component guide. For Windows, copy the released `tools` folder to `Apps\Windows\tools` and `Samples\Sample clip.mp4` to `Apps\Windows\Sample clip.mp4`. The supplied binaries stay outside Git.

[Windows](Source/Windows/README.md) · [macOS](Source/macOS/README.md) · [Android](Source/Android/README.md) · [Browser](Source/Browser/README.md) · [Linux](Source/Linux/README.md) · [Jellyfin](Jellyfin/README.md) · [Manual](Source/Manual/README.md) · [Packaging and tester releases](Source/Packaging/README.md)

The [sample clip](Source/Manual/sample.mp4) and [fictional track list](Source/Windows/tests/fixtures/ten-songs.tsv) are safe for local checks. The [Windows review guide](Source/Windows/README.md#playlist-review) covers file imports. Music service sync is on hold.

For the original portable snapshot, see the [archived instructions](HANDOFF.md) and [verification report](Verification/REPORT.md). Some paths and versions in that archive apply only to the original handoff.
