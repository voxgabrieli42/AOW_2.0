#!/usr/bin/env bash
# Builds the mod folder Meitou loads: build/SolarSystem/ (copy it into the game's mods folder and enable it in the launcher).
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
: "${MeitouLib:?set MeitouLib to a MeitouClient build that has ModContext.Sky (see README.md)}"
out="$root/build/SolarSystem"
dotnet="${DOTNET:-$(command -v dotnet || echo "$HOME/.dotnet/dotnet")}"

rm -rf "$out"
mkdir -p "$out/data"
"$dotnet" build "$root/src/SolarSystem.Mod" -c Release -p:MeitouLib="$MeitouLib" -o "$root/build/bin" --nologo -v q
cp "$root/build/bin/SolarSystem.dll" "$root/build/bin/SolarSystem.Core.dll" "$out/"
cp "$root/mod/meitou.json" "$out/"
cp "$root/mod/data/system.json" "$out/data/"
python3 "$root/tools/empty_mod.py" "$out/SolarSystem.mod"
echo "$out"
