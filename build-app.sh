#!/bin/bash
# Builds "Script Recorder.app" into the build/ folder.
set -euo pipefail
cd "$(dirname "$0")"

echo "Building (this takes a minute the first time)..."
swift build -c release

BIN_DIR="$(swift build -c release --show-bin-path)"
APP="build/Script Recorder.app"

rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$BIN_DIR/ScriptRecorder" "$APP/Contents/MacOS/ScriptRecorder"
cp Support/Info.plist "$APP/Contents/Info.plist"
cp Support/AppIcon.icns "$APP/Contents/Resources/AppIcon.icns"

# Ad-hoc signature so macOS can remember the Screen Recording permission.
codesign --force --deep --sign - "$APP"

echo ""
echo "Done: $APP"
echo "Open it with:  open \"$APP\""
