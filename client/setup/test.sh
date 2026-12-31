#!/usr/bin/env bash
# Tests the setup under Wine against a local imitation of GitHub (release lists and zips on 127.0.0.1) and of a Steam install of Kenshi
# in a second library, in a folder with spaces and accents. Usage: client/setup/test.sh [setup.exe]
set -euo pipefail
[ -n "${XDG_RUNTIME_DIR:-}" ] || { export XDG_RUNTIME_DIR=/tmp/xdg-$(id -u); mkdir -p -m 700 "$XDG_RUNTIME_DIR"; } # Wine aborts without one
export LC_ALL=C.UTF-8 # Wine reads Unix file names as UTF-8 only in a UTF-8 locale
exe=$(realpath "${1:-$HOME/kenshi-download/ArtOfWarOnline-Setup.exe}"); here=$(cd "$(dirname "$0")" && pwd)
t=$(mktemp -d); export WINEPREFIX="$t/wine" WINEDEBUG=-all DISPLAY= ; unset http_proxy https_proxy HTTP_PROXY HTTPS_PROXY no_proxy NO_PROXY
port=$((20000 + RANDOM % 20000)); srv=; trap 'kill $srv 2>/dev/null || true; wineserver -k 2>/dev/null || true; rm -rf "$t"' EXIT
fail=0; check() { if eval "$2"; then echo "ok   $1"; else echo "FAIL $1"; eval "${3:-true}"; fail=1; fi; }
wineboot -i > /dev/null 2>&1; c="$WINEPREFIX/drive_c"

# GitHub, imitated: Meitou 0.20.0 (stable), 0.21.0-nightly (pre-release, must be skipped), a launcher release; the client 1.2.0
w="$t/web"; mkdir -p "$w" "$t/src"
printf 'int main(){return 0;}\n' > "$t/src/a.c"; x86_64-w64-mingw32-gcc -o "$t/src/game.exe" "$t/src/a.c"
mkdir -p "$t/src/Meitou-0.20.0/data" "$t/src/ArtOfWarOnline-1.2.0-win-x64"
cp "$t/src/game.exe" "$t/src/Meitou-0.20.0/MeitouClient.exe"; echo shader > "$t/src/Meitou-0.20.0/data/sky.spv"
echo '{"runtimeOptions":{"tfm":"net11.0","includedFrameworks":[{"name":"Microsoft.NETCore.App","version":"11.0.0"}]}}' > "$t/src/Meitou-0.20.0/MeitouClient.runtimeconfig.json"
cp "$t/src/game.exe" "$t/src/ArtOfWarOnline-1.2.0-win-x64/ArtOfWarOnline.exe"; echo '{}' > "$t/src/ArtOfWarOnline-1.2.0-win-x64/resources.json"
(cd "$t/src" && zip -qr "$w/Meitou-0.20.0-win-x64.zip" Meitou-0.20.0 && zip -qr "$w/ArtOfWarOnline-1.2.0-win-x64.zip" ArtOfWarOnline-1.2.0-win-x64)
sha() { sha256sum "$1" | cut -d' ' -f1; }
u="http://127.0.0.1:$port"
meitou_list() { cat <<J
[{"tag_name":"v0.21.0-nightly.20261214","prerelease":true,"draft":false,"assets":[{"name":"Meitou-0.21.0-nightly.20261214-win-x64.zip","browser_download_url":"$u/nope.zip","size":1}]},
 {"tag_name":"launcher-v1.4.0","prerelease":false,"draft":false,"assets":[{"name":"MeitouLauncher-win-x64-Setup.exe","browser_download_url":"$u/nope.exe","size":1}]},
 {"tag_name":"v0.20.0","prerelease":false,"draft":false,"body":"caf\u00e9 \ud83d\udde1 \"quoted\"","assets":[{"name":"Meitou-0.20.0-linux-x64.zip","browser_download_url":"$u/nope.zip","size":1},
   {"name":"Meitou-0.20.0-win-x64.zip","browser_download_url":"$u/Meitou-0.20.0-win-x64.zip","digest":"sha256:$1","size":$(stat -c %s "$w/Meitou-0.20.0-win-x64.zip")}]},
 {"tag_name":"v0.19.3","prerelease":false,"draft":false,"assets":[{"name":"Meitou-0.19.3-win-x64.zip","browser_download_url":"$u/nope.zip","size":1}]}]
J
}
meitou_list "$(sha "$w/Meitou-0.20.0-win-x64.zip")" > "$w/meitou.json"; meitou_list 0000 > "$w/meitou-bad.json"
echo "[{\"tag_name\":\"client-v1.2.0\",\"prerelease\":false,\"draft\":false,\"assets\":[{\"name\":\"ArtOfWarOnline-1.2.0-win-x64.zip\",\"browser_download_url\":\"$u/ArtOfWarOnline-1.2.0-win-x64.zip\",\"digest\":\"sha256:$(sha "$w/ArtOfWarOnline-1.2.0-win-x64.zip")\"}]}]" > "$w/client.json"
echo "[]" > "$w/none.json"
(cd "$w" && exec python3 -m http.server "$port" --bind 127.0.0.1 > /dev/null 2>&1) & srv=$!; sleep 1
export AOW_MEITOU_RELEASES="$u/meitou.json" AOW_CLIENT_RELEASES="$u/client.json"
run() { wine "$exe" "$@" 2>/dev/null | tr -d '\r'; }

# Kenshi in a second Steam library
k="$c/Juegos de Ángel/SteamLibrary/steamapps/common/Kenshi"; steam="$c/Program Files (x86)/Steam"
mkdir -p "$steam/steamapps" "$k/data"; echo game > "$k/kenshi_x64.exe"; printf 'gamedata.base\r\n' > "$k/data/mods.cfg"; cp -r "$k" "$t/kenshi-before"
printf '"libraryfolders"\n{\n "0" { "path"  "C:\\\\Program Files (x86)\\\\Steam" }\n "1" { "path"  "C:\\\\Juegos de Ángel\\\\SteamLibrary" }\n}\n' > "$steam/steamapps/libraryfolders.vdf"
check "without Kenshi it says so" '! run --silent --no-launch > "$t/o" && grep -q "Kenshi was not found" "$t/o"' 'cat "$t/o"'
wine reg add 'HKCU\Software\Valve\Steam' /v SteamPath /d 'c:/program files (x86)/steam' /f > /dev/null 2>&1

home=$(find "$c/users" -maxdepth 4 -type d -path '*AppData/Local' | head -1)/ArtOfWarOnline
AOW_MEITOU_RELEASES="$u/meitou-bad.json" run --silent --no-launch > "$t/o" || true
check "a download that fails its checksum is refused and left nowhere" 'grep -q "checksum" "$t/o" && [ ! -e "$home/meitou/0.20.0" ] && ! find "$home" -name "*.part" | grep -q .' 'cat "$t/o"'
check "it installs, finding Kenshi in the second library" 'run --silent --no-launch > "$t/o" && grep -q "installed in" "$t/o" && grep -q "Ángel" "$t/o"' 'cat "$t/o"'
check "the newest stable Meitou, not the nightly or the launcher" '[ -f "$home/meitou/0.20.0/MeitouClient.exe" ] && [ -f "$home/meitou/0.20.0/data/sky.spv" ] && [ ! -e "$home/meitou/0.21.0-nightly.20261214" ]' 'find "$home"'
check "current.json in the client's format" 'node -e "const j=JSON.parse(require(\"fs\").readFileSync(process.argv[1]));process.exit(j.version===\"0.20.0\"&&j.tag===\"v0.20.0\"&&j.rid===\"win-x64\"&&j.exe===\"MeitouClient.exe\"?0:1)" "$home/meitou/current.json"' 'cat "$home/meitou/current.json"'
check "meitou.local.json names Kenshi" 'node -e "const j=JSON.parse(require(\"fs\").readFileSync(process.argv[1]));process.exit(/Ángel.*Kenshi$/.test(j.kenshiPath)?0:1)" "$home/meitou/0.20.0/meitou.local.json"' 'cat "$home/meitou/0.20.0/meitou.local.json"'
check ".NET is not needed by a self-contained build" 'grep -q "self-contained" "$t/o"' 'cat "$t/o"'
check "the client is in client/" '[ -f "$home/client/ArtOfWarOnline.exe" ] && [ -f "$home/client/resources.json" ]' 'find "$home"'
check "shortcuts on the desktop and in the Start menu" 'find "$c/users" -name "Kenshi - Art Of War Online.lnk" | grep -q Desktop && find "$c/users" -path "*Programs/Kenshi - Art Of War Online/*" -name "*.lnk" | grep -q Uninstall'
check "an uninstall entry in Windows' list" 'wine reg query "HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\ArtOfWarOnline" /v UninstallString 2>/dev/null | grep -q -- --uninstall'
check "Kenshi itself is not changed" 'diff -r "$t/kenshi-before" "$k"'
check "nothing temporary is left" '! find "$home" -name "*.part" -o -name "*.unpacking" -o -name downloads | grep -q .'
echo "keep" > "$home/client-settings.json"; cp -r "$home" "$t/once"
check "running it again is quick and changes nothing" 'run --silent --no-launch > /dev/null && diff -r "$t/once/meitou" "$home/meitou" && diff -r "$t/once/client" "$home/client" && [ "$(cat "$home/client-settings.json")" = keep ]'
check "without a client release, Meitou still installs and it says so" 'AOW_CLIENT_RELEASES="$u/none.json" run --silent --no-launch > "$t/o" && grep -q "no client release yet" "$t/o"' 'cat "$t/o"'
kill $srv; sleep 0.5
check "offline it fails with a plain message" '! run --silent --no-launch > "$t/o" && grep -qi "could not reach" "$t/o"' 'cat "$t/o"'
# What the client makes for a server with mods: a folder with links to Kenshi (junctions; Wine takes a Unix link to a folder for one)
mkdir -p "$home-Game/mods/Some"; echo x > "$home-Game/mods/Some/Some.mod"; chmod -w "$home-Game/mods/Some/Some.mod"; ln -s "$k/data" "$home-Game/data"
run --uninstall --silent > "$t/o" || true
check "uninstall removes the folder" '[ ! -e "$home" ]' 'cat "$t/o"; find "$home" | head'
check "uninstall removes the shortcuts and the entry" '! find "$c/users" -name "Kenshi - Art Of War Online*" ! -name "*.desktop" | grep -q . && ! wine reg query "HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\ArtOfWarOnline" > /dev/null 2>&1' 'find "$c/users" -name "Kenshi - Art Of War Online*"'
check "uninstall removes the server's mods" '[ ! -e "$home-Game/mods" ]' 'find "$home-Game"'
check "uninstall leaves Kenshi, also behind the links" 'diff -r "$t/kenshi-before" "$k"'
[ "$fail" = 0 ] && echo "all good" || exit 1
