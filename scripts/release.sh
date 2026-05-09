#!/usr/bin/env sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
RID=${1:-win-x64}

"$SCRIPT_DIR/build.sh"
"$SCRIPT_DIR/test.sh"
NUGET_SOURCE="${NUGET_SOURCE:-}" "$SCRIPT_DIR/publish.sh" "$RID"
"$SCRIPT_DIR/package.sh" "$RID"
