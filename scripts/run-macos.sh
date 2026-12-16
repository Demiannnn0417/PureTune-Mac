#!/bin/bash
# Run PureTune from source on macOS.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
source "$ROOT/scripts/dotnet-env.sh"
exec "$DOTNET_BIN" run --project "$ROOT/PureTuneForMac/PureTuneForMac.csproj" -c Release -- "$@"
