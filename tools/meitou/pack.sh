#!/usr/bin/env bash
# Builds the folder MeitouClient loads as a mod: build/ArtOfWar/ (copy it into the game's mods folder and enable it in the launcher).
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
out="$root/build/ArtOfWar"
bin="$root/build/meitou-bin"
dotnet="${DOTNET:-$(command -v dotnet || echo "$HOME/.dotnet/dotnet")}"

rm -rf "$out" "$bin"
mkdir -p "$out"
"$dotnet" build "$root/src/ArtOfWar.Meitou" -c Release -o "$bin" --nologo -v q
cp "$bin/ArtOfWar.Core.dll" "$bin/ArtOfWar.Bridge.dll" "$bin/ArtOfWar.Meitou.dll" "$out/"
cp "$root/src/ArtOfWar.Meitou/mod/meitou.json" "$root/src/ArtOfWar.Meitou/mod/artofwar.json" "$root/src/ArtOfWar.Meitou/mod/border.png" \
  "$root/src/ArtOfWar.Meitou/mod/ui-theme.json" "$root/src/ArtOfWar.Meitou/mod/tips.txt" "$root/src/ArtOfWar.Meitou/LICENSE" "$out/"
cp -r "$root/src/ArtOfWar.Meitou/mod/ui" "$out/" # the pictures and the brush characters of the war window (tools/meitou/theme)
cp -r "$root/src/ArtOfWar.Meitou/mod/scripts" "$out/" # the KenshiLua magistrate (scripts/init/magistrate.lua)
python3 "$root/tools/meitou/empty_mod.py" "$out/ArtOfWar.mod"
echo "$out"
