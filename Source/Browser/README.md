# Open in RipStream 1.1.1

Send a video, channel or playlist from a desktop browser to
[RipStream for Windows](../Windows/README.md#browser-links). Review the
link in RipStream, then choose what to save. On Android, use the
[Share menu or Paste](../Android/README.md#sharing-a-video-on-android).

## Install or update

Get the [extension ZIP](https://reliant2099.github.io/RipStream-Site/#extension)
and check its SHA-256 before extracting it. If you have a source checkout,
the `Brave` and `Firefox` folders here are ready to load directly.

1. Install RipStream 1.6 or later for Windows separately. Open RipStream,
   press F1 and choose Enable browser links. This registers cutroom://
   for your Windows account.
2. Extract the extension ZIP to a folder you can keep. For an update,
   extract to a new folder and remove the old extension in your browser.
3. Load the version for your browser.

   - Brave, Chrome or Edge. Open brave://extensions, chrome://extensions
     or edge://extensions in the matching browser. Enable Developer mode.
     Choose Load unpacked and select the Brave folder containing manifest.json.
   - Firefox 140 or later. Open about:debugging#/runtime/this-firefox,
     choose Load Temporary Add-on and select Firefox/manifest.json.
     Repeat after restarting Firefox. The extension is unsigned.

4. Open a video on YouTube, Facebook, Instagram, TikTok, X or Vimeo and
   click the extension icon. On a YouTube video in a playlist, choose
   This video or Full playlist. Check the address in the popup.
5. Click Open in RipStream and confirm the browser prompt. For one video,
   choose the format and folder, then Download MP4 or Download MP3. For a
   list, choose Preview, check the titles and start the download. Save
   only recordings you own or have permission to use.

The extension also recognizes YouTube channels and playlists, Vimeo
channels and showcases, and TikTok profiles and collections. For Watch
Later, Liked videos or a private playlist, choose Sign in & preview in
RipStream and confirm which browser profile to use.

If the app stays closed, choose Copy link in the popup. If the address
is highlighted instead, press Ctrl+C. In RipStream, paste the link under
From link or Channels & playlists. If the wrong copy opens, close it and
press F1 in the copy you want. Choose Switch browser links and check both
paths before confirming.

Opening the popup reads the active tab’s title and URL. Only the chosen
link and mode go to the Windows app. The extension sends no browser
cookies or sign-in sessions. Copy link puts the address on the clipboard.

## Troubleshooting

- **Open a video, channel or playlist** means the popup could not identify
  the current page. Open the individual video instead of the feed or chat,
  then reopen the popup. For a Reel, you can also copy its direct link
  and paste it into **From link** in RipStream.
- **RipStream is already open.** If a transfer is in progress, finish it
  first. Look for **Open browser link →** in the Windows title bar to
  review the incoming link.
- **A private list looks empty.** Check the account or YouTube channel in
  the browser profile you select in [RipStream’s sign-in dialog](../Windows/README.md#one-time-sign-in).
  Opening a link from a signed-in tab gives no account access to RipStream.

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

Both folders use Manifest V3. Keep the icon PNGs with the runtime files.
There is no bundler or compilation step.

1. Change links.js for URL selection and normalization. Change popup.html,
   popup.css and popup.js for the visible popup. Keep these four files in
   sync between Brave and Firefox. Their manifests differ by design.
2. Test your changes using the offline command above. For a manual check,
   follow [the setup guide](#install-or-update) and select the
   folder under `Source\Browser` you edited. Reload the unpacked extension
   after edits. Firefox loads this unsigned extension temporarily.
3. To connect a local desktop build, launch the intended RipStream.exe and
   use **F1** to enable or switch browser links. Close the previous copy
   before switching. The offline link tests need no browser registration.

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
- For Windows 1.6.6, keep `RIPSTREAM_TEST_BRAVE` set. Use the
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
