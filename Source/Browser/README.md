# Open in RipStream 1.1.1

The two Manifest V3 folders are editable, ready-to-load extensions for
RipStream 1.6 on Windows. There is no bundler or compilation step.
`Brave` also supports Chrome and Edge. `Firefox` has a separate manifest
for Firefox 140 and later. The icon PNGs are required at runtime.

## Install or update

The current [public download](https://reliant2099.github.io/RipStream-Site/#extension)
may be older than this development version. You can load either folder directly from this checkout.

1. Extract the ZIP to a folder you can keep. Install RipStream 1.6 or
   later for Windows separately. Open RipStream.exe, press F1 and enable
   browser links for your Windows account. This registers cutroom://.
2. For Brave, Chrome or Edge, open brave://extensions, chrome://extensions
   or edge://extensions respectively. Enable Developer mode. Choose
   Load unpacked and select the Brave folder containing manifest.json.
3. For Firefox 140 or newer, open about:debugging#/runtime/this-firefox,
   choose Load Temporary Add-on and select Firefox/manifest.json.
   Repeat after restarting Firefox. The extension is unsigned.
4. On a supported video page or YouTube playlist or channel, open
   the extension. Choose the video or playlist if both appear. Click
   Open in RipStream and confirm the browser prompt. Review the selection
   in Windows. If the app stays closed, use Copy link and paste it there.
   Save only media you have permission to use.

For a private playlist, **Watch Later** or **Liked videos**, choose
**Full playlist** if the popup also offers a video. In a Windows build with
**Sign in & preview**, sign in there with the account that can open the
playlist. Review the recordings before starting the download. A YouTube
Studio video or playlist editor link opens the corresponding YouTube link.

Privacy

Opening the popup reads the active tab's title and URL. Firefox declares
browsing activity for this handoff. Open in RipStream sends the chosen
URL and mode to the Windows app. Copy link writes the URL to the clipboard.
The extension does not transfer cookies or sign-in sessions.

Upgrades

Extract each new version separately. Remove the old unpacked or temporary
extension from the browser and load the new folder as above. If moving
the Windows app, disable browser links with F1 in the old copy first.
Enable them with F1 in the new copy. Only one copy handles links at a time.

## Check the source offline

Start PowerShell in the repository root. The core tests need only
Node.js. They were tested with Node 24.

~~~powershell
Set-Location -LiteralPath .\Source\Browser
node .\tests\links.cjs
~~~

This checks both manifests and icon sizes, compares the four shared
files, validates supported links and rejects malformed input. It sends no
requests and requires no npm packages, browser, sign-in or Windows
registration. The [Windows tests](../Windows/README.md) cover how
the desktop app handles those arguments.

After the tests pass, run `py -3.12 .\package.py` from `Source\Browser`.
It writes a versioned ZIP at the repository root using the two runtime
folders and these installation instructions. It refuses to overwrite a ZIP.
Use `--output PATH --submissions` to also build unsigned Chromium and Firefox
archives with manifest.json at the root. No store receives these files automatically.
Review [packaging and privacy requirements](../Packaging/README.md) before submission.

## Edit and load the extension

1. Change links.js for URL selection and normalization. Change popup.html,
   popup.css and popup.js for the visible popup. Keep these four files in
   sync between Brave and Firefox. Their manifests differ by design.
2. Test your changes using the offline command above. For a manual check,
   follow [the setup guide](#install-or-update) and select the
   folder under `Source\Browser` you edited. Reload the unpacked extension
   after edits. Firefox loads this unsigned extension temporarily.
3. To connect a local desktop build, launch the intended RipStream.exe and
   use **F1** to enable browser links. Disable browser links in the
   previous copy first if switching locations. The popup also has a
   **Copy link** fallback. No browser connection is needed for the tests.

Active-tab access reads the selected tab when the user opens the popup.
Only the chosen URL and video or batch mode go to the desktop app when
the user clicks **Open in RipStream**. Keep the `cutroom://` protocol,
the Firefox ID and shared JavaScript API stable for compatibility.
No browser profiles or cookies belong in this project.

## Optional developer checks

The pinned developer packages are listed in package.json. Install them
once with `npm install` from this folder if they are unavailable. This
installation requires network access or a populated package cache. Use
`npm.cmd` if PowerShell blocks the npm wrapper. The tests themselves run
on local pages with isolated browser sessions.

- `node .\tests\popup.cjs` uses Playwright with a local Chromium browser
  and simulated Chrome and Firefox APIs. It checks the choices, copy
  fallback and protocol link for both popup variants. Set the environment
  variable `RIPSTREAM_TEST_BROWSER` to an installed Chrome or Chromium
  executable if a Playwright Chromium installation is unavailable.
  The screenshots go to `obj\popup`.
- On Windows, set `RIPSTREAM_TEST_BRAVE` to the full path to brave.exe
  and run `node .\tests\brave-load.cjs`. This loads the unpacked Brave
  extension in an isolated headless instance, reads its manifest and
  verifies the unsupported-tab state. The temporary profile is removed
  after the test.
- For Windows 1.6.5, keep `RIPSTREAM_TEST_BRAVE` set. Use the
  [Windows build prerequisites](../Windows/README.md) and a verified
  [Windows candidate](../Packaging/README.md). From this folder run
  `node .\tests\windows-handoff.cjs PATH_TO_RIPSTREAM_EXE TRUSTED_SHA256`.
  Supply the full executable path and its digest from the verified
  candidate’s `CONTENTS.sha256`. The test checks the EXE, then uses a
  temporary copy, private preferences and an empty tools folder.

  Brave loads the unpacked extension in a disposable offline profile.
  The popup queries the active tab. The test supplies a synthetic title
  and URL with a video, playlist and tracking fields. It reads both
  generated links and passes each unchanged to the Windows parser and
  offscreen WPF window. Both must wait for review. The parser must reject
  an extra action parameter. The test skips the toolbar permission grant,
  browser confirmation and Windows protocol launch. It leaves browser
  registration untouched and removes the temporary profile and app copy.
- `node .\tests\build.cjs` is an optional synchronization tool. It
  **overwrites the four shared Firefox files** with the Brave versions
  and regenerates both icon sets from the embedded SVG using Sharp.
  Review Firefox edits first. Run the link tests again after this step.

Keep `node_modules` and `obj` out of source handoffs. No developer
dependencies are needed to use the extensions.
