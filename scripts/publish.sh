#!/usr/bin/env sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
ROOT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
RID=${1:-win-x64}
CONFIGURATION=${CONFIGURATION:-Release}
NUGET_SOURCE=${NUGET_SOURCE:-}
OUTPUT="$ROOT_DIR/publish/$RID"

if ! command -v dotnet >/dev/null 2>&1; then
  echo "dotnet SDK is required to publish from source. Published binaries do not require dotnet at runtime." >&2
  exit 1
fi

set -- dotnet publish "$ROOT_DIR/src/Agent.Tui/Agent.Tui.csproj" \
  -c "$CONFIGURATION" \
  -r "$RID" \
  --self-contained true \
  -p:PublishSingleFile=true \
  -p:PublishTrimmed=false \
  -p:PublishReadyToRun=false \
  -p:ValidateExecutableReferencesMatchSelfContained=false \
  -p:NoWarn=NETSDK1179 \
  -o "$OUTPUT"

if [ -n "$NUGET_SOURCE" ]; then
  set -- "$@" --source "$NUGET_SOURCE"
fi

"$@"
