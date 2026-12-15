# RipStream 0.1.0 for Linux

This preview converts local recordings to MP3 audio
or MP4 video on **Ubuntu 24.04 LTS for x86-64**. It uses GTK 3, FFmpeg and
Ubuntu's system Python 3.12. Browser links, online downloads, playlist
downloads and automatic updates are outside this build.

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
filename on a writable drive. RipStream keeps existing files intact.

## Saving to removable drives

RipStream uses a hard link to give the completed file its final name.
Choose a drive that supports hard links, such as one formatted with ext4.

- If a USB drive cannot save the file, use **Browse…** to export to your
  home folder first. Copy the finished recording to the drive.
- If a filename is taken, choose a new one. On a full or read-only drive,
  free space or choose a writable destination.
- **Cancel** stops the conversion and removes the temporary output. The
  source file stays in place.

To uninstall the app, run `sudo apt remove ripstream`. Your exported
files stay in their chosen locations.

## Build and test

Use the [0.1.0 source](https://github.com/Reliant2099/RipStream/tree/linux-0.1.0/Source/Linux) or this checkout.
From the repository root on Ubuntu 24.04 amd64, install the dependencies,
exercise the engine and GTK window in a virtual display, then build the
package as your normal user.

```sh
sudo apt install python3 python3-gi gir1.2-gtk-3.0 ffmpeg dpkg desktop-file-utils xvfb xauth
(cd Source/Linux && xvfb-run -a /usr/bin/python3 -B -m unittest discover -s tests -v)
bash Source/Linux/build.sh
dpkg-deb --info dist/RipStream-Linux-0.1.0-amd64.deb
dpkg-deb --contents dist/RipStream-Linux-0.1.0-amd64.deb
```

The builder validates the desktop entry and replaces the matching
package in `dist/` after a successful build. It includes compiled CPython
3.12 bytecode for the two modules, the stylesheet, icons and launchers.
To run directly from the checkout, use
`/usr/bin/python3 -B Source/Linux/ripstream.py` in a desktop session.
