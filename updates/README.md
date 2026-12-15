# Release checks

Each app reads at most 16 KiB from
`https://raw.githubusercontent.com/Reliant2099/RipStream-Updates/main/versions.json`.
This repository publishes only the version list to the update feed.
The separate [public product page](https://reliant2099.github.io/RipStream-Site/)
lists public downloads, checksums and source guides. See the
[tester release guide](../Source/Packaging/README.md) before sharing a build.
If a check fails, open the [downloads page](https://reliant2099.github.io/RipStream-Site/#downloads).
Windows builds with the optional verified GitHub CLI can also read
[`updates/versions.json`](versions.json) from the default branch as a fallback.

The app only offers an update when the build number for its platform increases.
It opens the device page or matching GitHub release when you choose to update.
Installation is manual. If an older Windows build keeps showing **Retry update check**,
install the [1.6.5 preview](https://github.com/Reliant2099/RipStream/releases/tag/windows-2026.12.15-r3) once.

The separate Windows shortcut reads the same public feed. It downloads only
the matching installer from the named GitHub release, including a published
preview. It verifies the SHA-256 digest and never runs the file.

The [release catalog](catalog.json) lists public packages, sizes and checksums. Run `py -3.12 -B Source/Packaging/catalog.py` to compare the catalog with the recorded feeds. The [Windows setup guide](../Source/Packaging/Windows-setup.md) covers public installer checks.

## Publishing a future version

1. Increase the platform's build number. Windows uses `ReleaseCheck.Build`,
   Android uses `versionCode` and Mac uses `CFBundleVersion`. Use positive
   integers up to 2147483647. Increase the corresponding display version.
2. Test a release build, upload the installer to a draft and verify its
   digest. Publish only after it has been cleared for public distribution.
   Leave unsigned Android verification packages and temporary Mac workflow
   artifacts out of the index.
3. Update just that platform in this directory's `versions.json`. The entry
   contains only `build`, `version` (two to four numeric parts) and `tag`.
   Use a platform prefix such as `windows-`, `android-` or `macos-` followed
   by a digit, then lowercase ASCII letters, digits, dots or hyphens. Use
   at most 63 characters after the prefix. Avoid double or trailing dots.
4. Commit the index. Mirror **only the reviewed JSON file** to
   `versions.json` on `main` in `Reliant2099/RipStream-Updates`.
   Never mirror a branch, packages, download links or credentials.
   Verify the served data and use the manual check on a previous build.

The daily cache keeps startup checks infrequent. A manual check requests
fresh data, though GitHub may briefly serve an earlier version.
