#!/bin/bash
# Build the macOS app and run the cross-platform regression checks.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
source "$ROOT/scripts/dotnet-env.sh"
cd "$ROOT"

if command -v swiftc >/dev/null 2>&1; then
  ./scripts/build-native.sh
else
  echo "swiftc not found; reusing bundled PureTuneForMac/Native/libPureTuneNative.dylib"
fi

echo "==> Building PureTuneForMac (Release)"
"$DOTNET_BIN" build PureTuneForMac/PureTuneForMac.csproj -c Release

echo "==> Running ProtocolChecks"
TMP_DATA="$(mktemp -d)"
PURETUNE_DATA_DIR="$TMP_DATA/protocol" "$DOTNET_BIN" run --project tests/ProtocolChecks/ProtocolChecks.csproj -c Release
echo "==> Running CoreChecks (includes BASS/CoreAudio local playback smoke test)"
PURETUNE_DATA_DIR="$TMP_DATA/core" "$DOTNET_BIN" run --project tests/CoreChecks/CoreChecks.csproj -c Release
rm -rf "$TMP_DATA"
echo "==> All macOS checks passed. Launch with: scripts/run-macos.sh   (or package with scripts/package-macos.sh)"
