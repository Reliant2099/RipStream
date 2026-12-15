# Contributing to RipStream

Have a suggestion or a bug report? [Open an issue](https://github.com/Reliant2099/RipStream/issues/new) with the platform, version, steps to reproduce and what you expected. Use a sample recording and remove account names, private links, file paths and credentials. Reports and attachments are public.

## How contributions are licensed

You keep ownership of your work. By submitting code, you confirm that you have the right to share it under the terms of the component you are changing.

- **Windows, macOS, Linux and the browser extension** use the [RipStream Source-Available License](LICENSE). You can keep personal edits private. Shared versions must be free, include the matching source and notices, describe changes and carry the same terms. Selling the covered software or embedding it in a paid product is prohibited.
- **Android** is separate. The [Android 0.5.1 app](https://github.com/Reliant2099/RipStream/tree/android-0.5.1/Source/Android) uses [GPL v3 only](https://github.com/Reliant2099/RipStream/blob/android-0.5.1/Source/Android/LICENSE). Contributions to that app follow those terms, including the right to redistribute commercially.
- **Third-party code** keeps its own license. Identify the source and license of any new dependency in the pull request and retain its notices. Check compatibility before copying code between components.

## Try it on a Mac

On macOS 13 or later with Xcode 15 or newer, clone your fork and run these commands from its root.

```sh
cd Source/macOS
swift test
swift run RipStream
```

Open [sample.mp4](Source/Manual/sample.mp4), export an M4A or MP4 under a new name and play it in QuickTime. The [Mac guide](Source/macOS/README.md) covers the universal build for Intel and Apple silicon. The Mac preview works with local files only.

## Send a change

1. [Fork RipStream](https://github.com/Reliant2099/RipStream/fork), clone your fork and start a branch with `git switch -c my-change`.
2. Read the relevant guide below. Keep your change focused and use synthetic media or temporary folders for tests.
3. Check `git diff` before committing. Keep build output, exports, signing material, settings and download history out of Git.
4. Push your branch to your fork and [open a pull request](https://github.com/Reliant2099/RipStream/compare) against `Reliant2099/RipStream:master`. Explain what changed, what you tested and any device you could not test.

## Checks by platform

| Guide | Where to start |
| --- | --- |
| [Windows](Source/Windows/README.md) | Prepare the [four tools](Source/Windows/Components.txt), then run `.\tests\test.ps1 -ToolsPath ..\..\Apps\Windows\tools` from `Source/Windows`. |
| [Android](Source/Android/README.md) | Use JDK 17 on Windows x64. From `Source/Android` run `.\pack\Build.ps1 -Unsigned` followed by `.\check\library.ps1` and `.\check\check.ps1`. |
| [Browser](Source/Browser/README.md) | Run `node Source/Browser/tests/links.cjs` from the root. Check both browser variants and the Windows parsers for link changes. |
| [Linux](Source/Linux/README.md) | Run the GTK tests under Xvfb on Ubuntu 24.04. |
| [Manual](Source/Manual/README.md) | From `Source/Manual` run `py -3.12 .\build.py` and `node .\qa.cjs` with Playwright installed. |
