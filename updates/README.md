# Release checks

Each app reads at most 16 KiB from
`https://raw.githubusercontent.com/Reliant2099/RipStream-Updates/main/versions.json`.
This repository publishes only the version list to the update feed.
The separate [public product page](https://reliant2099.github.io/RipStream-Site/)
lists public downloads, checksums and source guides. See the
[tester release guide](../Source/Packaging/README.md) before sharing a build.
If the endpoint is unavailable, mobile
and Mac users can open GitHub Releases in their browser. Windows can
also use the pinned GitHub CLI with an existing sign-in to read
[`updates/versions.json`](versions.json) from this project.

Only a newer build for the running platform shows **Update**. A missing
or null platform means no installer is available. Malformed entries and
network errors produce a retry option. No check starts a download or
installation. The apps construct release links on
`https://github.com/Reliant2099/RipStream/releases/tag/` themselves.

Windows and Android are currently source-only on GitHub. Older entries can
refer to test builds whose download links are now unavailable.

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
