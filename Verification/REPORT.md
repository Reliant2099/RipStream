# Original RipStream handoff checks · 14 December 2026

> **Historical record.** These results cover the first [portable handoff](../HANDOFF.md) on Windows x64. For later builds, follow the [current verification instructions](../Source/Packaging/README.md).
>
> [Current README](../README.md) · [User manual](https://reliant2099.github.io/RipStream-Site/manual.html) · [Official downloads](https://reliant2099.github.io/RipStream-Site/)

| Area | Checks completed | Remaining check |
| --- | --- | --- |
| Windows 1.6.0 | Built the portable WPF sources. Passed 749 offline core checks, 55 queue interface checks and 383 browser handoff checks. Covered synthetic media, repeat batches, dark rows, pasting and protocol inputs. | Confirm on the destination PC and with a permitted live link. Site availability can change. |
| Extension 1.1.0 | Both manifests, icons, 35 accepted and 28 rejected link cases. Both popup variants exercised with simulated browser APIs. The unpacked Brave copy loaded in an isolated browser. | Reload in your actual browser and confirm F1 registration on the destination PC. Firefox was simulated. |
| Android 0.3 | All 44 application payload entries in an unsigned rebuild matched the supplied APK. Eight Android 15 Robolectric tests passed. Used the existing verified dependency cache. | Fresh dependency restore, actual ARM64 installation and native media conversion. Some 16 KB page devices may be incompatible. |
| Manual | All 13 chapters checked on five viewport sizes in offline Chrome. PDF inspected for pagination, title and local path leakage. | Confirm printer margins when using a different paper size. |
| Promo | Checked the announcement and social layouts, PNG dimensions, transparency and embedded artwork. Editable SVGs and text are included. | Review the copy for the audience before sharing. |

## Manual test details

The browser integration was unavailable in this session, so the checks used Playwright with isolated headless Chrome. The original handoff includes screenshots of the manual at desktop and phone widths and the queue chapter. No physical phone was used.

- Checked 1440 × 940, 1024 × 768, 820 × 1024, 390 × 844 and 320 × 720. Confirmed the title, one active chapter at a time, working internal links, image decoding and no horizontal overflow.
- Opened the sample lesson, enlarged a screenshot, closed it with Escape, selected a search result by keyboard, tested no results and opened the matching troubleshooting answer. Switched to the light theme and back.
- Compared the downloaded sample to its source. Checked offline navigation with no external network requests or console errors. The A4 PDF contains 13 pages.
- Repeat the checks with [the manual project](../Source/Manual/README.md). For the applications, see the commands in [AGENTS.md](../AGENTS.md) and the component READMEs.

## Checks planned for the original ZIP

1. Verify the snapshot with `py -3.12 .\Verify.py` at the project root. This detects differences from the manifest bundled with that archive. Keep an original ZIP separately.
2. Use the sample in Apps/Windows to make an MP3 and a trimmed MP4. Enable browser links in the intended copy, then send a link and confirm it waits for review.
3. On a compatible Android phone, check a short public recording and the Downloads/RipStream folder. Try a small test export before a large owner archive.

For feedback, record the version, steps, result and exact error. Remove private URLs and account details from screenshots.
