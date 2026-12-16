#!/bin/bash
# Builds "PureTune for Mac.app" and its DMG for macOS.
# Usage: scripts/package-macos.sh [output-dir]   (default: dist)
# Env: ARCH=arm64|x64 (default: host arch), SELF_CONTAINED=1|0 (default: 1)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
source "$ROOT/scripts/dotnet-env.sh"
OUT_DIR="${1:-$ROOT/dist}"
ARCH="${ARCH:-$(uname -m)}"
case "$ARCH" in arm64) RID="osx-arm64" ;; x86_64|x64) RID="osx-x64" ;; *) echo "Unsupported arch: $ARCH" >&2; exit 1 ;; esac
SELF_CONTAINED="${SELF_CONTAINED:-1}"
APP="$OUT_DIR/PureTune for Mac.app"
PUB="$ROOT/build/publish-$RID"
VERSION="1.3.2"

if command -v swiftc >/dev/null 2>&1; then
  PURETUNE_NATIVE_ARCH="$ARCH" "$ROOT/scripts/build-native.sh" >/dev/null || true
fi

echo "==> Restoring & publishing ($RID, self-contained=$SELF_CONTAINED)"
rm -rf "$PUB" "$APP" "$OUT_DIR/PureTune.app"
mkdir -p "$OUT_DIR"
"$DOTNET_BIN" publish "$ROOT/PureTuneForMac/PureTuneForMac.csproj" -c Release -r "$RID" \
  --self-contained "$([ "$SELF_CONTAINED" = "1" ] && echo true || echo false)" \
  -p:PublishSingleFile=false -p:PublishTrimmed=false -p:DebugType=none -p:DebugSymbols=false \
  -o "$PUB" | tail -5

echo "==> Assembling $APP"
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp -R "$PUB"/. "$APP/Contents/MacOS/"
# Ensure native libraries are present (publish target normally copies them already).
for lib in libbass.dylib libbassmix.dylib libbassflac.dylib libPureTuneNative.dylib; do
  if [ ! -f "$APP/Contents/MacOS/$lib" ]; then
    cp "$ROOT/PureTuneForMac/Native/$lib" "$APP/Contents/MacOS/$lib"
  fi
  chmod +x "$APP/Contents/MacOS/$lib"
done
cp "$ROOT/PureTuneForMac/Assets/AppIcon.icns" "$APP/Contents/Resources/AppIcon.icns"
printf 'APPL????' > "$APP/Contents/PkgInfo"

cat > "$APP/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>zh_CN</string>
    <key>CFBundleDisplayName</key>
    <string>PureTune for Mac</string>
    <key>CFBundleName</key>
    <string>PureTune for Mac</string>
    <key>CFBundleExecutable</key>
    <string>PureTune</string>
    <key>CFBundleIdentifier</key>
    <string>com.puretune.mac</string>
    <key>CFBundleIconFile</key>
    <string>AppIcon</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>${VERSION}</string>
    <key>CFBundleVersion</key>
    <string>${VERSION}</string>
    <key>LSMinimumSystemVersion</key>
    <string>12.0</string>
    <key>LSApplicationCategoryType</key>
    <string>public.app-category.music</string>
    <key>NSHighResolutionCapable</key>
    <true/>
    <key>NSPrincipalClass</key>
    <string>NSApplication</string>
    <key>NSHumanReadableCopyright</key>
    <string>PureTune for Mac © 2026 i-han9 &amp; contributors · BASS © Un4seen Developments Ltd.</string>
    <key>LSMultipleInstancesProhibited</key>
    <true/>
</dict>
</plist>
PLIST

echo "==> Ad-hoc code signing"
codesign --force --deep --sign - "$APP" >/dev/null 2>&1 || echo "warning: ad-hoc codesign failed (app still runs locally)"

ARCH_LABEL="$([ "$RID" = "osx-arm64" ] && echo "arm64" || echo "x64")"
DMG="$OUT_DIR/PureTune-for-Mac-v${VERSION}-${ARCH_LABEL}.dmg"
echo "==> Creating disk image $DMG"
STAGE="$(mktemp -d)"
cp -R "$APP" "$STAGE/$(basename "$APP")"
ln -s /Applications "$STAGE/Applications"
rm -f "$DMG" "$DMG.sha256"
hdiutil create -volname "PureTune for Mac" -srcfolder "$STAGE" -ov -format UDZO "$DMG" >/dev/null
rm -rf "$STAGE"
( cd "$OUT_DIR" && shasum -a 256 "$(basename "$DMG")" > "$(basename "$DMG").sha256" )
echo "==> Done:"
echo "    $APP"
echo "    $DMG"
du -sh "$APP" "$DMG"
