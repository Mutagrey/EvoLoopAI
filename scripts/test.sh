#!/usr/bin/env sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
ROOT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)

if ! command -v dotnet >/dev/null 2>&1; then
  echo "dotnet SDK is required to run source tests." >&2
  exit 1
fi

dotnet run --project "$ROOT_DIR/tests/Agent.Tests" -- "$@"
