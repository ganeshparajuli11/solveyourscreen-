#!/bin/bash
# Builds the app, then packages it as build/ScriptRecorder.dmg
# (the app plus an Applications shortcut to drag it onto).
set -euo pipefail
cd "$(dirname "$0")"

bash build-app.sh

DMG="build/ScriptRecorder.dmg"
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT

cp -R "build/Script Recorder.app" "$STAGE/"
ln -s /Applications "$STAGE/Applications"

rm -f "$DMG"
hdiutil create -volname "Script Recorder" -srcfolder "$STAGE" -ov -format UDZO "$DMG"
hdiutil verify "$DMG"

echo ""
echo "Done: $DMG"
