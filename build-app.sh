#!/bin/bash
# Builds "Script Recorder.app" into the build/ folder.
#
# Signing matters for permissions: macOS remembers Screen Recording / Camera /
# Microphone permission by the app's signature. An ad-hoc signature changes on
# every build, so macOS treats each build as a new app and asks again.
# Signing with a stable certificate keeps permissions across rebuilds and updates.
#
#   SIGN_IDENTITY="Developer ID Application: Your Name (TEAMID)" ./build-app.sh
#
# Without SIGN_IDENTITY, the script uses the first code-signing certificate in
# your keychain (a free self-signed one is enough, see README), or falls back
# to ad-hoc signing with a warning.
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

IDENTITY="${SIGN_IDENTITY:-}"
if [[ -z "$IDENTITY" ]]; then
    # First valid code-signing identity, preferring one named for this app.
    IDENTITY="$(security find-identity -v -p codesigning 2>/dev/null | grep -o '"Script Recorder[^"]*"' | head -1 | tr -d '"' || true)"
    if [[ -z "$IDENTITY" ]]; then
        IDENTITY="$(security find-identity -v -p codesigning 2>/dev/null | grep -o '"[^"]*"' | head -1 | tr -d '"' || true)"
    fi
fi

if [[ -n "$IDENTITY" ]]; then
    OPTS=()
    [[ "$IDENTITY" == "Developer ID Application"* ]] && OPTS=(--options runtime --timestamp)
    echo "Signing with: $IDENTITY"
    codesign --force --deep ${OPTS[@]+"${OPTS[@]}"} --sign "$IDENTITY" "$APP"
else
    echo "WARNING: no code-signing certificate found; signing ad-hoc."
    echo "         macOS will ask for permissions again after every rebuild."
    codesign --force --deep --sign - "$APP"
fi
codesign --verify --strict "$APP"

echo ""
echo "Done: $APP"
echo "Open it with:  open \"$APP\""
