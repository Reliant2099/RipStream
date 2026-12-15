# Release checks

Each app reads at most 16 KiB from
`https://raw.githubusercontent.com/Reliant2099/RipStream-Updates/main/versions.json`.
The public feed is maintained separately from this source repository.
The separate [public product page](https://reliant2099.github.io/RipStream-Site/)
lists public downloads, checksums and source guides. See the
[packaging guide](../Source/Packaging/README.md) before sharing a build.
If the endpoint is unavailable, users can open their device tab
on the product page. Windows can
also use the pinned GitHub CLI with an existing sign-in to read
[`updates/versions.json`](versions.json) from this project.

Only a newer build for the running platform shows **Update**. A missing
or null platform means no installer is available. Malformed entries and
network errors produce a retry option. No check starts a download or
installation. Windows 1.6.6 and Android 0.5.3 open the product page at
`#windows` and `#android`. Mac 0.2.1 and the older Android 0.4 build open
the matching GitHub release. Mac 0.2.2 development builds use `#macos`.
Open the product page directly if an older version cannot check for updates.

The separate Windows shortcut uses the same public feed to find the matching
installer. It verifies the file size and SHA-256 from the release without
running the installer. The [Windows guide](../Source/Windows/README.md#windows-availability-and-updates)
also covers checking without downloading.

## Check the catalog locally

[catalog.json](catalog.json) records metadata for the five device tabs.
A public download needs a matching filename, byte count and SHA-256.
For a Windows or Android tab without a public package, omit all three
fields and use the source guide. Keep the last feed version until a
verified download is available. A partial record fails verification.

Windows 1.6.6 uses the [online setup wizard](../Source/Packaging/Windows-setup.md).
Only the EXE from the verified public output belongs in the catalog.
The local setup EXE has the same filename and a different hash. The
public installer gets the media tools directly from GitHub on confirmation.
Android 0.5.3 uses the signed ARM64 APK and provides matching source archives beside the download. The 1.1.1 browser extension has a separate ZIP.
The apps consume the preview [versions.json](versions.json).
[stable.json](stable.json)
is an empty, offline staging record. No app uses it. Before activating a stable
channel, provide a separate approved stable download page, point stable builds
at its feed and page, and test both paths with separate caches. Never point a
stable client at the preview site.

Run these commands at the checkout root. For the second command, place
exactly one copy of each public package in `dist/review-assets` or supply
the directories containing those files after `--assets`. Never include
the private setup folder. The optional `--site` path is a separate, reviewed checkout
of RipStream-Site. Use a new output directory for every run.

```powershell
py -3.12 -B Source/Packaging/catalog.py
py -3.12 -B Source/Packaging/catalog.py --assets dist/review-assets --site dist/site --output dist/review-1
node Source/Packaging/site-qa.cjs dist/review-1/site dist/review-1/proof
```

The first command compares the checked-in feeds with the catalog. The second
checks the actual bytes and produces separate preview and stable folders with
download links, feeds and checksums. The optional site is a preview only.
The third uses Playwright and `RIPSTREAM_TEST_BROWSER` to test all five tabs,
their links, hashes, screenshots, FAQs, keyboard navigation and layout offline.
It checks the [HTML and PDF manuals](../Source/Manual/README.md#refresh-the-website-and-artwork)
in the site preview. It never opens a remote download. No command edits the
site checkout or publishes anything.

The website template and catalog must agree about which tabs offer files.
For a new package, replace the tab's guide with the file metadata,
format, platform requirements and current installation steps. The generator
rejects stale source links and mismatched format labels.

## Publishing a future version

1. Increase the platform's build number. Windows uses `ReleaseCheck.Build`,
   Android uses `versionCode` and Mac uses `CFBundleVersion`. Use positive
   integers up to 2147483647. Increase the corresponding display version.
2. Test the exact package and check the distribution review, permissions and recovery
   plan. Leave local verification packages, unsigned APKs and temporary workflow
   artifacts out of the catalog. Prepare a new preview entry for just that platform.
3. Generate the files above. Review the platform entry produced for `versions.json`.
   It contains only `build`, `version` (two to four numeric parts) and `tag`.
   Use a platform prefix such as `windows-`, `android-` or `macos-` followed
   by a digit, then lowercase ASCII letters, digits, dots or hyphens. Use
   at most 63 characters after the prefix. Avoid double or trailing dots.
4. Only after release approval, verify each intended public download and
   checksum while signed out. Check the exact download button and the
   matching hash on each affected device tab before announcing the update.
   Commit the approved catalog and preview data separately from source changes.
   Mirror **only the reviewed preview JSON file** to
   `versions.json` on `main` in `Reliant2099/RipStream-Updates`.
   Never mirror a branch, packages, download links or credentials.
   Verify the served data and use the manual check on a previous build.

The daily cache keeps startup checks infrequent. A manual check requests
fresh data, though GitHub may briefly serve an earlier version.
