#!/bin/sh
# Build Corestrap.app for macOS (Apple Silicon + Intel) and ad-hoc sign it.
#
#   ./macos/scripts/build-app.sh [Release|Debug]
#
# Needs: Xcode Command Line Tools (swiftc, lipo, codesign) and the .NET 10 SDK.
# Output: macos/out/Corestrap.app
set -eu

config="${1:-Release}"
here=$(cd "$(dirname "$0")/.." && pwd)
out="$here/out"
app="$out/Corestrap.app"
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$here/Directory.Build.props" | head -n 1)

# run from macos/ so dotnet picks up macos/global.json (.NET 10), not the repo root's (.NET 6, Windows)
cd "$here"

echo "==> Building Corestrap $version ($config)"
rm -rf "$app" "$out/publish"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"

# 1. .NET engine, one self-contained single-file binary per architecture
for rid in osx-arm64 osx-x64; do
    case "$rid" in osx-arm64) arch=arm64 ;; *) arch=x86_64 ;; esac
    echo "==> dotnet publish $rid"
    dotnet publish "$here/Corestrap.Cli/Corestrap.Cli.csproj" \
        -c "$config" -r "$rid" --self-contained true \
        -p:PublishSingleFile=true \
        -p:EnableCompressionInSingleFile=true \
        -p:IncludeNativeLibrariesForSelfExtract=true \
        -p:DebugType=none \
        ${COMMIT_HASH:+-p:CommitHash=$COMMIT_HASH} \
        ${COMMIT_REF:+-p:CommitRef=$COMMIT_REF} \
        -o "$out/publish/$rid"
    cp "$out/publish/$rid/corestrap" "$app/Contents/MacOS/corestrap-$arch"
done

# 2. Cocoa launcher (receives roblox-player:// links), universal binary
echo "==> swiftc launcher"
for arch in arm64 x86_64; do
    swiftc -O -swift-version 5 -target "$arch-apple-macos14.0" \
        -o "$out/CorestrapLauncher-$arch" "$here/launcher/main.swift"
done
lipo -create -output "$app/Contents/MacOS/CorestrapLauncher" \
    "$out/CorestrapLauncher-arm64" "$out/CorestrapLauncher-x86_64"
rm -f "$out/CorestrapLauncher-arm64" "$out/CorestrapLauncher-x86_64"

# 3. command-line wrapper, Info.plist, icon
cp "$here/bundle/corestrap" "$app/Contents/MacOS/corestrap"
chmod +x "$app/Contents/MacOS/"*
sed "s/__VERSION__/$version/g" "$here/bundle/Info.plist" > "$app/Contents/Info.plist"
plutil -lint "$app/Contents/Info.plist"

icon_src="$here/../Images/Corestrap_96.png"
if command -v sips >/dev/null 2>&1 && command -v iconutil >/dev/null 2>&1 && [ -f "$icon_src" ]; then
    iconset="$out/Corestrap.iconset"
    rm -rf "$iconset" && mkdir -p "$iconset"
    for size in 16 32 64 128 256 512; do
        sips -z $size $size "$icon_src" --out "$iconset/icon_${size}x${size}.png" >/dev/null
        double=$((size * 2))
        sips -z $double $double "$icon_src" --out "$iconset/icon_${size}x${size}@2x.png" >/dev/null
    done
    iconutil -c icns "$iconset" -o "$app/Contents/Resources/Corestrap.icns"
    rm -rf "$iconset"
fi

# 4. sign (ad-hoc unless SIGN_IDENTITY is set to a Developer ID)
"$here/scripts/sign.sh" "$app"

echo "==> Done: $app"
