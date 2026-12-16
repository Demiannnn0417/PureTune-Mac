#!/bin/bash
# Resolve a .NET 10 SDK/host from PATH or ~/.dotnet without requiring a global install.
if command -v dotnet >/dev/null 2>&1; then
  DOTNET_BIN="$(command -v dotnet)"
elif [ -x "$HOME/.dotnet/dotnet" ]; then
  export DOTNET_ROOT="$HOME/.dotnet"
  export PATH="$HOME/.dotnet:$PATH"
  DOTNET_BIN="$HOME/.dotnet/dotnet"
else
  echo "未找到 .NET 10 SDK。请先安装：https://dotnet.microsoft.com/download/dotnet/10.0" >&2
  exit 1
fi
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_NOLOGO=1
