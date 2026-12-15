# [![RipStream — Download social videos](.github/ripstream.png)](https://reliant2099.github.io/RipStream-Site/)

**Download videos or just the audio from YouTube, Facebook, Instagram, TikTok, X (Twitter), and Vimeo.** Paste a link into RipStream on Windows or Android to save a file you can use offline.

Back up your uploads, drop a Reel into a slideshow, or use the audio from an interview in your next production. For a public YouTube channel or playlist, preview the list and choose which videos to keep.

[Product page](https://reliant2099.github.io/RipStream-Site/) · [Public previews](https://github.com/Reliant2099/RipStream/releases) · [First launch](#first-launch) · [Build from source](#build-from-source) · [Contribute](CONTRIBUTING.md) · [License](#license)

## Downloads and source

Share the [device picker](https://reliant2099.github.io/RipStream-Site/#downloads) with friends. Download the Windows, Android, Mac, Linux and browser previews without a GitHub account.

| Platform | What you can do |
| :--- | :--- |
| **[macOS][macos]**<br>0.2.1&nbsp;·&nbsp;DMG | Export a local recording to M4A or MP4 on macOS 13+ with Apple silicon or Intel. This preview is ad hoc signed and lacks Apple notarization. [Mac setup](Source/macOS/README.md) |
| **[Windows][windows]**<br>1.6.5 · EXE | Download a video, save its audio, or back up a playlist. Requires Windows 10 or 11 x64 and .NET Framework 4.8. |
| **[Android][android]**<br>0.5.2 · APK | Share a public link with RipStream to save video or audio on your phone. Android 10+ ARM64. [GPLv3 source and licenses](https://github.com/Reliant2099/RipStream/releases/tag/android-0.5.2) |
| **[Extension][extension]**<br>1.1.1 · ZIP | Send a link from Brave, Chrome, Edge or Firefox 140+ to an existing installation of RipStream for Windows. |
| **[Linux][linux]**<br>0.1.0 · DEB | Convert local files to MP3 or MP4 on Ubuntu 24.04 LTS x86-64. |

Before opening a download, [check its SHA-256](https://reliant2099.github.io/RipStream-Site/#checksums) against the same version on the product page. Stop if the values differ. Use recordings you own or have permission to save.

## First launch

### Save your first video on Windows

1. Open RipStream from Start. For a first install, use the [Windows setup guide](https://github.com/Reliant2099/RipStream/blob/windows-2026.12.15-r3/Source/Packaging/Windows-setup.md).
2. Copy the link to a video you own or have permission to save. Under **From link**, choose **Paste** and check the **Save to** folder.
3. Choose **Download MP4** for video or **Download MP3** for audio. When the download finishes, the link clears and **Paste** returns. Click **Show file** to find your recording. If a download fails or you cancel it, the link stays available for retry.

Sites can restrict downloads. If a share link fails, try the full video address. To save several videos, open **Channels & playlists**, paste a public YouTube playlist or channel link and select **Preview**.

<details>
<summary><strong>Offline test</strong> · Try the five-second sample instead</summary>

Choose **From file** and select the [sample clip](Source/Manual/sample.mp4). Select **MP3** and click **Convert to MP3**. Play the result to hear a five-second tone. To try trimming, switch to **MP4**, enable **Trim clip** and set the range to **0:01–0:04**.

</details>

<details>
<summary><strong>macOS</strong> · Export a local recording</summary>

Open the disk image, drag RipStream to **Applications** and eject it. This build has an ad hoc signature and no Apple notarization. If macOS blocks it, follow [Apple’s guidance](https://support.apple.com/en-us/102445). Stop if you see a malware or corruption warning. Open RipStream from Applications, click **Choose File**, select **M4A** or **MP4** and **Export** to a new filename.

</details>

<details>
<summary><strong>Android</strong> · Save a video or audio track to your phone</summary>

Download the [signed APK][android]. Verify its checksum, open it in Files and tap **Install** or **Update**. **0.4 uses a different signing key from 0.3.** If an older copy conflicts, leave it installed to preserve its data. All 81 native files in 0.5.2 pass static 16 KB alignment checks. Runtime verification on a 16 KB device is still pending.

Open the public video in its app and tap **Share**. Choose **RipStream** if it appears, or use **Copy link** and tap **Paste** under **One video**. Choose **Video** or **Audio**, then tap the download button. Find your file in `Downloads/RipStream`. For private uploads, choose **My uploads** and import your own export from YouTube Studio or Google Takeout.

**Trouble with a Reel?** In Brave on Android, open the Facebook Reel and copy the URL from Brave’s address bar. For Instagram, tap **⋯** or **Share to** on the Reel, then **Copy link**. [See how to replace a Facebook share link or an Instagram chat link](https://github.com/Reliant2099/RipStream/blob/android-0.5.2/Source/Android/README.md#sharing-a-video-on-android).

</details>

<details>
<summary><strong>Browser extension</strong> · Send a link to Windows</summary>

Press **F1** in the Windows app and enable browser links. Extract the extension ZIP or use the [browser source](Source/Browser).

- **Brave, Chrome or Edge** · Enable **Developer mode** under Extensions. Choose **Load unpacked** and select the `Brave` folder.
- **Firefox 140+** · Open `about:debugging#/runtime/this-firefox`, choose **Load Temporary Add-on** and select `Firefox/manifest.json`. Repeat after restarting Firefox.

Open a supported video page and click **Open in RipStream** in the popup. Confirm the browser prompt and review the link in Windows. You decide when to start the transfer.

</details>

<details>
<summary><strong>Linux preview</strong> · Install the Ubuntu package</summary>

In the folder with the DEB, run the command below. APT installs the GTK and FFmpeg dependencies. Open **RipStream** from Applications, choose a local recording and save to a new name on a disk that supports hard links.

```sh
sudo apt install ./RipStream-Linux-0.1.0-amd64.deb
```

</details>

## Contribute

[Open an issue](https://github.com/Reliant2099/RipStream/issues/new) to describe a bug or suggest a feature. To edit RipStream, fork the repository, make a branch and send a pull request to `master`. The [contribution guide](CONTRIBUTING.md) includes a Mac quick start and checks for each platform. Issues and pull requests are public. Leave personal media, account details and private links out of reports.

## License

RipStream is free software under the [GNU General Public License version 3 only](LICENSE) (`GPL-3.0-only`). This grant covers RipStream’s original code across all platforms, including the browser extensions, build scripts and copies of that code in earlier official releases. Third-party components retain their own licenses and notices. RipStream comes without warranty.

You may use and change RipStream privately. You may also share or sell copies under GPL v3. When distributing a modified version, mark and date your changes, keep the license and notices, and license the covered work under GPL v3. When distributing binaries, provide the corresponding source as required by the license.

## Updates and rollback

On Windows, macOS and Android, choose **Check for updates**. If a new version is available, open the download page and install it manually. The [version list](updates/README.md) is also checked at launch, usually once a day.

**Stuck on “Retry update check” in Windows?** Close RipStream and install the [Windows 1.6.5 preview][windows] once. The installer is unsigned. [Verify the checksum](https://reliant2099.github.io/RipStream-Site/#windows) before running it. Setup may download up to 188 MB of media tools after you confirm.

<details>
<summary><strong>Update instructions</strong> · Keep your settings, browser links and history</summary>

Find **Check for updates** in the Windows title bar, at the bottom of the Mac window or beside **About RipStream** on Android.

- **Windows** · If you have a source checkout, `Check for Windows updates.cmd` downloads and verifies the installer without running it. Keep the previous folder for rollback. Disable browser links in the old copy with **F1** before enabling them in the new one. Preserve `%LOCALAPPDATA%\Cutroom` and each folder’s `.cutroom-batch-v1.tsv` for settings and completion history.
- **Android** · Open the [signed APK][android] and tap **Update** over a matching 0.4 or 0.5 installation. If Android reports a conflict, keep the existing app installed to preserve its data.

</details>

## Build from source

The default branch may differ from the code used to build a preview. Choose the matching version below.

[Windows 1.6.5](https://github.com/Reliant2099/RipStream/tree/windows-2026.12.15-r3) · [macOS 0.2.1](https://github.com/Reliant2099/RipStream/tree/macos-0.2.1) · [Android 0.5.2 and its source packages](https://github.com/Reliant2099/RipStream/releases/tag/android-0.5.2) · [Browser extension 1.1.1](https://github.com/Reliant2099/RipStream/tree/browser-1.1.1) · [Linux 0.1.0](https://github.com/Reliant2099/RipStream/tree/linux-0.1.0)

For older builds, open the matching [release](https://github.com/Reliant2099/RipStream/releases) and select its source archive. For Android, use the app, managed, media and Python source packages listed with the APK.

Read [AGENTS.md](AGENTS.md) and the matching component guide. For Windows, use the versions and checksums in [Components.txt](Source/Windows/Components.txt) to prepare `Apps\Windows\tools`. Copy [sample.mp4](Source/Manual/sample.mp4) to `Apps\Windows\Sample clip.mp4`.

[Windows](Source/Windows/README.md) · [macOS](Source/macOS/README.md) · [Android](Source/Android/README.md) · [Browser](Source/Browser/README.md) · [Linux](Source/Linux/README.md) · [Manual](Source/Manual/README.md) · [Packaging and releases](Source/Packaging/README.md)

Use the [sample clip](Source/Manual/sample.mp4) for offline conversion checks. See the [Windows guide](Source/Windows/README.md#channels-and-playlists) for supported video collections.

For the original portable snapshot, see the [archived instructions](HANDOFF.md) and [verification report](Verification/REPORT.md). Some paths and versions in that archive apply only to the original handoff.

[android]: https://github.com/Reliant2099/RipStream/releases/download/android-0.5.2/RipStream-Android-0.5.2-arm64.apk
[windows]: https://github.com/Reliant2099/RipStream/releases/download/windows-2026.12.15-r3/RipStream-Setup-1.6.5-x64.exe
[macos]: https://github.com/Reliant2099/RipStream/releases/download/macos-0.2.1/RipStream-macOS-0.2.1-universal.dmg
[extension]: https://github.com/Reliant2099/RipStream/releases/download/browser-1.1.1/RipStream-Browser-1.1.1.zip
[linux]: https://github.com/Reliant2099/RipStream/releases/download/linux-0.1.0/RipStream-Linux-0.1.0-amd64.deb
