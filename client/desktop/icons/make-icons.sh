#!/usr/bin/env bash
# Makes the 名刀 (Meitou) app icon from the SVGs here: icon.ico (16 to 256 px) and icon.png (512 px) for the client,
# and the copies the setups embed (client/setup/assets/app.ico, client/setup/linux/icon.png).
# Needs rsvg-convert (apt install librsvg2-bin) and ImageMagick.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd); setup="$here/../../setup"
t=$(mktemp -d); trap 'rm -rf "$t"' EXIT
png() { rsvg-convert -w "$2" -h "$2" "$here/$1" -o "$t/$2.png"; }
png icon-16.svg 16; png icon-small.svg 24; png icon-small.svg 32; for s in 48 64 128 256 512; do png icon.svg $s; done
convert "$t/16.png" "$t/24.png" "$t/32.png" "$t/48.png" "$t/64.png" "$t/128.png" "$t/256.png" "$here/icon.ico"
cp "$t/512.png" "$here/icon.png"
cp "$here/icon.ico" "$setup/assets/app.ico"; cp "$t/256.png" "$setup/linux/icon.png"
echo "wrote $here/icon.ico, $here/icon.png, $setup/assets/app.ico, $setup/linux/icon.png"
