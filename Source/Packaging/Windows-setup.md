# Windows 1.6.6 online setup

Use **Download EXE** on the [Windows tab](https://reliant2099.github.io/RipStream-Site/#windows). This preview is unsigned. Verify its SHA-256 with `Get-FileHash .\RipStream-Setup-1.6.6-x64.exe` and compare the complete value with the product page. If the checksum differs, or your security software blocks the download, stop.

## Install for your account

1. Use Windows 10 or 11 x64 with .NET Framework 4.8 and about 1 GB free during setup. Close RipStream. Keep any older portable folder for rollback.
2. Run Setup. Optional desktop and sample shortcuts start unchecked on a fresh installation. An upgrade remembers your choices. Review the destination and media tools. Choose **Install** to download the tools directly from their publishers on GitHub. The three downloads total about 188 MB. Cancelling at the review page leaves everything unchanged.
3. Open **RipStream** from Start. For offline help, search Start for **RipStream user manual** to open the HTML guide, or **RipStream user manual (PDF)** to read or print the PDF. Both files are also in the app folder beside `START HERE.txt` and `Privacy.md`.
4. To connect a [browser extension](../Browser/README.md#install-or-update), press **F1** in the app and choose **Enable browser links**. If you used a portable copy, choose **Switch browser links…** and check both paths before confirming.

## Try a five-second conversion

1. Choose **From file** and click **Browse…**. Paste `%LOCALAPPDATA%\Programs\RipStream\Samples\Sample clip.mp4` into the file picker and click **Open**. If you selected the sample shortcut during setup, **RipStream samples** in Start opens the same folder.
2. Choose **MP3**, check **Save to** and click **Convert to MP3**. Choose **Show file** and play the five-second tone in File Explorer.
3. To try a video link, choose **From link** and paste an address you have permission to save. Choose **MP4** and click **Download MP4**. For YouTube, **Watch now** opens the video in your browser.

## Repair or uninstall

To repair, close the app and rerun the installer. It can reuse a complete matching tool set offline. Setup replaces all four programs with the verified versions if any are missing or changed. Keep customized copies separately before repair. Use Windows Settings to uninstall. Keep saved media, `%LOCALAPPDATA%\Cutroom` and each output folder's `.cutroom-batch-v1.tsv` if you want to resume work later.

GitHub and its file servers receive ordinary download requests. Setup verifies the two ZIPs and the standalone downloader before installation, then checks each program's SHA-256. If verification fails, stop and check the release page for an updated installer. Do not use an unverified file.

| Upstream package | Installed programs |
| --- | --- |
| [Gyan 9.1 essentials](https://github.com/GyanD/codexffmpeg/releases/tag/9.1) | FFmpeg and FFprobe |
| [Deno 2.9.9](https://github.com/denoland/deno/releases/tag/v2.9.9) | Deno x64 |
| [yt-dlp 2026.12.12](https://github.com/yt-dlp/yt-dlp/releases/tag/2026.12.12) | yt-dlp x64 |

## Verify a release candidate

Start with the [verified development candidate](README.md#offline-checks-and-local-candidates) including the player, PDF and ZIP checksums. The online setup builder uses an explicit inventory, excludes the player and media executables, and keeps the original candidate intact. Only the public build uses [the download flow](public-tools.iss) and [the fixed-name ZIP reader](UnpackTools.cs). The pinned inputs and [per-program digests](../Windows/Components.txt) must be reviewed together whenever tools change.

Run from the repository root on Windows. Substitute your verified candidate folder, compiler path and fresh screenshot directory. Building with `--public` downloads the three assets during an isolated trial. The trial checks that silent mode needs explicit download consent, verifies all installed bytes, repairs a damaged sample offline and checks uninstallation. The UI check uses a private desktop and exits before installation.

```powershell
py -3.12 -B Source/Packaging/setup.py CANDIDATE --public --compiler C:\Tools\Inno\ISCC.exe
.\Source\Packaging\test_setup_ui.ps1 -Public -InstallerPath CANDIDATE\public-setup\RipStream-Setup-1.6.6-x64.exe -OutputPath CANDIDATE\public-wizard
```

To refresh the manual for this build, pass `--manual PATH` pointing to the QA output containing `RipStream User Manual.html` and `proof.pdf`. Use `--output PATH` to write into a new directory. Verify the release against the resulting SHA256SUMS.txt. Only the EXE in the public output is the online installer. The similarly named local installer and development ZIP contain different payloads.
