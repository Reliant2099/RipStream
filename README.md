# RipStream

**[Windows ZIP](https://github.com/Reliant2099/RipStream/releases/latest)** · **[Android APK](https://github.com/Reliant2099/RipStream/releases/tag/android-0.4)** · **[Mac DMG](https://github.com/Reliant2099/RipStream/releases/tag/macos-0.2.1)** · [All versions](https://github.com/Reliant2099/RipStream/releases)

Sign in to GitHub with an account that has access to this private repository.
On the release page, choose the file for your device under **Assets**.
GitHub's automatically generated source archives contain code only.

## Keeping your apps up to date

Windows 1.6.1, Mac 0.2.0 and Android 0.4 add in-app checks at launch.
Choose **Check for updates** in the Windows title bar, at the bottom of
the Mac window or beside **About RipStream** on Android. If a newer build
is listed for your platform, **Update** opens that release on GitHub.
Sign in using your browser, download the asset and install it manually.
Your current installation keeps running during the check.

The apps look for a small [version list](updates/README.md) on GitHub.
The Windows kit also supports an existing GitHub CLI sign-in for private
checks. Without a reachable list you can still open **Releases** in a browser.
Choose **Watch → Custom → Releases** to get notifications from GitHub.

On Windows, double-click **Check for Windows updates.cmd** in this checkout.
It checks the newest published Windows ZIP using a signed-in GitHub CLI,
verifies its SHA-256 checksum and saves it beside the shortcut. It leaves
existing files alone. If the CLI or PowerShell is unavailable, the shortcut
opens the releases page in your browser. It never runs the downloaded app.

| Platform | How to update |
| --- | --- |
| [Windows x64](Source/Windows/README.md) | Exit RipStream. Extract the entire release ZIP into a new folder. Open `RipStream\RipStream.exe` and test **Local file** with the sample under `Samples`. Keep the previous folder until the new one works. |
| [Browser extensions](Source/Browser/README.md) | If you move the app, use **F1** in the new copy to register browser links there. Load the new unpacked extension folder if the release includes extension changes. |
| [Android](Source/Android/README.md) | Open the 0.4 APK in Files on a fresh Android 10+ ARM64 device. Its new signature cannot replace the original 0.3 handoff installation. Keep that installation intact if you have one. |
| [macOS](Source/macOS/README.md) | Open the 0.2.1 DMG and drag RipStream to Applications on macOS 13+ (Apple silicon or Intel). The private beta exports local M4A and MP4 files. It has no Developer ID or notarization, so macOS may block the first launch. |
| [Jellyfin](Jellyfin/README.md) | Server updates are separate and manual. Keep configuration, library files and state outside Git. |

Windows preferences stay in `%LOCALAPPDATA%\Cutroom`. Keep each download
folder's hidden `.cutroom-batch-v1.tsv` to retain its completion history.
For a rollback, close the new app, reopen the previous one and register browser
links there again if needed. No GitHub password or token belongs in RipStream.

## Building from Git

For Windows development, copy the release's complete `tools` folder into
`Apps\Windows\tools` and its `Samples\Sample clip.mp4` into `Apps\Windows`.
These files stay outside Git. Follow the [Windows build guide](Source/Windows/README.md).
See the [manual sources](Source/Manual/README.md) and the original
[verification report](Verification/REPORT.md) for background.

### Local development

Launch the local development build at `Source\Windows\bin\RipStream.exe`. Choose **Playlist review…** and import [the ten-song example](Source/Windows/tests/fixtures/ten-songs.tsv) to compare recordings. The [Windows guide](Source/Windows/README.md#playlist-review) covers Spotify and Apple Music exports, Watch now and local Jellyfin staging.

<details>
<summary>Original portable handoff instructions · applies only to the separate full archive</summary>

The original archive also includes Apps, Verify.py, checksums and artwork. Links
to those files below refer to the extracted archive.

This is a portable snapshot from 14 December 2026. It contains the runnable test builds and the files needed to keep developing them. The source tree is ready to open as a folder in Codex. It carries no prior chat, account sessions, private media, build caches or Git history.

## First session on your home PC

1. Keep the original ZIP as a backup. Extract the whole folder to a short, writable Windows path such as `C:\Projects\RipStream Handoff`. Use a plain ASCII path for the Android test runner.
2. Open [START HERE.html](START%20HERE.html) for shortcuts. To try the app, run `Apps\Windows\RipStream.exe` with its adjacent tools. Select **Local file**, choose `Apps\Windows\Sample clip.mp4`, save an MP3 and listen for the five-second tone.
3. Open the **folder containing this README and AGENTS.md** as a project in Codex. Start a new chat there. Give Codex the prompt below, followed by the first change you want.
4. Before editing, run `py -3.12 .\Verify.py` from this folder or ask Codex to do it. The verifier checks the listed files against the original snapshot. Changes to them will register as differences after editing. Extra files are ignored. If a file differs before any edits, compare against a fresh extraction.

> Read AGENTS.md and README.md. Verify this RipStream handoff with Verify.py before editing. Read the README for the component we're changing, summarize the current state, and run the relevant local checks. Use the editable sources and keep existing app IDs, download history and browser links compatible. Tell me which tests need a physical device or live server.

The prebuilt Windows app, browser extension, Android APK and offline manual can be used without the developer tools. Python 3.12 or newer works for the verification script, manual and server tests. On machines without the Python launcher, use `python` if it points to the right version.

## Find the right files

| Component | Ready to use | Editable project and instructions |
| --- | --- | --- |
| Windows 1.6.0 | [Windows folder](Apps/Windows/) with tools, licenses and sample clip | [WPF and C#](Source/Windows/README.md) |
| Android 0.3 beta | [ARM64 APK](Apps/Android/RipStream-Android-0.3.apk) | [Java, build scripts and dependency locks](Source/Android/README.md) |
| Open in RipStream 1.1.0 | [Setup for Brave, Chrome, Edge or Firefox](Apps/Browser/Setup.txt) | [Manifest V3 folders and tests](Source/Browser/README.md) |
| Jellyfin companion | [Offline subscription editor](Jellyfin/Subscriptions.html) | [Worker, Compose configuration and tests](Jellyfin/README.md) |
| User manual | [Searchable HTML](Apps/RipStream%20User%20Manual.html) · [Printable PDF](Apps/RipStream%20User%20Manual.pdf) | [Text, layout, screenshots and generator](Source/Manual/README.md) |
| Promo kit | [Announcement](Promo/Announcement-1920x1080.png) · [Square post](Promo/Social-1080x1080.png) | [Editable SVGs](Promo/Editable/) · [Captions and descriptions](Promo/Copy.md) |
| Test evidence | [Results and remaining live checks](Verification/REPORT.md) | Test programs live alongside each project. |

## Work from the sources

**Windows.** Use Windows 10 or 11 x64 with .NET Framework 4.8 and PowerShell. The project includes the build script. For a quick offline check, start PowerShell here.

~~~powershell
Push-Location .\Source\Windows
.\tests\test.ps1 -ToolsPath ..\..\Apps\Windows\tools
Pop-Location
~~~

Follow the Windows README to build into `bin`, copy the tools and run the WPF checks. The supplied EXE is unsigned. Use only trusted copies. Firefox installed under Program Files is optional for one-time sign-in. Public links and local conversions work without the sign-in step.

**Browser.** Run `node .\Source\Browser\tests\links.cjs` with Node.js 24. No npm install is needed for that command. To try the release on the home PC, enable browser links in the Windows app with **F1**. Use **Load unpacked** in Brave, Chrome or Edge and select `Apps\Browser\Brave`. Firefox 140+ uses the temporary manifest in `Apps\Browser\Firefox`. Reload it after restarting Firefox. For development, load the matching directory under `Source\Browser`. Use one registered desktop executable at a time.

**Android.** The included APK installs independently on compatible Android 10+ ARM64 devices. Public links use signed-out access. Private uploads use files exported through Google Takeout or YouTube Studio. Start development with OpenJDK 17 and the unsigned build below. The first build and test setup need internet access to restore the pinned dependencies.

~~~powershell
Push-Location .\Source\Android
.\pack\Build.ps1 -Unsigned
.\check\library.ps1
.\check\check.ps1
Pop-Location
~~~

### Updating a phone that already has RipStream

The APK is already signed. You can install it, inspect the project, run tests and make unsigned builds without moving a key. **To update an existing installation in place with a future build**, keep the same private signing key. The archives exclude that key.

1. On the original PC, locate `work\android\pack\local\cutroom-debug.p12` relative to the original RipStream workspace.
2. Transfer just that file separately on encrypted storage. Before the first signed build on the new PC, place it at `Source\Android\pack\local\cutroom-debug.p12`. Create the `local` directory if needed. Keep the key out of chats, ZIPs, repositories and shared folders.
3. Check the signing certificate against the public fingerprint in the [Android README](Source/Android/README.md). Follow its versioning steps before installing any update.

A signed build without the original key generates a different test key. An APK with a different signature cannot upgrade the existing app. Uninstalling can erase settings and completed-batch history. This test certificate is unsuitable for a store release.

**Jellyfin.** The `Jellyfin` directory is the complete editable service. Keep it together when copying to a Docker host. From its directory run `py -3.12 -B -m unittest discover -s tests -v`. See the [server guide](Jellyfin/README.md) for Docker Compose v2, filesystem permissions, scheduling and the read-only media mount for Jellyfin. The included configuration has no subscriptions and leaves Watch Once cleanup off. Try one public upload in a separate test folder and review a dry run before considering deletion. Only completed files appear in the library. There is no in-player download button.

**Manual and artwork.** Rebuild the HTML with `py -3.12 .\Source\Manual\build.py`. Open the new file in that directory and choose **Print manual** to export a PDF. Editable promo artwork lives under `Promo\Editable` with fonts documented in `Promo\Copy.md`.

## Give a tester the release

Share the separate **RipStream Test Kit.zip** or recreate it from an unchanged handoff. The following command checks the original file hashes and exports only listed files under `Apps`. Choose a new output name each time.

~~~powershell
py -3.12 .\Verify.py --export-test-kit "..\RipStream Test Kit.zip"
~~~

The resulting kit has the supplied builds, browser folders, sample, setup notes and both manuals. Keep the full project for development. After changing the code, build and test the component and prepare a separate release with fresh checksums. The verifier recreates the supplied test kit and does not compile newer code.

## Preserve compatibility

The former Cutroom name remains in the Windows settings directory, `cutroom://` link protocol, batch journal and Android package ID. Renaming any of them requires a migration. Windows preferences, registry associations, Firefox sessions, saved files, Android history and Jellyfin state stay on their respective machines. The ZIP carries the software and defaults only. Before moving a live server, back up its configuration and state separately.

For source control, keep this original ZIP as the reference. The root ignore file keeps the supplied large binaries and local secrets out of new commits. A source-only checkout needs the matching `Apps` folder restored from the handoff for the tools and offline sample. Component license notices are included with the Windows tools and under `Source\Android\pack\notices`.

</details>

