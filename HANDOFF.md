# Original RipStream portable handoff · 14 December 2026

**Archived snapshot.** This file describes the original ZIP with Windows 1.6.0, Android 0.3 and the 1.1.0 browser extension. The files and checksums below belong to that archive.

For today’s public previews, see the [project README](README.md), [user manual](https://reliant2099.github.io/RipStream-Site/manual.html) and [official downloads](https://reliant2099.github.io/RipStream-Site/). You can download without a GitHub account. Use the Windows installer for a current installation. For source work, start with [AGENTS.md](AGENTS.md) and [current verification steps](Source/Packaging/README.md).

## Verify an original archive

1. Keep a separate copy of the original ZIP. Extract the entire folder to a short, writable Windows path. The original Android test runner expects a plain ASCII path.
2. Before editing, open PowerShell in the extracted folder containing `Verify.py` and `SHA256SUMS.txt`. Run `py -3.12 .\Verify.py`. The verifier checks listed files and ignores extras. Investigate unexpected differences against a fresh extraction. Edited files will differ.
3. The archive’s `START HERE.html` links to the included software and guides. For a local test with a trusted copy, convert `Apps\Windows\Sample clip.mp4` to MP3 in an empty folder and play the five-second tone. See the [original verification report](Verification/REPORT.md).

The Git checkout omits the original verifier, snapshot checksums and portable app bundles. Follow the [Windows build guide](Source/Windows/README.md#build-test-and-run) to prepare the tools and sample for development.

## What the ZIP contained

| Component | Original archive path | Current source guide |
| --- | --- | --- |
| Windows 1.6.0 | `Apps\Windows\RipStream.exe` with tools, licenses and a sample | [Windows](Source/Windows/README.md) |
| Android 0.3 beta | `Apps\Android\RipStream-Android-0.3.apk` | [Android](Source/Android/README.md) |
| Open in RipStream 1.1.0 | `Apps\Browser\Setup.txt`, `Brave` and `Firefox` folders | [Browser extensions](Source/Browser/README.md) |
| Offline manual | `Apps\RipStream User Manual.html` and `Apps\RipStream User Manual.pdf` | [Manual](Source/Manual/README.md) |
| Promo kit | `Promo\Editable`, `Promo\Copy.md` and the exported announcement and social graphics | [Product page](https://reliant2099.github.io/RipStream-Site/) |

The archive’s `Verify.py --export-test-kit` option reproduced the listed `Apps` files after checking their hashes. It did not build updated software. For current packages use the [packaging guide](Source/Packaging/README.md) and checksums for the exact version.

## Preserve an existing installation

- **Windows.** Keep `%LOCALAPPDATA%\Cutroom` and each output folder’s hidden `.cutroom-batch-v1.tsv`. Browser links use `cutroom://`. Close the old copy, press **F1** in the new one and check both paths before switching. See the [browser link guide](Source/Windows/README.md#browser-links).
- **Android.** The original 0.3 APK used a different signing certificate. Later public APKs cannot update it in place even though the app ID is still `app.cutroom.phone`. If Android reports a conflict, keep the old installation to preserve its data. See [Android installation notes](Source/Android/README.md#installing-the-public-preview). Keep signing material outside the project and shared archives.
- **Personal data.** Settings, sign-ins and download history stay on the device. Review the [privacy and storage guide](PRIVACY.md) before making backups or sharing a test report.
