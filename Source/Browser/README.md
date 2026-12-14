# Open in RipStream 1.1.0

The two Manifest V3 folders are editable, ready-to-load extensions for
RipStream 1.6 on Windows. There is no bundler or compilation step.
`Brave` also supports Chrome and Edge. `Firefox` has a separate manifest
for Firefox 140 and later. The icon PNGs are required at runtime.
`Apps\Browser` holds the supplied copies. Work in `Source\Browser`
to avoid changing the original release.

## Check the source offline

Start PowerShell in the extracted handoff root. The core tests need only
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

## Edit and load the extension

1. Change links.js for URL selection and normalization. Change popup.html,
   popup.css and popup.js for the visible popup. Keep these four files in
   sync between Brave and Firefox. Their manifests differ by design.
2. Test your changes using the offline command above. For a manual check,
   follow [the setup guide](../../Apps/Browser/Setup.txt) and select the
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
- `node .\tests\build.cjs` is an optional synchronization tool. It
  **overwrites the four shared Firefox files** with the Brave versions
  and regenerates both icon sets from the embedded SVG using Sharp.
  Review Firefox edits first. Run the link tests again after this step.

Keep `node_modules` and `obj` out of source handoffs. No developer
dependencies are needed to use the extensions.
