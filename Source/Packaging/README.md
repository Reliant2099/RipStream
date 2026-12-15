# Packaging RipStream

For installation and first use, see the [Windows setup guide](Windows-setup.md),
[Android instructions](../Android/README.md#installing-the-public-preview)
or [browser extension setup](../Browser/README.md#install-or-update).
The steps below are for testing and packaging the source.

## Offline checks and local candidates

Run from the checkout root with Python 3.12 and Node 24. Each command runs
the packaging tests, checks both extensions and builds a temporary HTML
manual. Pick the command for the platform you changed. These checks run
locally and leave published packages, feeds and signing keys alone.

```powershell
py -3.12 -B Source/Packaging/verify_local.py
py -3.12 -B Source/Packaging/verify_local.py --linux-engine
py -3.12 -B Source/Packaging/verify_local.py --windows --player --browser-qa --upgrade
py -3.12 -B Source/Packaging/verify_local.py --android --require-16k
```

- **Windows** needs the [local tools and WPF prerequisites](../Windows/README.md#build-test-and-run) and an interactive desktop. The wrapper verifies all four tool hashes, compiles fresh binaries, runs synthetic tests and reopens the resulting ZIP. It verifies each member, then runs the UI tests against the extracted EXE. Output goes under a new `dist/local/` folder. The wrapper writes `SHA256SUMS.txt` after the extracted app passes. The Windows ZIP includes a five-second sample clip and omits GitHub CLI. The adjacent extension ZIP includes setup instructions. The two submission archives are unsigned drafts.
- **Optional extras** — `--player` uses a previously cached, checksum-verified WebView2 SDK. Without it, **Watch now** opens a browser. `--browser-qa` runs the [popup checks](../Browser/README.md#optional-developer-checks) and [manual checks](../Manual/README.md#pdf-and-browser-checks) with Playwright and Chrome. Set `RIPSTREAM_TEST_BRAVE` for the additional Brave test. The browser checks add a printable PDF to the Windows ZIP. The HTML manual is always included.
- **Windows upgrade** — `--upgrade` adds a separate ZIP in `upgrade/` for a user who already has the verified tools. It omits media tools and the embedded player. Read [the upgrade instructions](upgrade-start.txt) before trying it. The included helper copies only known files into an empty tools location on a local, unsynced drive. Stop if local script policy blocks it. The automated check verifies the script against the local template before exercising it on disposable folders with a process-only policy override. Require the final success message from the check before using the kit.
- **Android** needs a short path, JDK 17 in JAVA_HOME and the [verified dependency caches](../Android/README.md). This check runs the [manual QA](../Manual/README.md#pdf-and-browser-checks) with Playwright and Chrome, builds an unsigned APK and compares both embedded guides with the verified HTML and PDF. It checks 16 KB alignment for all native binaries. The 0.5.3 build uses [six pinned native inputs](../Android/pack/native/prepare.py). Keep signing separate from this verification run.
- **Linux** needs FFmpeg and ffprobe. Windows uses the verified tools in Apps. GTK needs the native Linux environment. See the [DEB guide](../Linux/README.md).

If you have a previously verified Windows ZIP and its independently recorded SHA-256, use the output directory printed by the successful build in place of `CANDIDATE`. Replace PREVIOUS_ZIP and TRUSTED_SHA256 with that file path and digest. The test checks the old ZIP against the supplied checksum and reruns the UI suite with its tools in a temporary copy of the upgrade.

```powershell
py -3.12 -B Source/Packaging/test_upgrade_kit.py CANDIDATE --previous-zip PREVIOUS_ZIP --previous-sha256 TRUSTED_SHA256
```

The [release catalog](../../updates/README.md) lists public downloads and the current feed versions. Keep local outputs out of that catalog. Check redistribution permissions, tool licenses, notices and the [privacy guide](../../PRIVACY.md) before sharing a build. Hosted jobs can consume billed minutes. Local checks are the default.

## Windows setup wizard

For a public build, follow the [Windows setup guide](Windows-setup.md). The instructions below apply to the local, bundled test build only.

Fresh builds include only `Samples\Sample clip.mp4`. In-place upgrades leave
other files in that folder untouched, including examples from older releases.
Check that [the local guide](windows-start.txt), [the public guide](windows-public-start.txt)
and [the offline upgrade guide](upgrade-start.txt) match the controls in the
build. The extension packager takes its own `START HERE.txt` from the
numbered [Install or update](../Browser/README.md#install-or-update) section.

Use a complete, successful Windows candidate from the command above with both the player and the printable manual. Use the verified x64 [Inno Setup 7.1.1](https://github.com/jrsoftware/issrc/releases/tag/is-7_1_1) compiler. The upstream installer has SHA-256 `8a5a6711c3766a6e5fb74f280ba0e3551e719ce94538d901fdbd1f8f9920b3f0`. Check its digital signature from Pyrsys B.V. The [portable installation option](https://jrsoftware.org/inno-setup/documentation/topic_technotes.htm) can keep these build tools outside the checkout. The builder pins the compiler separately.

Replace CANDIDATE with the completed build folder and supply the path to ISCC.exe. Use a fresh screenshot folder.

```powershell
py -3.12 -B Source/Packaging/setup.py CANDIDATE --compiler C:\Tools\Inno\ISCC.exe
.\Source\Packaging\test_setup_ui.ps1 -InstallerPath CANDIDATE\setup\RipStream-Setup-1.6.6-x64.exe -OutputPath CANDIDATE\wizard
```

The first step verifies the ZIP, extracts the allowed files, draws the side panel, runs isolated install, repair and uninstall checks and emits a separate setup EXE and checksum. In trial builds, shortcuts stay under the test folder, Add/Remove Programs registration is off and protocol cleanup is excluded. The final wizard test uses a private desktop and cancels at the review stage. Try the real Windows Settings entry and protocol cleanup in a disposable account before wider distribution.

### After installing the real setup EXE

On Windows, from the checkout root, pass the **verified build folder** that supplied the installer. The account must own the installation. This check reads the Start menu links and uninstall entry, compares installed bytes, then runs the installed WPF window offscreen with a temporary settings file and the included sample. It uses FFprobe and FFmpeg to inspect and decode both outputs. It never installs, uninstalls or switches a browser registration.

```powershell
.\Source\Packaging\test_installed.ps1 -Candidate CANDIDATE
```

Expect a five-second stereo MP3 and a three-second H.264/AAC MP4 trimmed from 0:01 to 0:04. The test prints a temporary directory containing only its own test files.

## Build packages

- [Windows](../Windows/README.md), [Mac](../macOS/README.md) and [Android](../Android/README.md) have separate build and signing instructions. Keep all signing material outside the repository and release archives. Version 0.5.3 uses the same private signing certificate as 0.4.
- The browser archive is a separate Windows companion. Run `node Source/Browser/tests/links.cjs` and `py -3.12 Source/Browser/package.py` from the checkout root. The script refuses to replace an existing archive. See the [browser guide](../Browser/README.md) for popup checks.
- The manual [Linux verification workflow](https://github.com/Reliant2099/RipStream/actions/workflows/linux.yml) checks build, installation, launch and removal on Ubuntu 24.04 amd64. It does not publish a package. For a local check, use the [desktop build guide](../Linux/README.md).
- Linux ships compiled Python bytecode. Bytecode can be reverse engineered. Extension scripts are necessarily visible to recipients. Inspect each archive before sharing it.

## Public releases and private testing

RipStream is ad-free. Review the final files and setup flow for unrequested add-ons, promotional pop-ups, adware and malware. Check the media tools and their publishers, preserve normal operating system protections and stop on a warning or hash mismatch. Matching checksums establish file identity. They cannot certify a file as safe.

1. [RipStream releases](https://github.com/Reliant2099/RipStream/releases) are public when published. Use the [public Windows setup](Windows-setup.md) for downloads. Keep private test builds and tool bundles local. Never upload signing keys, account data, media exports or credentials. Workflow logs and build artifacts can also be visible to others.
2. For a public preview, check the version, file list and SHA-256 before publishing. Verify the downloaded file while signed out. Only announce available builds in the [update feed](../../updates/README.md).
3. Update the [product page](https://github.com/Reliant2099/RipStream-Site) separately. Set the release tag, filename, hash and instructions for each public download. Use a build guide for source-only platforms. [Refresh the manuals and artwork](../Manual/README.md#refresh-the-website-and-artwork). Check the FAQs, device links, keyboard navigation, mobile layout and checksum copying.
4. Use [this template](tester-report.md) for bug reports. Review screenshots and logs for personal information before sharing. Keep test packages, private notes and signing credentials out of pull requests.
