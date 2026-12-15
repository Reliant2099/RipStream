#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"

swift test
options=(-c release --arch arm64 --arch x86_64)
swift build "${options[@]}" --product RipStream
bin="$(swift build "${options[@]}" --show-bin-path)"
lipo -archs "$bin/RipStream"
lipo "$bin/RipStream" -verify_arch arm64 x86_64
plutil -lint Info.plist

mkdir -p dist
stage="$(mktemp -d "$PWD/dist/build.XXXXXXXX")"
app="$stage/RipStream.app"
mkdir -p "$app/Contents/MacOS"
cp Info.plist "$app/Contents/"
install -m 755 "$bin/RipStream" "$app/Contents/MacOS/RipStream"
ditto -c -k --keepParent "$app" "$stage/RipStream-macOS-universal-test.zip"
shasum -a 256 "$stage/RipStream-macOS-universal-test.zip"
echo "Local test app at $app"
