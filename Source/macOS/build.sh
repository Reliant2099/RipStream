#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"

if [[ "${GITHUB_ACTIONS:-}" == true && "$(uname -m)" == arm64 ]]; then
    # Exercise real codecs on the disposable runner, even on a clean image.
    export HOMEBREW_NO_AUTO_UPDATE=1 HOMEBREW_NO_INSTALL_CLEANUP=1
    brew install ffmpeg yt-dlp deno
    ffmpeg -version | sed -n '1p'
    ffprobe -version | sed -n '1p'
    yt-dlp --ignore-config --version
    deno --version
    export RIPSTREAM_REQUIRE_MEDIA_TOOLS=1
fi

swift test
options=(-c release --arch arm64 --arch x86_64)
swift build "${options[@]}" --product RipStream
bin="$(swift build "${options[@]}" --show-bin-path)"
lipo -archs "$bin/RipStream"
lipo "$bin/RipStream" -verify_arch arm64 x86_64
plutil -lint Info.plist

mkdir -p dist
stage="$(mktemp -d "$PWD/dist/build.XXXXXXXX")"
version="$(plutil -extract CFBundleShortVersionString raw Info.plist)"
image="$stage/image"
app="$image/RipStream.app"
icons="$stage/RipStream.iconset"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources" "$icons"
cp Info.plist "$app/Contents/"
install -m 755 "$bin/RipStream" "$app/Contents/MacOS/RipStream"
for points in 16 32 128 256 512; do
    base="$icons/icon_${points}x${points}"
    sips -z "$points" "$points" ../Manual/logo.png --out "$base.png" >/dev/null
    pixels=$((2 * points))
    sips -z "$pixels" "$pixels" ../Manual/logo.png --out "$base@2x.png" >/dev/null
done
iconutil -c icns "$icons" -o "$app/Contents/Resources/RipStream.icns"

# Ad hoc integrity for a personal test build. No Apple identity or private key.
codesign --force --sign - --options runtime --timestamp=none "$app"
codesign --verify --strict --all-architectures --verbose=2 "$app"
codesign --display --verbose=3 "$app"
ln -s /Applications "$image/Applications"
dmg="$stage/RipStream-macOS-$version-universal.dmg"
hdiutil create -quiet -volname RipStream -fs HFS+ -format UDZO -srcfolder "$image" "$dmg"
hdiutil verify "$dmg"

# Test the copy users drag out of the mounted, read-only disk image.
mount="$stage/mounted"
mkdir -p "$mount" "$stage/installed"
hdiutil attach -quiet -readonly -nobrowse -mountpoint "$mount" "$dmg"
trap 'hdiutil detach -quiet "$mount"' EXIT
test "$(readlink "$mount/Applications")" = /Applications
installed="$stage/installed/RipStream.app"
ditto "$mount/RipStream.app" "$installed"
hdiutil detach -quiet "$mount"
trap - EXIT
codesign --verify --strict --all-architectures --verbose=2 "$installed"
lipo "$installed/Contents/MacOS/RipStream" -verify_arch arm64 x86_64
test "$(plutil -extract CFBundleIdentifier raw "$installed/Contents/Info.plist")" = app.cutroom.ripstream.mac
test "$(plutil -extract CFBundleShortVersionString raw "$installed/Contents/Info.plist")" = "$version"
test "$(plutil -extract CFBundleURLTypes.0.CFBundleURLSchemes.0 raw "$installed/Contents/Info.plist")" = cutroom
if [[ "${GITHUB_ACTIONS:-}" == true ]]; then
    # Launch only this disposable copy on the hosted Mac.
    "$installed/Contents/MacOS/RipStream" &
    pid=$!
    sleep 5
    kill -0 "$pid"
    kill -TERM "$pid"
    wait "$pid" || true
    echo "Installed app launched successfully on $(uname -m)"
fi
shasum -a 256 "$dmg"
echo "Local test app at $app"
echo "Verified disk image at $dmg"
if [[ "${RIPSTREAM_REVEAL_DMG:-}" == 1 ]]; then /usr/bin/open -R "$dmg"; fi
