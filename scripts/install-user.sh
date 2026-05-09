#!/usr/bin/env sh
set -eu

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
ROOT_DIR=$(CDPATH= cd -- "$SCRIPT_DIR/.." && pwd)
UNINSTALL=0
RID=${RID:-}
INSTALL_DIR=${INSTALL_DIR:-"$HOME/.local/bin"}
SOURCE_EXE=${SOURCE_EXE:-}

while [ "$#" -gt 0 ]; do
  case "$1" in
    --uninstall)
      UNINSTALL=1
      shift
      ;;
    --rid)
      RID=$2
      shift 2
      ;;
    --source)
      SOURCE_EXE=$2
      shift 2
      ;;
    --install-dir)
      INSTALL_DIR=$2
      shift 2
      ;;
    *)
      echo "Unknown option: $1" >&2
      exit 2
      ;;
  esac
done

if [ -z "$RID" ]; then
  os=$(uname -s)
  arch=$(uname -m)
  case "$os:$arch" in
    Darwin:arm64) RID=osx-arm64 ;;
    Darwin:x86_64) RID=osx-x64 ;;
    Linux:x86_64) RID=linux-x64 ;;
    Linux:aarch64) RID=linux-arm64 ;;
    *) echo "Unsupported platform. Pass --rid explicitly." >&2; exit 2 ;;
  esac
fi

TARGET="$INSTALL_DIR/agent"

if [ "$UNINSTALL" -eq 1 ]; then
  rm -f "$TARGET"
  echo "Removed $TARGET"
  echo "Remove $INSTALL_DIR from PATH manually if you no longer need it."
  exit 0
fi

if [ -z "$SOURCE_EXE" ]; then
  SOURCE_EXE="$ROOT_DIR/publish/$RID/agent"
fi

if [ ! -f "$SOURCE_EXE" ]; then
  echo "Published executable not found: $SOURCE_EXE" >&2
  exit 1
fi

mkdir -p "$INSTALL_DIR"
cp "$SOURCE_EXE" "$TARGET"
chmod +x "$TARGET"

echo "Installed agent to: $TARGET"
echo "Ensure this directory is on PATH: $INSTALL_DIR"
