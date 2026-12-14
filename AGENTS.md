# Working on RipStream

This folder is a portable release and source snapshot. Start with README.md, then read the README for the component in scope. Verification/REPORT.md records the last checks and what still needs live testing.

- Apps/ holds the ready-to-use release and its tools. Source/Windows, Source/Browser, Source/Android and Source/Manual hold editable projects. Jellyfin/ is both source and deployment configuration. Promo/Editable contains the SVG masters.
- On a fresh extraction, run `py -3.12 .\Verify.py` from this folder. SHA256SUMS.txt describes the original snapshot. Expect mismatches for edited files. Keep release updates separate from ordinary development builds.
- The Windows WPF build and Android build scripts run on Windows x64. Use a short path. The first Android dependency restore requires network access and OpenJDK 17. Use `-Unsigned` for verification. Keep the private Android signing key outside shared archives.
- Preserve `cutroom://`, the Firefox extension ID, `%LOCALAPPDATA%\Cutroom`, `.cutroom-batch-v1.tsv` and `app.cutroom.phone` when upgrading existing installations. Check both browser variants and the desktop URL parsers when links change.
- Windows sign-in uses a temporary Firefox profile and explicit confirmation. Android handles private uploads by importing user-selected exports. The server subscribes to public channels and ships with cleanup off. Use synthetic media and temporary folders for tests. Keep credentials, exports, download history, server state and personal media local.
- Review the guide and promo copy when controls, capabilities, limitations or versions change. Source/Manual/build.py produces the standalone HTML.

## Quick checks

Run each command in the indicated folder. Full builds, device checks and optional dependency setup are in the local READMEs.

| Folder | Command |
| --- | --- |
| Source/Windows | `.\tests\test.ps1 -ToolsPath ..\..\Apps\Windows\tools` |
| Source/Browser | `node .\tests\links.cjs` |
| Source/Android | `.\pack\Build.ps1 -Unsigned` then `.\check\library.ps1` and `.\check\check.ps1` |
| Jellyfin | `py -3.12 -B -m unittest discover -s tests -v` |
| Source/Manual | `py -3.12 .\build.py` then `node .\qa.cjs` with Playwright installed |

