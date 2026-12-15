# Working on RipStream

This repository contains source and checks for RipStream. Start with README.md, then read the README for the component in scope. Source/Packaging/README.md covers current verification. Verification/REPORT.md describes the original snapshot.

- Apps/ is local to a portable handoff. Source/Windows, Source/Browser, Source/Android, Source/Linux, Source/macOS and Source/Manual hold editable projects. Promo/Editable contains the SVG masters.
- On a fresh extraction of the original portable handoff, run `py -3.12 .\Verify.py` from this folder. SHA256SUMS.txt describes the original snapshot. Expect mismatches for edited files. Keep release updates separate from ordinary development builds.
- The Windows WPF build and Android build scripts run on Windows x64. Use a short path. The first Android dependency restore requires network access and OpenJDK 17. Use `-Unsigned` for verification. Keep the private Android signing key outside shared archives.
- Preserve `cutroom://`, the Firefox extension ID, `%LOCALAPPDATA%\Cutroom`, `.cutroom-batch-v1.tsv` and `app.cutroom.phone` when upgrading existing installations. Check both browser variants and the desktop URL parsers when links change.
- Keep the isolated temporary Firefox option. Windows sign-in requires explicit confirmation before using any browser profile. Android handles private uploads by importing user-selected exports. Keep transfers user-initiated. Use synthetic media and temporary folders for tests. Keep credentials, exports, download history and personal media local.
- Review the guide and promo copy when controls, capabilities, limitations or versions change. Source/Manual/build.py produces the standalone HTML.

## Quick checks

Run each command in the indicated folder. Full builds, device checks and optional dependency setup are in the local READMEs.

| Folder | Command |
| --- | --- |
| Source/Windows | `.\tests\test.ps1 -ToolsPath ..\..\Apps\Windows\tools` |
| Source/Browser | `node .\tests\links.cjs` |
| Source/Android | `.\pack\webp\Rebuild.ps1 -Install` once, then `.\pack\Build.ps1 -Unsigned` then `.\check\library.ps1` and `.\check\check.ps1` |
| Source/Linux | `python3 -B -m unittest discover -s tests -v` with FFmpeg and GTK installed |
| Source/Manual | `py -3.12 .\build.py` then `node .\qa.cjs` with Playwright installed |

