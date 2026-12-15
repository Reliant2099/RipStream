# Packaging RipStream

## Windows builds

Run `py -3.12 -B Source/Packaging/verify_local.py --windows --player --browser-qa` from the checkout root. Use the [Windows prerequisites](../Windows/README.md), cached WebView2 SDK, Node 24, Playwright and the [browser test settings](../Browser/README.md#optional-developer-checks). The checks build the app and a manual, verify tool hashes and test the extracted ZIP with temporary preferences and a synthetic clip. Only the conversion clip ships in `Samples`. Existing files in that folder survive an upgrade.

Follow the [Windows setup guide](Windows-setup.md) to build the public installer. Keep the bundled test ZIP local. Commit the [catalog](../../updates/catalog.json) and version list separately once the installer passes verification.

## Build packages

- [Windows](../Windows/README.md), [Mac](../macOS/README.md) and [Android](../Android/README.md) have separate build and signing instructions. Keep all signing material outside the repository and release archives. Use a fresh install for the ARM64 0.4 Android beta.
- The browser archive is a separate Windows companion. Run `node Source/Browser/tests/links.cjs` and `py -3.12 Source/Browser/package.py` from the checkout root. The script refuses to replace an existing archive. See the [browser guide](../Browser/README.md) for popup checks.
- Run the [Linux and Docker test builds](https://github.com/Reliant2099/RipStream/actions/workflows/linux.yml) workflow on a reviewed revision. Choose desktop, docker or both. The [desktop build](../Linux/README.md) uses Ubuntu 24.04 amd64. The Docker ZIP uses CPython 3.13 to match the worker image. The workflow tests the extracted Compose project with an empty configuration and never starts polling. Fetch the selected artifacts within three days.
- Linux and Docker ship compiled Python bytecode. Bytecode can be reverse engineered. Extension scripts, Docker build instructions and the local subscription editor are necessarily visible to recipients. Inspect each archive before sharing it.

## Public releases and private testing

1. [RipStream releases](https://github.com/Reliant2099/RipStream/releases) are public when published. Use the verified public installer for Windows. Keep local test builds private. Never upload signing keys, account data, media exports, server state or credentials. Workflow logs and build artifacts can also be visible to others.
2. For a public preview, check the version, file list and SHA-256 before publishing. Verify the downloaded file while signed out. Only announce available builds in the [update feed](../../updates/README.md).
3. Update the [product page](https://github.com/Reliant2099/RipStream-Site) separately. Set the release tag, filename, hash and instructions for each public download. Use a build guide for source-only platforms. Check device links, keyboard navigation, mobile layout and checksum copying.
4. Keep the separate tester repository private. Check that anonymous requests for private and draft assets fail. For normal collaboration, use forks and pull requests in this project.

## First preview

[Linux and Docker build log](https://github.com/Reliant2099/RipStream/actions/runs/49451037576) · [Product page](https://reliant2099.github.io/RipStream-Site/)

The Ubuntu runner passed 13 tests, installed the DEB, launched the desktop entry's command under Xvfb and converted a sample using the installed engine. The worker passed 30 tests, built on Linux amd64 and validated zero subscriptions. A physical Linux desktop, a live Jellyfin scan, subscription downloads and ARM Docker builds still need trials.
