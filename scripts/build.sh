#!/usr/bin/env sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
ROOT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)

if ! command -v dotnet >/dev/null 2>&1; then
  echo "dotnet SDK is required to build from source. Install .NET SDK 6.0+ or use a published self-contained binary." >&2
  exit 1
fi

dotnet build "$ROOT_DIR/Agent.sln" "$@"
