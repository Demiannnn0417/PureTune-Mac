#!/bin/bash
# Rebuilds the small Swift bridge library that provides macOS Now Playing,
# Control Center / media key commands and Carbon global hotkeys.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
SRC="$ROOT/PureTuneForMac/MacNative/PureTuneNative.swift"
OUT="$ROOT/PureTuneForMac/Native/libPureTuneNative.dylib"
TMP="$(mktemp -d)"
SDK="$(xcrun --show-sdk-path 2>/dev/null || echo /Library/Developer/CommandLineTools/SDKs/MacOSX.sdk)"
ARCH="${PURETUNE_NATIVE_ARCH:-$(uname -m)}"
case "$ARCH" in x64|x86_64) SWIFT_ARCH="x86_64" ;; *) SWIFT_ARCH="arm64" ;; esac
mkdir -p "$(dirname "$OUT")"
swiftc -O -emit-library -sdk "$SDK" -target "${SWIFT_ARCH}-apple-macosx12.0" \
  -framework AppKit -framework MediaPlayer -framework Carbon \
  -o "$OUT" "$SRC"
rm -rf "$TMP"
echo "Built $OUT ($SWIFT_ARCH)"
