#!/bin/bash
# Runs the unit tests. With only the Command Line Tools installed (no Xcode),
# SwiftPM can't find Apple's Testing framework by itself, so point it there.
set -euo pipefail
cd "$(dirname "$0")"

CLT=/Library/Developer/CommandLineTools/Library/Developer
if [[ "$(xcode-select -p)" == /Library/Developer/CommandLineTools* && -d "$CLT/Frameworks/Testing.framework" ]]; then
    swift test \
        -Xswiftc -F"$CLT/Frameworks" \
        -Xlinker -F"$CLT/Frameworks" \
        -Xlinker -rpath -Xlinker "$CLT/Frameworks" \
        -Xlinker -rpath -Xlinker "$CLT/usr/lib" "$@"
else
    swift test "$@"
fi
