# RipStream for Linux

RipStream converts recordings to MP3 audio or MP4 video on
**Ubuntu 24.04 LTS for x86-64**. It uses GTK 3, FFmpeg and Ubuntu's system
Python 3.12.

- The [public 0.1.0 preview](https://github.com/Reliant2099/RipStream/releases/tag/linux-0.1.0)
  converts local files. Its [matching source](https://github.com/Reliant2099/RipStream/tree/linux-0.1.0/Source/Linux) is tagged `linux-0.1.0`.
- The [0.1.1 development build](#build-and-test) adds **Public link**
  with a separate installation of yt-dlp. Installing yt-dlp alone leaves
  the controls in 0.1.0 unchanged.

## Install and try it

Download `RipStream-Linux-0.1.0-amd64.deb` from the
[Linux release](https://github.com/Reliant2099/RipStream/releases/tag/linux-0.1.0).
Open a terminal in the download folder. Run `sha256sum RipStream-Linux-0.1.0-amd64.deb`
and compare the result with the [published checksum](https://reliant2099.github.io/RipStream-Site/#checksums).
If it matches, install the package. APT may need internet access for missing dependencies.

```sh
sudo apt install ./RipStream-Linux-0.1.0-amd64.deb
ripstream
```

You can also launch **RipStream** from the applications menu.

1. Use **Choose file…** to select a recording you have permission to convert.
   Try the [five-second sample](../Manual/sample.mp4) for an offline check.
2. Choose **MP3** for audio or **MP4** for video. Check **Save as**.
   The suggested name adds `(converted)` beside the original. Use
   **Browse…** to change the name or folder.
3. Choose **Convert to MP3** or **Convert to MP4**, then **Open folder**
   and play the result.

MP3 exports require an audio track and use 192 kbps. MP4 exports require
a video track and use H.264 with AAC when audio is present. Choose a new
filename on a writable drive. The 0.1.0 preview requires hard links, such
as on ext4. The app refuses to overwrite an existing file.

## Save a public video in 0.1.1

1. Check that a current, trusted copy of `yt-dlp` is available on the
   desktop session’s PATH. The DEB lists it as optional. The local file
   converter works without it.
2. Choose **Public link** and paste the full HTTPS address of one video
   you own or have permission to save. Supported formats include YouTube
   watch pages, Shorts and youtu.be links, Instagram posts and Reels,
   Facebook watch pages and Reels, TikTok video pages, X status links and
   public Vimeo videos.
3. Choose **MP3** or **MP4**. Check the suggested filename and folder,
   or use **Browse…** to choose a new path. The default folder is Downloads
   if available, otherwise your home folder. Allow room for the downloaded
   recording and the converted file.
4. Select **Download MP3** or **Download MP4**. After the transfer, the
   progress bar shows conversion. Use **Cancel** to stop. The app removes
   temporary files after a normal cancellation or failed transfer.

If the download button stays disabled, paste the full HTTPS address of the individual
video. For a Facebook share link, open the Reel in a browser and copy the
address once it shows `facebook.com/reel/` followed by digits. For Instagram,
choose **Copy link** from the Reel’s menu. A chat address or the Reels feed
doesn’t identify a single video.

Pasting a link runs a local format check. The app contacts the provider
and media hosts only after you start the download. RipStream reconstructs
the video link without tracking parameters. The downloader runs signed out
with configuration files, plugins, browser cookies and disk cache disabled.
It receives the video URL as a command argument, which can appear in local
process listings. RipStream keeps no link history.

Signing in, playlists, live streams, browser handoff and automatic updates
are outside this Linux build. A recognized link may still be unavailable.
If the service requires sign-in, use **Local file** with an authorized
export. For an unsupported downloader option, update yt-dlp. For rate
limits, wait before retrying.

## Saving to removable drives

The public 0.1.0 preview needs a drive that supports hard links. The 0.1.1
source build checks the destination before encoding. If the filesystem
refuses hard links, 0.1.1 tries an atomic rename with `RENAME_NOREPLACE`.
This protects a file that another app creates during conversion. The output
appears at its chosen name only after encoding.

- If RipStream cannot save safely on the drive, use **Browse…** to export to
  your home folder first. Copy the finished recording to the drive.
- If a filename is taken, choose a new name. On a full or read-only
  drive, free space or choose a writable destination and try again.
- Cancelling the conversion removes the temporary output. The source file
  stays in place.

To uninstall the app, run `sudo apt remove ripstream`. Your exported
files stay in their chosen locations.

## Build and test

From the checkout root on Ubuntu 24.04 amd64, install the dependencies,
exercise the engine and GTK window in a virtual display, then build the
package as your normal user.

```sh
sudo apt install python3 python3-gi gir1.2-gtk-3.0 ffmpeg dpkg desktop-file-utils xvfb xauth
(cd Source/Linux && xvfb-run -a /usr/bin/python3 -B -m unittest discover -s tests -v)
bash Source/Linux/build.sh
dpkg-deb --info dist/RipStream-Linux-0.1.1-amd64.deb
dpkg-deb --contents dist/RipStream-Linux-0.1.1-amd64.deb
```

The native builder validates the desktop entry and uses `dpkg-deb`.
Both builders verify the installed file list, ownership, permissions and
contents before replacing the matching package in the output directory.
The 0.1.1 DEB contains CPython 3.12 bytecode for the converter, link parser
and GTK interface, plus the stylesheet, icons and launchers.
To run directly from the checkout, use
`/usr/bin/python3 -B Source/Linux/ripstream.py` in a desktop session.

### Offline packaging on a computer without Linux

Use CPython 3.12 with FFmpeg and ffprobe on PATH. From the checkout root
on Windows, run the following commands in PowerShell.

```powershell
$env:PYTHONHASHSEED = '0'
py -3.12 -B -m unittest discover -s Source/Linux/tests -v
py -3.12 -B Source/Linux/build_deb.py --portable --output dist/local/linux-test
tar.exe -tf dist/local/linux-test/RipStream-Linux-0.1.1-amd64.deb
```

To include the offline downloader checks, set `RIPSTREAM_TEST_YTDLP` to
the full path of a trusted yt-dlp executable before running the tests.
They use synthetic metadata and simulation mode. The engine checks also
process the bundled five-second sample with FFmpeg and verify the resulting
codecs. GTK checks require PyGObject and a Linux display or Xvfb.

The portable builder assembles a Debian binary package with the same
payload as the native builder. It skips native desktop validation and
installation. Verify the candidate on Ubuntu before distribution.

### Verify the packaged application offline

Use a trusted candidate built from reviewed source. The verifier runs
its compiled application code. Pass `--sha256` followed by an independently
verified digest to reject an unexpected package before loading its code.

On Ubuntu 24.04 amd64, run as a regular user with the build and test
dependencies above. This command extracts the DEB to a temporary directory
without installing it. It validates the package metadata, launcher syntax,
desktop entry, installed-file manifest and permissions. The packaged engine
and GTK window each process a synthetic two-second clip through **Local file**
and **Public link**. A simulated provider supplies the clip, so no yt-dlp
installation, account or network access is required.

```sh
deb=dist/RipStream-Linux-0.1.1-amd64.deb
xvfb-run -a /usr/bin/python3 -I -B Source/Linux/verify_package.py "$deb"
```

If that exact DEB is already installed on a disposable Ubuntu machine,
add `--installed`. This checks the registered version and file contents,
starts and stops a test instance of the installed launcher, then exercises
the installed modules with the same tests. Both modes use temporary profile
and output directories. Neither mode changes installed packages.

For a limited check on Windows, put FFmpeg and ffprobe on PATH and run
the following command. It verifies the archive and packaged engine using
Windows tar.exe. Native desktop integration and GTK remain Ubuntu checks.

```powershell
py -3.12 -I -B Source/Linux/verify_package.py dist/local/linux-test/RipStream-Linux-0.1.1-amd64.deb --engine-only
```

### Release checks

Preview builds use a placeholder maintainer address unless
`RIPSTREAM_MAINTAINER_EMAIL` is set. The address becomes visible in the
package. For a stable candidate, set it to a monitored project address
approved for distribution and run `bash Source/Linux/build.sh --stable`.
The builder rejects missing, malformed and reserved example addresses.
Verify the address can receive support requests. Report problems in
[RipStream issues](https://github.com/Reliant2099/RipStream/issues).
Use synthetic media and omit account details, local paths and private links
from reports on this public tracker.

Install the candidate on Ubuntu 24.04 and try both output formats on a
local drive and removable storage. Check cancellation, an existing filename
and the transition from the 0.1.0 preview. Confirm that a completed file
plays correctly and the original recording is unchanged. Try one authorized
public video from each supported service, including a network interruption.
Verify that switching back to **Local file** preserves its previous
selection. Uninstall and check that the exported files remain.
