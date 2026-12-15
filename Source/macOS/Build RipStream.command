#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
if [[ "$(uname -s)" != Darwin ]] || ! xcrun --find xcodebuild >/dev/null 2>&1; then
    echo "Open this folder on a Mac with Xcode 15 or newer selected."
    exit 1
fi
echo "Testing and building RipStream for this Mac. The disk image will be revealed in Finder."
RIPSTREAM_REVEAL_DMG=1 bash build.sh
