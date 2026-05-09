#!/usr/bin/env sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
ROOT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
WORKSPACE=${1:-$ROOT_DIR}
LISTEN=${2:-http://127.0.0.1:5057}

if ! command -v dotnet >/dev/null 2>&1; then
  echo "Agent.Server is a development host and requires dotnet. The dependency-free artifact is the CLI agent binary." >&2
  exit 1
fi

dotnet run --project "$ROOT_DIR/src/Agent.Server" -- --workspace "$WORKSPACE" --listen "$LISTEN"
