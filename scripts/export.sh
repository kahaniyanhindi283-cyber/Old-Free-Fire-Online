#!/usr/bin/env bash
# Export the Godot client to runnable packages with one command.
#
#   ./scripts/export.sh all       # Windows .exe + Android .apk (default)
#   ./scripts/export.sh windows
#   ./scripts/export.sh android
#   ./scripts/export.sh play      # signed .aab for Google Play (docs/PLAY_STORE.md)
#
# Requires a Godot 4.4 .NET build with matching export templates installed:
#   GODOT=/path/to/Godot_v4.4.1-stable_mono_linux.x86_64 ./scripts/export.sh all
# Android additionally needs the Android SDK, JDK 17, the .NET Android workload
# and Godot's Android build template (docs/BUILD.md section 3).
set -euo pipefail

cd "$(dirname "$0")/.."

TARGET="${1:-all}"
DOTNET_BIN="${DOTNET:-$(command -v dotnet || echo /tmp/dotnet/dotnet)}"

find_godot() {
  if [ -n "${GODOT:-}" ]; then
    printf '%s\n' "$GODOT"
    return 0
  fi
  local candidate
  for candidate in godot4 godot Godot \
    Godot_v4.4.1-stable_mono_linux.x86_64 \
    /tmp/godot/Godot_v4.4.1-stable_mono_linux.x86_64; do
    if command -v "$candidate" >/dev/null 2>&1; then
      command -v "$candidate"
      return 0
    fi
    if [ -x "$candidate" ]; then
      printf '%s\n' "$candidate"
      return 0
    fi
  done
  return 1
}

if ! GODOT_BIN="$(find_godot)"; then
  echo "export.sh: no Godot 4.4 .NET binary found." >&2
  echo "           set GODOT=/path/to/Godot_v4.4.1-stable_mono_linux.x86_64" >&2
  echo "           (the standard non-.NET Godot build cannot export this project)" >&2
  exit 127
fi

echo "== Godot:  $GODOT_BIN"
echo "== target: $TARGET"

echo "== compiling C# scripts"
"$DOTNET_BIN" build game/FreeFireOnline.csproj -v q --nologo

echo "== importing assets (headless)"
"$GODOT_BIN" --headless --path game --import || true
"$GODOT_BIN" --headless --path game --import

export_windows() {
  echo "== exporting Windows Desktop"
  mkdir -p build/windows
  "$GODOT_BIN" --headless --path game \
    --export-release "Windows Desktop" "$PWD/build/windows/OldFreeFireOnline.exe"
  ls -lh build/windows
}

export_android() {
  echo "== exporting Android (arm64-v8a, debug-signed)"
  mkdir -p build/android
  if [ ! -d "$HOME/.config/godot" ] && [ ! -d "$HOME/Library/Application Support/Godot" ]; then
    echo "   note: no Godot editor settings found — set the Android SDK / JDK paths" >&2
    echo "         in Editor Settings if this export fails (docs/BUILD.md section 3)" >&2
  fi
  "$GODOT_BIN" --headless --path game --install-android-build-template || true
  "$GODOT_BIN" --headless --path game \
    --export-debug "Android" "$PWD/build/android/OldFreeFireOnline.apk"
  ls -lh build/android
}

export_play() {
  echo "== exporting Android App Bundle for Google Play (arm64-v8a, release-signed)"
  local var
  for var in ANDROID_KEYSTORE_PATH ANDROID_KEY_ALIAS ANDROID_KEYSTORE_PASSWORD PLAY_VERSION_CODE; do
    if [ -z "${!var:-}" ]; then
      echo "export.sh: $var is not set — see docs/PLAY_STORE.md section 2" >&2
      exit 2
    fi
  done
  # Patches the "Android (Play)" preset and writes the git-ignored credential
  # store; passwords never touch a tracked file.
  node scripts/play/prepare_preset.mjs
  mkdir -p build/play
  "$GODOT_BIN" --headless --path game --install-android-build-template || true
  "$GODOT_BIN" --headless --path game \
    --export-release "Android (Play)" "$PWD/build/play/OldFreeFireOnline.aab"
  ls -lh build/play
  if command -v sha256sum >/dev/null 2>&1; then
    sha256sum build/play/OldFreeFireOnline.aab
  else
    shasum -a 256 build/play/OldFreeFireOnline.aab
  fi
  echo "== upload this .aab to Play Console (docs/PLAY_STORE.md section 5)"
}

case "$TARGET" in
  windows) export_windows ;;
  android) export_android ;;
  play)    export_play ;;
  all)     export_windows; export_android ;;
  *) echo "export.sh: unknown target '$TARGET' (windows|android|play|all)" >&2; exit 2 ;;
esac

echo "== done"
