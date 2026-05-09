#!/usr/bin/env sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
ROOT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)

os=$(uname -s)
arch=$(uname -m)
case "$os:$arch" in
  Darwin:arm64) RID=osx-arm64 ;;
  Darwin:x86_64) RID=osx-x64 ;;
  Linux:x86_64) RID=linux-x64 ;;
  Linux:aarch64) RID=linux-arm64 ;;
  *) RID="" ;;
esac

if [ -n "$RID" ] && [ -x "$ROOT_DIR/publish/$RID/agent" ]; then
  exec "$ROOT_DIR/publish/$RID/agent" "$@"
fi

if command -v dotnet >/dev/null 2>&1; then
  exec dotnet run --project "$ROOT_DIR/src/Agent.Tui" -- "$@"
fi

echo "No published agent binary found and dotnet is not installed." >&2
echo "Expected binary: $ROOT_DIR/publish/$RID/agent" >&2
exit 1
