#!/usr/bin/env bash
# Repository check: compiles the Godot C# client and runs the integration suite
# (which itself builds the server and shared library).
#
#   ./scripts/check.sh              # build client + run all 89 checks
#   DOTNET=/usr/bin/dotnet ./scripts/check.sh
set -euo pipefail

cd "$(dirname "$0")/.."

DOTNET_BIN="${DOTNET:-}"
if [ -z "$DOTNET_BIN" ]; then
  if command -v dotnet >/dev/null 2>&1; then
    DOTNET_BIN="$(command -v dotnet)"
  elif [ -x /tmp/dotnet/dotnet ]; then
    DOTNET_BIN=/tmp/dotnet/dotnet
  elif [ -x "${HOME:-/root}/.dotnet/dotnet" ]; then
    DOTNET_BIN="${HOME:-/root}/.dotnet/dotnet"
  elif [ -x /usr/share/dotnet/dotnet ]; then
    DOTNET_BIN=/usr/share/dotnet/dotnet
  else
    echo "check.sh: no .NET SDK found (set DOTNET=/path/to/dotnet)" >&2
    exit 127
  fi
fi

export DOTNET_CLI_HOME="${DOTNET_CLI_HOME:-${HOME:-/root}/.dotnet}"
export DOTNET_NOLOGO=1
export DOTNET_CLI_TELEMETRY_OPTOUT=1

echo "== dotnet: $DOTNET_BIN ($("$DOTNET_BIN" --version))"
echo "== building Godot client (game/FreeFireOnline.csproj)"
"$DOTNET_BIN" build game/FreeFireOnline.csproj -v q --nologo

echo "== running integration suite (tests/Tests.csproj)"
"$DOTNET_BIN" run --project tests/Tests.csproj -v q --nologo
