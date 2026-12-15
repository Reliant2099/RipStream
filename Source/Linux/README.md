# RipStream 0.1.0 for Linux

This experimental desktop build converts local recordings to MP3 audio
or MP4 video on **Ubuntu 24.04 LTS for x86-64**. It uses GTK 3, FFmpeg and
Ubuntu's system Python 3.12. Browser links, online downloads, playlist
review and automatic updates are outside this build.

## Install and try it

Download `RipStream-Linux-0.1.0-amd64.deb` from the private
[releases page](https://github.com/Reliant2099/RipStream/releases).
Open a terminal in the download folder. APT may need internet access
to install missing dependencies.

```sh
sudo apt install ./RipStream-Linux-0.1.0-amd64.deb
ripstream
```

You can also launch **RipStream** from the applications menu.
Use **Choose file…** to select a local video with audio that you have
permission to convert. Choose **MP3** and check **Save as**. Use
**Browse…** to pick a different location. Choose **Convert to MP3**,
then **Open folder** and play the result.

MP3 exports use 192 kbps. MP4 exports require a video track and use
H.264 with AAC when audio is present. Choose a new filename on a writable
filesystem that supports hard links, such as ext4. The app refuses to
overwrite an existing file. For USB storage without hard links, export
to your home folder first and copy the finished file.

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
dpkg-deb --info dist/RipStream-Linux-0.1.0-amd64.deb
dpkg-deb --contents dist/RipStream-Linux-0.1.0-amd64.deb
```

The builder validates the desktop entry and replaces the matching
package in `dist/` after a successful build. It includes compiled CPython
3.12 bytecode for the two modules, the stylesheet, icons and launchers.
Bytecode can be reverse engineered. Keep the package private.
To run directly from the checkout, use
`/usr/bin/python3 -B Source/Linux/ripstream.py` in a desktop session.
