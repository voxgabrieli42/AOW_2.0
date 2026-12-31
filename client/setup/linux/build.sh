#!/bin/sh
# Builds ArtOfWarOnline-Setup.sh (the Linux setup, one file) from setup.sh.in: the version and the icon go inside.
# Usage: client/setup/linux/build.sh [output, default ./ArtOfWarOnline-Setup.sh]   (SETUP_VERSION sets the version)
set -eu
here=$(cd "$(dirname "$0")" && pwd); out=${1:-ArtOfWarOnline-Setup.sh}
base64 -w 76 "$here/icon.png" > "$out.icon"
awk -v v="${SETUP_VERSION:-0.1.0}" -v icon="$out.icon" '
  /@ICON@/ { while ((getline l < icon) > 0) print l; next }
  { gsub(/@VERSION@/, v); print }' "$here/setup.sh.in" > "$out"
rm -f "$out.icon"; chmod +x "$out"; sh -n "$out"
echo "ready: $out ($(wc -c < "$out") bytes)"
