#!/usr/bin/env sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
ROOT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
RID=${1:-win-x64}
PUBLISH_DIR="$ROOT_DIR/publish/$RID"
DIST_DIR="$ROOT_DIR/dist"
ARCHIVE="$DIST_DIR/agent-$RID.zip"
if [ "$RID" = "win-x64" ] || [ "$RID" = "win-arm64" ]; then
  BINARY="$PUBLISH_DIR/agent.exe"
  BINARY_COPY="$DIST_DIR/agent-$RID.exe"
else
  BINARY="$PUBLISH_DIR/agent"
  BINARY_COPY="$DIST_DIR/agent-$RID"
fi

if [ ! -d "$PUBLISH_DIR" ]; then
  echo "Publish directory not found: $PUBLISH_DIR" >&2
  exit 1
fi

if [ ! -f "$BINARY" ]; then
  echo "Published executable not found: $BINARY" >&2
  exit 1
fi

mkdir -p "$DIST_DIR"
cp "$BINARY" "$BINARY_COPY"
rm -f "$ARCHIVE"
(cd "$PUBLISH_DIR" && zip -q "$ARCHIVE" "$(basename "$BINARY")")
if command -v shasum >/dev/null 2>&1; then
  (cd "$DIST_DIR" && shasum -a 256 "$(basename "$BINARY_COPY")" "$(basename "$ARCHIVE")" > "agent-$RID.sha256")
fi
echo "$BINARY_COPY"
echo "$ARCHIVE"
