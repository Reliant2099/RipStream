# Building the RipStream user manual

Open PowerShell in this directory. Python 3.10+ is sufficient. There are no Python packages to install.

~~~powershell
py -3.12 .\build.py
~~~

Open the resulting **RipStream User Manual.html** in any modern browser. It includes the stylesheet, JavaScript, screenshots, logo and practice clip. Move that one file to share it. The matching release copy is under `Apps`. A second path argument is optional, for example `py -3.12 .\build.py "Preview.html"`.

## Editing

- `chapters.html` contains the chapters. Keep each header in the order group, anchor ID, icon, navigation label, page title, introduction and search keywords. If adding a chapter, update the contents and expected chapter count in the tests.
- `layout.html` provides the page structure. `style.css` controls themes, responsive layout and print settings. `controls.js` handles navigation, keyboard search, the image viewer and printing.
- `build.py` replaces icon and image markers, creates the waveform and embeds assets. Desktop images live under `shots`. The phone examples in `android` come from the simulated app tests. `popup.png` shows the browser extension.
- `sample.mp4` is a generated five-second clip with a quiet tone. It also ships in Apps/Windows. Use fictional sample filenames in documentation and keep personal data out of screenshots.

## PDF and browser checks

Choose **Print manual** and save all pages to PDF. Use A4, 100% scale, background graphics enabled and browser headers and footers off. Review pagination after changes. The supplied version has one chapter per page.

To keep QA output separate, use `node qa.cjs path-to-manual.html path-to-new-output-folder`. The default output folder is this project.

For the automated checks, use Node.js 24 with Playwright and an installed Chrome executable. The initial npm install requires internet or a local package cache. Run from this directory.

~~~powershell
npm.cmd install --no-save --package-lock=false playwright@1.62.1
node .\qa.cjs
~~~

The script uses Chrome under Program Files. Set `RIPSTREAM_CHROME` to the executable path if needed. It opens the generated local file in isolated offline contexts, checks navigation, search and images at five sizes, verifies the embedded sample, and regenerates preview PNGs and `proof.pdf` in this directory. To check a release directly, use `node .\qa.cjs "..\..\Apps\RipStream User Manual.html"`. Review the new output before replacing either release copy.

