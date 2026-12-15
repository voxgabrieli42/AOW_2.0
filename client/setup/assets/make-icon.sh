#!/usr/bin/env bash
# Makes assets/app.ico: a vermilion seal with 兵 ("war") in white, 16 to 256 px. Needs ImageMagick and a CJK font (WenQuanYi or Noto CJK).
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd); font=$(fc-list :lang=zh file | head -1 | cut -d: -f1)
[ -n "$font" ] || { echo "no CJK font found (apt install fonts-wqy-zenhei)"; exit 1; }
convert -size 256x256 xc:none -fill '#b22222' -draw 'roundrectangle 8,8 248,248 22,22' \
  -fill none -stroke '#ece1c7' -strokewidth 8 -draw 'roundrectangle 26,26 230,230 12,12' \
  -stroke none -fill '#ece1c7' -font "$font" -pointsize 170 -gravity center -annotate +0+4 '兵' \
  -define icon:auto-resize=256,64,48,32,16 "$here/app.ico"
echo "wrote $here/app.ico"
