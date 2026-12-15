# Windows 1.6.4 online setup

Use **Download EXE** on the [Windows tab](https://reliant2099.github.io/RipStream-Site/#windows). This preview is unsigned. Verify its SHA-256 with `Get-FileHash .\RipStream-Setup-1.6.4-x64.exe` and compare the complete value with the product page. If the checksum differs, or your security software blocks the download, stop.

## Install for your account

1. Use Windows 10 or 11 x64 with .NET Framework 4.8 and about 1 GB free during setup. Close RipStream. Keep any older portable folder for rollback.
2. Run Setup. Optional desktop and sample shortcuts start unchecked on a fresh installation. An upgrade remembers your choices. Review the destination and media tools. Choose **Install** to download the tools directly from their publishers on GitHub. The three downloads total about 188 MB. Cancelling at the review page leaves everything unchanged.
3. Open **RipStream** from Start. Choose **Local file** and try the five-second sample in the installation's Samples folder. Use **F1** to connect an existing browser extension. **Watch now** opens your browser on a fresh installation.
4. To repair, close the app and rerun the installer. It can reuse a complete matching tool set offline. Setup replaces all four programs with the verified versions if any are missing or changed. Keep customized copies separately before repair. Use Windows Settings to uninstall. Keep saved media, `%LOCALAPPDATA%\Cutroom` and each output folder's `.cutroom-batch-v1.tsv` if you want to resume work later.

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
.\Source\Packaging\test_setup_ui.ps1 -Public -InstallerPath CANDIDATE\public-setup\RipStream-Setup-1.6.4-x64.exe -OutputPath CANDIDATE\public-wizard
```

To refresh the manual for this build, pass `--manual PATH` pointing to the QA output containing `RipStream User Manual.html` and `proof.pdf`. Use `--output PATH` to write into a new directory. Verify the release against the resulting SHA256SUMS.txt. Only the EXE in the public output is the online installer. The similarly named local installer and development ZIP contain different payloads.
