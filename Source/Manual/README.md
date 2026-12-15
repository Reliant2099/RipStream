# Building the RipStream user manual

[Read the 14-chapter manual](https://reliant2099.github.io/RipStream-Site/manual.html) · [Download the PDF](https://reliant2099.github.io/RipStream-Site/RipStream-User-Manual.pdf) · [Troubleshoot a link](https://reliant2099.github.io/RipStream-Site/manual.html#links)

Open PowerShell in this directory. Python 3.10+ is sufficient. There are no Python packages to install.

~~~powershell
py -3.12 .\build.py
~~~

Open the resulting **RipStream User Manual.html** in a modern browser. It includes the stylesheet, JavaScript, screenshots, logo and practice clip. Move that one file to share it. To build to another path, use `py -3.12 .\build.py "Preview.html"`.

## Bundling the offline guides

Windows 1.6.6 installs **RipStream user manual** and **RipStream user manual (PDF)** in Start. In Android 0.5.3, open **About RipStream → User manual**. Use **Save PDF** to copy the bundled PDF to a destination you choose.

For a coordinated release, run the checks below once. Keep the resulting `RipStream User Manual.html` and `proof.pdf` together. Use the same folder for [Windows public setup](../Packaging/Windows-setup.md) with `--manual` and [Android packaging](../Android/pack/README.md) with `-ManualDir`. Compare both files in the finished packages to the pair going on the website. Printing a new PDF can change its timestamp and checksum.

## Editing

- `chapters.html` contains the chapters. Keep each header in the order group, anchor ID, icon, navigation label, page title, introduction and search keywords. If adding a chapter, update the contents and expected chapter count in the tests.
- `layout.html` provides the page structure. `style.css` controls themes, responsive layout and print settings. `controls.js` handles navigation, keyboard search, the image viewer and printing.
- `build.py` replaces icon and image markers, creates the waveform and embeds assets. Desktop images live under `shots`. The phone examples in `android` come from the simulated app tests. `popup.png` shows the browser extension.
- `sample.mp4` is a generated five-second clip with a quiet tone. The Windows installer includes it in the Samples folder. Use fictional sample filenames and keep personal data out of screenshots.

## PDF and browser checks

Choose **Print manual** and save all pages to PDF. Use A4, 100% scale, background graphics enabled and browser headers and footers off. Review pagination after changes. The supplied version has one chapter per page.

To keep QA output separate, use `node qa.cjs path-to-manual.html path-to-new-output-folder`. The default output folder is this project.

For the automated checks, use Node.js 24 with Playwright and an installed Chrome executable. The initial npm install requires internet or a local package cache. Run from this directory.

~~~powershell
npm.cmd install --no-save --package-lock=false playwright@1.62.1
node .\qa.cjs
~~~

The script uses Chrome under Program Files. Set `RIPSTREAM_CHROME` to the executable path if needed. It opens the generated local file in isolated offline contexts, checks navigation, search and images at five sizes, verifies the embedded sample and regenerates preview PNGs and `proof.pdf` in this directory. It also checks that each chapter fits one A4 page.

## Refresh the website and artwork

1. Check each device against the [public catalog](../../updates/catalog.json). Label development-only controls separately. Keep the [FAQ](https://reliant2099.github.io/RipStream-Site/#faq) and manual consistent about video backups, sign-in and local file support.
2. After running both commands above, inspect the printed pages. Copy the generated HTML to `manual.html` and the PDF to `RipStream-User-Manual.pdf` in the separate RipStream-Site checkout. Keep previously released installers and archives intact.
3. For screenshot changes, copy `shots/desktop.png`, `android/startup.png` and `popup.png` to the site as `windows.png`, `android.png` and `popup.png`. Review the screenshots at phone and desktop sizes.
4. From the source repository root, run `node Source/Packaging/render-brand.cjs dist/site dist/local/brand.png` with the site checkout at `dist/site` and the output directory present. The renderer uses Playwright, Chrome, the site's logo, wave and current screenshots. Check the 1280 × 640 preview before copying it to both `.github/ripstream.png` and the site's `ripstream.png`.
5. Run the [site checks](../../updates/README.md#check-the-catalog-locally) and review the generated preview. Refresh cache versions on changed site assets. Check the live guide and PDF after publishing.

