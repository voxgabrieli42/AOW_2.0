#!/usr/bin/env bash
# Remakes assets/app.ico (and linux/icon.png): the 名刀 (Meitou) seal shared with the client, from client/desktop/icons.
set -euo pipefail
exec "$(cd "$(dirname "$0")" && pwd)/../../desktop/icons/make-icons.sh"
