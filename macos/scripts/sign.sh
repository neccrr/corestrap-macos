#!/bin/sh
# Sign Corestrap.app. Ad-hoc by default; set SIGN_IDENTITY="Developer ID Application: ..." for a
# distributable build (then notarize with `xcrun notarytool submit ... --wait` and `xcrun stapler staple`).
set -eu

app="$1"
identity="${SIGN_IDENTITY:--}"

# nested executables first, then the bundle
for bin in "$app/Contents/MacOS/corestrap-arm64" "$app/Contents/MacOS/corestrap-x86_64" "$app/Contents/MacOS/CorestrapLauncher"; do
    codesign --force --options runtime --timestamp=none --sign "$identity" \
        --entitlements "$(dirname "$0")/../bundle/engine.entitlements" "$bin"
done
codesign --force --options runtime --timestamp=none --sign "$identity" "$app"

codesign --verify --deep --strict --verbose=2 "$app"
