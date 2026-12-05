#!/usr/bin/env bash
# Generates the Google Play graphic assets and Android launcher icons from the
# project's own SVG art (no third-party or trademarked imagery).
#
#   ./scripts/make-store-assets.sh
#
# Outputs:
#   game/play/icon-192.png                        legacy launcher icon
#   game/play/icon-adaptive-foreground-432.png    adaptive icon foreground
#   game/play/icon-adaptive-background-432.png    adaptive icon background
#   play/assets/icon-512.png                      Play listing icon (512x512)
#   play/assets/feature-graphic-1024x500.png      Play feature graphic
#
# Screenshots cannot be generated headlessly (they need the running game);
# capture at least two phone screenshots on a device before submitting.
set -euo pipefail

cd "$(dirname "$0")/.."

BOLD=/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf
[ -f "$BOLD" ] || BOLD=$(fc-match -f '%{file}' 'sans:bold' | head -1)

mkdir -p game/play play/assets

render_icon() {
  local src="$1" size="$2" out="$3" bg="$4"
  if [ -n "$bg" ]; then
    convert -background none "$src" -resize "${size}x${size}" \
      -background "$bg" -flatten -define png:color-type=6 "$out"
  else
    convert -background none "$src" -resize "${size}x${size}" \
      -define png:color-type=6 "$out"
  fi
}

echo "== launcher icons"
render_icon game/icon.svg 192 game/play/icon-192.png "#101820"
render_icon game/play/icon-foreground.svg 432 game/play/icon-adaptive-foreground-432.png ""
render_icon game/play/icon-background.svg 432 game/play/icon-adaptive-background-432.png ""

echo "== Play listing icon (512x512)"
render_icon game/icon.svg 512 play/assets/icon-512.png "#101820"

echo "== Play feature graphic (1024x500)"
convert -size 1024x500 gradient:'#0a1626-#2f6f52' \
  -fill '#f5b83d' -draw "circle 812,140 812,90" \
  -fill '#1d4a37' -draw "polygon 0,352 190,168 372,352" \
  -fill '#245a41' -draw "polygon 250,360 452,186 660,360" \
  -fill '#1b4634' -draw "polygon 600,360 812,176 1024,360" \
  -fill '#123122' -draw "rectangle 0,352 1024,500" \
  -fill 'rgba(4,10,18,0.58)' -draw "roundrectangle 70,120 954,380 30,30" \
  -font "$BOLD" -pointsize 74 -fill '#ffffff' -gravity center \
  -annotate +0-30 "ISLAND ROYALE" \
  -font "$BOLD" -pointsize 27 -fill '#c9e6d6' \
  -annotate +0+44 "50-PLAYER ONLINE BATTLE ROYALE" \
  -flatten -define png:color-type=2 play/assets/feature-graphic-1024x500.png

echo "== verifying dimensions"
check() {
  local want="$1" file="$2"
  local got
  got=$(identify -format '%wx%h' "$file")
  if [ "$got" != "$want" ]; then
    echo "ERROR: $file is $got, expected $want" >&2
    exit 1
  fi
  printf '  %-46s %s\n' "$file" "$got"
}
check 192x192 game/play/icon-192.png
check 432x432 game/play/icon-adaptive-foreground-432.png
check 432x432 game/play/icon-adaptive-background-432.png
check 512x512 play/assets/icon-512.png
check 1024x500 play/assets/feature-graphic-1024x500.png

echo "== done"
