#!/bin/bash
# Run PureTune from source on macOS.
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
source "$ROOT/scripts/dotnet-env.sh"
exec "$DOTNET_BIN" run --project "$ROOT/PureTune.Mac/PureTune.Mac.csproj" -c Release -- "$@"
