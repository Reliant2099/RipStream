# Private tester builds

## Build packages

- [Windows](../Windows/README.md), [Mac](../macOS/README.md) and [Android](../Android/README.md) have separate build and signing instructions. Keep all signing material outside the repository and release archives. Use a fresh install for the ARM64 0.4 Android beta.
- The browser archive is a separate Windows companion. Run `node Source/Browser/tests/links.cjs` and `py -3.12 Source/Browser/package.py` from the checkout root. The script refuses to replace an existing archive. See the [browser guide](../Browser/README.md) for popup checks.
- Run the private [Linux and Docker test builds](https://github.com/Reliant2099/RipStream/actions/workflows/linux.yml) workflow on a reviewed revision. Choose desktop, docker or both. The [desktop build](../Linux/README.md) uses Ubuntu 24.04 amd64. The Docker ZIP uses CPython 3.13 to match the worker image. The workflow tests the extracted Compose project with an empty configuration and never starts polling. Fetch the selected artifacts within three days.
- Linux and Docker ship compiled Python bytecode. Bytecode can be reverse engineered. Extension scripts, Docker build instructions and the local subscription editor are necessarily visible to recipients. Inspect each archive before sharing it.

## Publish to invited testers

1. Publish the reviewed packages in [private RipStream releases](https://github.com/Reliant2099/RipStream/releases). Compare each uploaded SHA-256 with its local file. Preserve the Windows default download. See the [update index](../../updates/README.md) for version announcements.
2. Use [RipStream-Testers](https://github.com/Reliant2099/RipStream-Testers) for friends. Check that it is still private. Keep its Git tree limited to instructions. Publish copies of selected packages on a new release tag with a separate download link per platform. Compare the uploaded digests again. Never copy source history, local settings, credentials, signing keys, export data or a live worker configuration.
3. Update the tester guide and the [product page repository](https://github.com/Reliant2099/RipStream-Site) independently. The public site has its own Git history. Only publish reviewed website files, sanitized images and release metadata. In `site.js`, update the tag, filenames, hashes and setup text together. For a partial rollout, keep links for unchanged platforms on their original tags. Test every tab, keyboard navigation and mobile sizing. Confirm the public site displays the right hashes and anonymous requests for the packages return 404.
4. Use [tester access settings](https://github.com/Reliant2099/RipStream-Testers/settings/access) for trusted friends. Collaborators on a personal repository also get write access. Keep the source and page repositories separate from tester permissions. Ask testers to compare the digest from the public site before installing. GitHub Actions is disabled in the download repository.

## First preview

[Linux and Docker build log](https://github.com/Reliant2099/RipStream/actions/runs/49451037576) · [Tester release](https://github.com/Reliant2099/RipStream-Testers/releases/tag/preview-1) · [Product page](https://reliant2099.github.io/RipStream-Site/)

The Ubuntu runner passed 13 tests, installed the DEB, launched the desktop entry's command under Xvfb and converted a sample using the installed engine. The worker passed 30 tests, built on Linux amd64 and validated zero subscriptions. A physical Linux desktop, a live Jellyfin scan, subscription downloads and ARM Docker builds still need trials.
