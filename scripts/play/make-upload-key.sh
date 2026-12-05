#!/usr/bin/env bash
# Create the Google Play *upload key* and print the repository secrets to add.
#
#   ./scripts/play/make-upload-key.sh                 # ~/island-royale-upload-key
#   ./scripts/play/make-upload-key.sh /safe/location  # explicit output directory
#
# What it does:
#   1. generates a 2048-bit RSA keypair valid for 10000 days (PKCS#12 keystore),
#   2. writes keystore.b64 (single-line base64) next to the keystore,
#   3. re-opens the keystore with `keytool -list` to prove the alias works,
#   4. prints the exact `gh secret set` commands for docs/PLAY_STORE.md section 3.
#
# Safety rules baked in:
#   * never writes inside the git working tree (secrets must not be committed),
#   * refuses to overwrite an existing keystore — losing it means a Play support ticket,
#   * the store password is taken from ANDROID_KEYSTORE_PASSWORD, otherwise generated
#     randomly and printed once so you can store it in a password manager.
#
# Optional environment:
#   ANDROID_KEY_ALIAS         alias to create            (default: upload)
#   ANDROID_KEYSTORE_PASSWORD store/key password        (default: random, 32 chars)
#   PLAY_KEY_DNAME            X.500 distinguished name  (default: CN=Island Royale, ...)
#
# This script only creates keys. It never uploads anything and never touches the network.
set -euo pipefail

usage() {
  sed -n '2,12p' "$0" | sed 's/^# \{0,1\}//'
}

case "${1:-}" in
  -h|--help) usage; exit 0 ;;
esac

OUT_DIR="${1:-$HOME/island-royale-upload-key}"
ALIAS="${ANDROID_KEY_ALIAS:-upload}"
DNAME="${PLAY_KEY_DNAME:-CN=Island Royale, O=Island Royale, C=US}"
KEYSTORE="$OUT_DIR/upload-keystore.jks"
B64="$OUT_DIR/keystore.b64"

fail() {
  printf 'make-upload-key: %s\n' "$1" >&2
  exit "${2:-1}"
}

command -v keytool >/dev/null 2>&1 || fail \
  "keytool not found. Install a JDK 17 (for example 'apt install openjdk-17-jdk' or Temurin) and re-run." 127

# --- refuse to write signing material into the repository -------------------
REPO_ROOT="$(git -C "$(dirname "$0")/../.." rev-parse --show-toplevel 2>/dev/null || true)"
if [ -n "$REPO_ROOT" ]; then
  # Resolve both sides to absolute paths: a relative argument such as ./keys or
  # ../keys must be caught too, and the directory usually does not exist yet.
  if command -v realpath >/dev/null 2>&1; then
    OUT_ABS="$(realpath -m -- "$OUT_DIR")"
    REPO_ABS="$(realpath -m -- "$REPO_ROOT")"
  else
    case "$OUT_DIR" in
      /*) OUT_ABS="$OUT_DIR" ;;
      *)  OUT_ABS="$(pwd)/$OUT_DIR" ;;
    esac
    REPO_ABS="$REPO_ROOT"
  fi
  case "$OUT_ABS/" in
    "$REPO_ABS"/*)
      fail "refusing to write a signing keystore inside the git working tree ($REPO_ROOT).
                Choose a path outside the repository, e.g. ./scripts/play/make-upload-key.sh ~/keys" 2
      ;;
  esac
fi

# --- never overwrite an existing upload key --------------------------------
if [ -e "$KEYSTORE" ]; then
  fail "a keystore already exists at $KEYSTORE
                refusing to overwrite it: an upload key cannot be regenerated for an
                existing Play listing. Move it aside if you really mean to start over." 3
fi

umask 077
mkdir -p "$OUT_DIR"

if [ -n "${ANDROID_KEYSTORE_PASSWORD:-}" ]; then
  STORE_PASS="$ANDROID_KEYSTORE_PASSWORD"
  PASS_NOTE="from ANDROID_KEYSTORE_PASSWORD"
else
  if command -v openssl >/dev/null 2>&1; then
    STORE_PASS="$(openssl rand -hex 16)"
  else
    set +o pipefail
    STORE_PASS="$(LC_ALL=C tr -dc 'A-Za-z0-9' </dev/urandom | head -c 32)"
    set -o pipefail
  fi
  PASS_NOTE="generated"
fi

[ ${#STORE_PASS} -ge 6 ] || fail "the store password must be at least 6 characters (keytool minimum)" 2

printf '== creating upload key\n'
printf '   keystore: %s\n' "$KEYSTORE"
printf '   alias:    %s\n' "$ALIAS"

keytool -genkeypair -v \
  -keystore "$KEYSTORE" \
  -alias "$ALIAS" \
  -keyalg RSA -keysize 2048 -validity 10000 \
  -storetype PKCS12 \
  -storepass "$STORE_PASS" -keypass "$STORE_PASS" \
  -dname "$DNAME" >/dev/null 2>&1 \
  || fail "keytool failed to create the keystore (run it without -v suppression to see why)" 4

# --- prove the keystore opens and the alias is usable ----------------------
keytool -list -keystore "$KEYSTORE" -storepass "$STORE_PASS" -alias "$ALIAS" >/dev/null 2>&1 \
  || fail "the keystore was created but cannot be re-opened with alias '$ALIAS'" 5

# --- single-line base64 for ANDROID_KEYSTORE_BASE64 ------------------------
if base64 -w0 "$KEYSTORE" >"$B64.tmp" 2>/dev/null && [ -s "$B64.tmp" ]; then
  mv "$B64.tmp" "$B64"
else
  rm -f "$B64.tmp"
  base64 "$KEYSTORE" | tr -d '\n' >"$B64"
fi
[ -s "$B64" ] || fail "failed to base64-encode the keystore" 6
chmod 600 "$KEYSTORE" "$B64"

cat <<EOF

== upload key ready
   keystore : $KEYSTORE
   base64   : $B64 ($(wc -c <"$B64" | tr -d ' ') bytes)
   alias    : $ALIAS
   password : $STORE_PASS   ($PASS_NOTE — store it in a password manager now)

== add the repository secrets (Settings -> Secrets and variables -> Actions)
   gh secret set ANDROID_KEYSTORE_BASE64 < "$B64"
   gh secret set ANDROID_KEYSTORE_PASSWORD --body '$STORE_PASS'
   gh secret set ANDROID_KEY_ALIAS --body '$ALIAS'
   # optional, only if the key password differs from the store password:
   # gh secret set ANDROID_KEY_PASSWORD --body '<key password>'

== next steps
   1. Back up $KEYSTORE somewhere safe (losing it needs a Play support ticket).
   2. Never commit it: *.jks / *.keystore / keystore.b64 are git-ignored, but keep it
      outside the repository anyway (this script refuses to write inside it).
   3. Build the bundle: gh workflow run build --ref appjet && gh run watch
   4. Upload build/play/IslandRoyale.aab (artifact ffo-play-aab) in Play Console and
      enrol in Play App Signing on the first upload — docs/PLAY_STORE.md section 5.
EOF
