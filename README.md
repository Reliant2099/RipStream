# [![RipStream — Download social videos](.github/ripstream.png)](https://reliant2099.github.io/RipStream-Site/)

**Download videos or just the audio from YouTube, Facebook, Instagram, TikTok, X (Twitter), and Vimeo.** Paste a link into RipStream on Windows or Android to save a file you can use offline.

Back up your uploads, drop a Reel into a slideshow, or use the audio from an interview in your next production. For a public YouTube channel or playlist, preview the list and choose which videos to keep.

[Product page](https://reliant2099.github.io/RipStream-Site/) · [Tester downloads](https://github.com/Reliant2099/RipStream-Testers) · [First launch](#first-launch) · [Updates](#updates-and-rollback) · [Build from source](#build-from-source)

## Downloads

These [private releases](https://github.com/Reliant2099/RipStream/releases) require access to this repository. **Invited testers** can [choose a device on the product page](https://reliant2099.github.io/RipStream-Site/#downloads) after accepting their GitHub invitation.

| Download | What you can do |
| :--- | :--- |
| **[Windows][windows]**<br>1.6.1 · ZIP | Download a video, save its audio, or back up a playlist. Requires Windows 10 or 11 x64 and .NET Framework 4.8. |
| **[macOS][macos]**<br>0.2.1&nbsp;·&nbsp;DMG | Export a local recording to M4A or MP4 on macOS 13+ with Apple silicon or Intel. |
| **[Android][android]**<br>0.4 · APK | Share a public link with RipStream to save video or audio on your phone. Android 10+ ARM64. **Fresh installs only.** |
| **[Extension][extension]**<br>1.1.0 · ZIP | Send a link from Brave, Chrome, Edge or Firefox 140+ to RipStream for Windows. Also in the Windows ZIP. |
| **[Linux][linux]**<br>0.1.0 · DEB | **Preview** · Convert local files to MP3 or MP4 on Ubuntu 24.04 LTS x86-64. |

Before opening a download, [check its SHA-256](https://reliant2099.github.io/RipStream-Site/#checksums) against the same version on the product page. Stop if the values differ. Use recordings you own or have permission to save.

## First launch

### Save your first video on Windows

1. Extract the entire ZIP into a new folder. Keep the tools and DLLs beside `RipStream\RipStream.exe`. Close other copies, then open the unsigned test build.
2. Copy the link to a video you own or have permission to save. Under **Video link**, choose **Paste** and check the **Save to** folder.
3. Choose **MP4** and click **Convert to MP4** for the video, or choose **MP3** and click **Convert to MP3** for just the audio. Click **Show file** to find your offline copy.

Sites can restrict downloads. If a share link fails, try the full video address. To save several videos, open **Channels & playlists**, paste a public YouTube playlist or channel link and select **Preview**.

<details>
<summary><strong>Offline test</strong> · Try the five-second sample instead</summary>

Choose **Local file** and select `Samples\Sample clip.mp4`. Select **MP3** and click **Convert to MP3**. Play the result to hear a five-second tone. To try trimming, switch to **MP4**, enable **Trim clip** and set the range to **0:01–0:04**. The Windows ZIP includes an illustrated HTML manual and a printable PDF.

</details>

<details>
<summary><strong>macOS</strong> · Export a local recording</summary>

Open the disk image, drag RipStream to **Applications** and eject it. This build has an ad hoc signature and no Apple notarization. If macOS blocks it, follow [Apple’s guidance](https://support.apple.com/en-us/102445). Stop if you see a malware or corruption warning. Open RipStream from Applications, click **Choose File**, select **M4A** or **MP4** and **Export** to a new filename.

</details>

<details>
<summary><strong>Android</strong> · Save a video or audio track to your phone</summary>

Open the APK in **Files** and tap **Install**. Keep Play Protect enabled. **0.4 uses a different signing key from 0.3.** If an older copy conflicts, leave it installed to preserve its data. Some native libraries may be incompatible with devices using 16 KB memory pages.

Share a public video link with RipStream or paste it under **One video**. Choose **Video** or **Audio**, then tap the download button. Find your file in `Downloads/RipStream`. For private uploads, choose **My uploads** and import your own export from YouTube Studio or Google Takeout.

</details>

<details>
<summary><strong>Browser extension</strong> · Send a link to Windows</summary>

Press **F1** in the Windows app and enable browser links. Extract the extension ZIP or use the Windows kit’s `Browser` folder.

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

<details>
<summary><strong>Downloads and invitations</strong> · Troubleshoot a 404 or invite a tester</summary>

Sign in with the GitHub account that accepted the invitation. The [tester repository](https://github.com/Reliant2099/RipStream-Testers) and this source repository have separate access lists. Share the [public product page](https://reliant2099.github.io/RipStream-Site/) with testers. Only [invite trusted people](https://github.com/Reliant2099/RipStream-Testers/settings/access) because collaborators there also have write access.

</details>

## Updates and rollback

Windows, macOS and Android check a [version list](updates/README.md) at launch, usually once a day. **Check for updates** runs the check immediately. The published builds open this repository’s private release page. Invited testers should download updates from the [product page](https://reliant2099.github.io/RipStream-Site/). Install updates manually on all platforms.

<details>
<summary><strong>Update instructions</strong> · Keep your settings, browser links and history</summary>

Find **Check for updates** in the Windows title bar, at the bottom of the Mac window or beside **About RipStream** on Android.

- **Windows** · The checkout’s `Check for Windows updates.cmd` uses a signed-in GitHub CLI to verify and save a new ZIP or opens Releases in a browser. Keep the previous folder for rollback. Disable browser links in the old copy with **F1** before enabling them in the new one. Preserve `%LOCALAPPDATA%\Cutroom` and each folder’s `.cutroom-batch-v1.tsv` for settings and completion history.
- **Android** · Install future updates over 0.4 using the same signing identity. Keep signing material off GitHub.

</details>

## Build from source

Read [AGENTS.md](AGENTS.md) and the matching component guide. For Windows, copy the released `tools` folder to `Apps\Windows\tools` and `Samples\Sample clip.mp4` to `Apps\Windows\Sample clip.mp4`. The supplied binaries stay outside Git.

[Windows](Source/Windows/README.md) · [macOS](Source/macOS/README.md) · [Android](Source/Android/README.md) · [Browser](Source/Browser/README.md) · [Linux](Source/Linux/README.md) · [Manual](Source/Manual/README.md) · [Packaging and tester releases](Source/Packaging/README.md)

The [sample clip](Source/Manual/sample.mp4) and [fictional track list](Source/Windows/tests/fixtures/ten-songs.tsv) are safe for local checks. The [Windows review guide](Source/Windows/README.md#playlist-review) covers file imports. Music service sync is on hold.

For the original portable snapshot, see the [archived instructions](HANDOFF.md) and [verification report](Verification/REPORT.md). Some paths and versions in that archive apply only to the original handoff.

[windows]: https://github.com/Reliant2099/RipStream/releases/download/windows-2026.12.14-r3/RipStream-Windows-x64-2026-12-14-r3.zip
[macos]: https://github.com/Reliant2099/RipStream/releases/download/macos-0.2.1/RipStream-macOS-0.2.1-universal.dmg
[android]: https://github.com/Reliant2099/RipStream/releases/download/android-0.4/RipStream-Android-0.4-arm64.apk
[extension]: https://github.com/Reliant2099/RipStream/releases/download/browser-1.1.0/RipStream-Browser-1.1.0.zip
[linux]: https://github.com/Reliant2099/RipStream/releases/download/linux-0.1.0/RipStream-Linux-0.1.0-amd64.deb
