#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"

if [[ "${GITHUB_ACTIONS:-}" == true ]]; then
    # Exercise the same clean installation as the app, in the test's temp directory.
    export RIPSTREAM_REQUIRE_MEDIA_TOOLS=1
    export RIPSTREAM_LAYOUT_DIR="$PWD/dist/layout"
    mkdir -p "$RIPSTREAM_LAYOUT_DIR"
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
resources="$app/Contents/Resources"
cp ../Manual/sample.mp4 "$resources/Sample clip.mp4"
guide="$resources/RipStream User Manual"
python3 -B ../Manual/build.py "$guide.html"
# Use a disposable Chrome profile solely to print the local, self-contained manual.
chrome="/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"
if [[ -x "$chrome" ]]; then
    manualURL="$(python3 -c 'import pathlib, sys; print(pathlib.Path(sys.argv[1]).as_uri())' "$guide.html")"
    "$chrome" --headless --disable-gpu --disable-background-networking --no-first-run \
        --user-data-dir="$stage/print-profile" --no-pdf-header-footer \
        --print-to-pdf="$guide.pdf" "$manualURL"
    test -s "$guide.pdf"
fi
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
test -s "$installed/Contents/Resources/RipStream User Manual.html"
cmp ../Manual/sample.mp4 "$installed/Contents/Resources/Sample clip.mp4"
if [[ -x "$chrome" ]]; then
    test -s "$installed/Contents/Resources/RipStream User Manual.pdf"
    echo "Installed offline HTML and PDF manuals and sample verified"
fi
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
