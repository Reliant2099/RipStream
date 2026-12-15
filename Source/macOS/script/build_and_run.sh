#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
mode="${1:-run}"
app="$PWD/dist/RipStream.app"
binary="$app/Contents/MacOS/RipStream"

if [[ "$(uname -s)" != Darwin ]]; then
    echo "Run this script on a Mac with Xcode 15 or newer." >&2
    exit 1
fi
# Target only this checkout's debug build. Leave a user's installed copy alone.
for pid in $(pgrep -x RipStream || true); do
    if [[ "$(ps -p "$pid" -o command=)" == "$binary" ]]; then
        kill -TERM "$pid"
    fi
done
swift build --product RipStream
bin="$(swift build --show-bin-path)"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp Info.plist "$app/Contents/"
install -m 755 "$bin/RipStream" "$binary"
codesign --force --sign - --timestamp=none "$app"

case "$mode" in
    run) /usr/bin/open -n "$app" ;;
    --debug) lldb -- "$binary" ;;
    --logs|--telemetry)
        /usr/bin/open -n "$app"
        predicate='process == "RipStream"'
        if [[ "$mode" == --telemetry ]]; then predicate='subsystem == "app.cutroom.ripstream.mac"'; fi
        /usr/bin/log stream --info --style compact --predicate "$predicate"
        ;;
    --verify)
        /usr/bin/open -n "$app"
        sleep 3
        for pid in $(pgrep -x RipStream || true); do
            if [[ "$(ps -p "$pid" -o command=)" == "$binary" ]]; then
                echo "Launched $app"
                exit 0
            fi
        done
        echo "The debug app did not stay running." >&2
        exit 1
        ;;
    *) echo "Usage: bash $0 [run|--verify|--debug|--logs|--telemetry]" >&2; exit 2 ;;
esac
