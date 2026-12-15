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
installation. The new builds open a fixed page ending in `#windows`,
`#android` or `#macos`. A feed entry cannot supply a destination URL.
Windows 1.6.1, Android 0.4's original APK and Mac 0.2.1 use the older
original release URL. Existing testers may need to open the product page
manually to install the first updated build.

## Check the catalog locally

[catalog.json](catalog.json) records three public assets and the version
metadata for the five device tabs. The Windows and Android entries retain
their existing feed versions for compatibility. They have source guides
only. The generator rejects package information for those tabs.
The apps consume the preview [versions.json](versions.json).
[stable.json](stable.json)
is an empty, offline staging record. No app uses it. Before activating a stable
channel, provide a separate approved stable download page, point stable builds
at its feed and page, and test both paths with separate caches. Never point a
stable client at the preview site.

Run these commands at the checkout root. For the second command, place
the original public Mac DMG and browser ZIP at the root and the
Linux package under `dist/packages`, or pass your own asset
directories. The optional `--site` path is a separate, reviewed checkout
of RipStream-Site. Use a new output directory for every run.

```powershell
py -3.12 -B Source/Packaging/catalog.py
py -3.12 -B Source/Packaging/catalog.py --assets . dist/packages --site dist/site --output dist/review-1
node Source/Packaging/site-qa.cjs dist/review-1/site dist/review-1/proof
```

The first command compares the checked-in feeds with the catalog. The second
checks the actual bytes and produces separate preview and stable folders with
download links, feeds and checksums. The optional site is a preview only.
The third uses Playwright and `RIPSTREAM_TEST_BROWSER` to test all five tabs,
their links, hashes, keyboard navigation and layout offline. It never opens
an asset link. No command edits the site checkout or publishes anything.

Windows and Android are currently source-only on GitHub. Older entries can
refer to test builds whose download links are now unavailable.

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
   checksum while signed out. A Windows or Android binary would also require
   a reviewed change to the source-only rules in the generator and website.
   Commit the approved catalog and preview data separately from source changes.
   Mirror **only the reviewed preview JSON file** to
   `versions.json` on `main` in `Reliant2099/RipStream-Updates`.
   Never mirror a branch, packages, download links or credentials.
   Verify the served data and use the manual check on a previous build.

The daily cache keeps startup checks infrequent. A manual check requests
fresh data, though GitHub may briefly serve an earlier version.
