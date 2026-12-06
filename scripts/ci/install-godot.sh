#!/usr/bin/env bash
# Install the Godot 4.4 .NET (mono) editor plus its matching Mono export templates.
#
# Why this exists: Godot ships the .NET Linux editor as a ZIP whose contents are
# nested one directory down:
#
#   Godot_v4.4.1-stable_mono_linux_x86_64.zip
#     +-- Godot_v4.4.1-stable_mono_linux_x86_64/
#           +-- Godot_v4.4.1-stable_mono_linux.x86_64   <- editor binary
#           +-- GodotSharp/                             <- required for C# projects
#
# so after `unzip -d /tmp/godot` the path /tmp/godot/<binary> does NOT exist and
# `chmod +x` fails. This script locates the binary wherever it lands, proves it is
# really the .NET build, and installs the templates into the exact version
# directory Godot expects (~/.local/share/godot/export_templates/4.4.1.stable.mono).
#
# Usage:
#   bash scripts/ci/install-godot.sh
#   # offline / reuse an already downloaded archive:
#   GODOT_ZIP=/tmp/godot.zip TEMPLATES_TPZ=/tmp/templates.tpz bash scripts/ci/install-godot.sh
#
# On GitHub Actions it exports GODOT_BIN and GODOT_TEMPLATES_DIR through
# $GITHUB_ENV so every later step can call "$GODOT_BIN".
set -euo pipefail

GODOT_RELEASE="${GODOT_RELEASE:-4.4.1-stable}"
EXPECTED_TEMPLATES_DIR="${GODOT_TEMPLATES_DIR:-4.4.1.stable.mono}"
GODOT_ROOT="${GODOT_ROOT:-/tmp/godot}"
BASE="https://github.com/godotengine/godot/releases/download/${GODOT_RELEASE}"

log() { printf '==> %s\n' "$*"; }
die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

fetch() { # fetch <url> <dest>
  curl -fsSL --retry 3 --retry-delay 2 -o "$2" "$1" || die "download failed: $1"
  [ -s "$2" ] || die "downloaded file is empty: $1"
}

# ---------------------------------------------------------------- editor ----
log "Godot ${GODOT_RELEASE} .NET (mono), linux-x86_64"
rm -rf "$GODOT_ROOT"
mkdir -p "$GODOT_ROOT"

if [ -n "${GODOT_ZIP:-}" ]; then
  log "using local archive: ${GODOT_ZIP}"
else
  GODOT_ZIP=/tmp/godot-mono-linux.zip
  fetch "${BASE}/Godot_v${GODOT_RELEASE}_mono_linux_x86_64.zip" "$GODOT_ZIP"
fi

unzip -q "$GODOT_ZIP" -d "$GODOT_ROOT" || die "unzip failed: $GODOT_ZIP"

# Never assume a flat layout - the .NET archive nests everything one level down.
GODOT_BIN="$(find "$GODOT_ROOT" -type f -name 'Godot_v*_mono_linux*.x86_64' -print -quit)"
if [ -z "$GODOT_BIN" ]; then
  echo "ERROR: Godot editor binary not found under ${GODOT_ROOT}. Extracted:" >&2
  find "$GODOT_ROOT" -maxdepth 3 | sed 's/^/  /' >&2
  exit 1
fi
chmod +x "$GODOT_BIN" || die "chmod failed: $GODOT_BIN"

# GodotSharp must sit next to the executable or C# support is silently absent.
GODOTSHARP="$(dirname "$GODOT_BIN")/GodotSharp"
[ -d "$GODOTSHARP" ] || die "GodotSharp missing next to ${GODOT_BIN}; C# exports would fail"

log "binary:     $GODOT_BIN"
log "GodotSharp: $GODOTSHARP"

# The templates folder name comes from the real version string
# "4.4.1.stable.mono.official.49a5bc7b6" -> "4.4.1.stable.mono".
VER_OUT="$("$GODOT_BIN" --version 2>&1 | tail -n1 || true)"
case "$VER_OUT" in
  *mono*)
    TEMPLATES_DIR="$(printf '%s' "$VER_OUT" | awk -F. '{print $1"."$2"."$3"."$4"."$5}')"
    log "version:    $VER_OUT"
    ;;
  *)
    # Running the editor needs a .NET runtime; a missing one must not abort the
    # install, because GodotSharp already proves this is the .NET build.
    TEMPLATES_DIR="$EXPECTED_TEMPLATES_DIR"
    log "version:    (unavailable: '${VER_OUT}') - using ${TEMPLATES_DIR}"
    ;;
esac
[ -n "$TEMPLATES_DIR" ] || TEMPLATES_DIR="$EXPECTED_TEMPLATES_DIR"
if [ "$TEMPLATES_DIR" != "$EXPECTED_TEMPLATES_DIR" ]; then
  log "note: templates dir '${TEMPLATES_DIR}' differs from expected '${EXPECTED_TEMPLATES_DIR}'"
fi

# ------------------------------------------------------------- templates ----
TPL_PARENT="${HOME}/.local/share/godot/export_templates"
TPL_DEST="${TPL_PARENT}/${TEMPLATES_DIR}"
log "export templates -> ${TPL_DEST}"

if [ -n "${TEMPLATES_TPZ:-}" ]; then
  log "using local archive: ${TEMPLATES_TPZ}"
else
  TEMPLATES_TPZ=/tmp/godot-mono-templates.tpz
  fetch "${BASE}/Godot_v${GODOT_RELEASE}_mono_export_templates.tpz" "$TEMPLATES_TPZ"
fi

WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
unzip -q "$TEMPLATES_TPZ" -d "$WORK" || die "unzip failed: $TEMPLATES_TPZ"

# The .tpz contains a single top-level "templates" directory. Locate it by its
# version.txt so a layout change cannot silently install into the wrong place.
VERSION_FILE="$(find "$WORK" -maxdepth 3 -type f -name version.txt -print -quit)"
[ -n "$VERSION_FILE" ] || die "no version.txt inside ${TEMPLATES_TPZ}"
SRC_TPL="$(dirname "$VERSION_FILE")"
log "archive version.txt: $(tr -d '\r\n' < "$VERSION_FILE")"

ANDROID_TPL="$(find "$SRC_TPL" -maxdepth 2 -name 'android*' -print -quit)"
[ -n "$ANDROID_TPL" ] || die "android export templates missing in ${SRC_TPL}"

mkdir -p "$TPL_PARENT"
rm -rf "$TPL_DEST"
mv "$SRC_TPL" "$TPL_DEST"

[ -f "${TPL_DEST}/version.txt" ] || die "templates install incomplete: ${TPL_DEST}"
log "templates installed: $(tr -d '\r\n' < "${TPL_DEST}/version.txt")"

# ------------------------------------------------------------- hand-off -----
if [ -n "${GITHUB_ENV:-}" ]; then
  {
    echo "GODOT_BIN=${GODOT_BIN}"
    echo "GODOT_TEMPLATES_DIR=${TEMPLATES_DIR}"
  } >> "$GITHUB_ENV"
fi
log "ready: GODOT_BIN=${GODOT_BIN}"
