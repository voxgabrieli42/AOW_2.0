#!/bin/sh
# Tests the Linux setup on this machine, in a throwaway HOME, against a local imitation of GitHub (release lists and zips on 127.0.0.1).
# Usage: client/setup/linux/test.sh <Meitou-X.Y.Z-linux-x64.zip> <ArtOfWarOnline-X.Y.Z-linux-x64.zip>
#   (any zips with one top folder holding MeitouClient / ArtOfWarOnline will do)
# test-distros.sh runs the same setup in Docker on Ubuntu, Debian, Fedora, Rocky, Arch, openSUSE and Alpine.
set -u
here=$(cd "$(dirname "$0")" && pwd); t=$(mktemp -d); port=$((20000 + $(od -An -N2 -tu2 /dev/urandom) % 20000)); fail=0
trap 'kill $srv 2>/dev/null; rm -rf "$t"' EXIT
"$here/build.sh" "$t/setup.sh" > /dev/null
mv=$(basename "$1" | sed 's/^Meitou-\(.*\)-linux-x64.zip$/\1/'); cv=$(basename "$2" | sed 's/^ArtOfWarOnline-\(.*\)-linux-x64.zip$/\1/')
mkdir -p "$t/web"; cp "$1" "$2" "$t/web/"; u="http://127.0.0.1:$port"
list() { # list tag asset digest
  printf '[{"url":"https://api.github.com/r/1","tag_name":"%s-nightly.1","prerelease":true,"draft":false,"assets":[{"url":"https://api.github.com/a/0","name":"%s","digest":"sha256:0","browser_download_url":"%s/nope"}]},' "$1" "$2" "$u"
  printf '{"url":"https://api.github.com/r/2","tag_name":"%s","prerelease":false,"draft":false,"body":"{\\"url\\": \\"x\\"}","assets":[{"url":"https://api.github.com/a/1","name":"%s","uploader":{"login":"b","url":"https://api.github.com/users/b"},"digest":"%s","browser_download_url":"%s/%s"}]}]' "$1" "$2" "$3" "$u" "$2"
}
list "v$mv" "Meitou-$mv-linux-x64.zip" "sha256:$(sha256sum "$1" | cut -d' ' -f1)" > "$t/web/m.json"
list "v$mv" "Meitou-$mv-linux-x64.zip" "sha256:$(printf '0%.0s' $(seq 64))" > "$t/web/bad.json"
list "client-v$cv" "ArtOfWarOnline-$cv-linux-x64.zip" "sha256:$(sha256sum "$2" | cut -d' ' -f1)" > "$t/web/c.json"
(cd "$t/web" && exec python3 -m http.server "$port" --bind 127.0.0.1 > /dev/null 2>&1) & srv=$!; sleep 1
check() { if eval "$2"; then echo "ok   $1"; else echo "FAIL $1"; eval "${3:-true}"; fail=1; fi; }
H="$t/home"; k="$H/Juegos de Ángel/SteamLibrary/steamapps/common/Kenshi"; mkdir -p "$H/.local/share/Steam/steamapps" "$k/data"; echo x > "$k/kenshi_x64.exe"
printf '"libraryfolders"\n{\n\t"1"\n\t{\n\t\t"path"\t\t"%s"\n\t}\n}\n' "$H/Juegos de Ángel/SteamLibrary" > "$H/.local/share/Steam/steamapps/libraryfolders.vdf"
cp -r "$k" "$t/kenshi-before"
run() { env -i PATH="$PATH" HOME="$H" AOW_FAKE_ROOT="$t/pkgs" AOW_MEITOU_RELEASES="${M:-$u/m.json}" AOW_CLIENT_RELEASES="$u/c.json" sh "$t/setup.sh" --yes --no-launch "$@" < /dev/null > "$t/out" 2>&1; }
d="$H/.local/share/ArtOfWarOnline"
mv "$H/.local/share/Steam" "$t/steam"
check "without Kenshi it stops and says so" '! run && grep -q "Kenshi is needed" "$t/out"' 'cat "$t/out"'
mv "$t/steam" "$H/.local/share/Steam"
check "a download that fails its checksum is refused" '! M=$u/bad.json run && grep -q "checksum" "$t/out" && [ ! -e "$d/meitou/$mv" ]' 'cat "$t/out"'
check "it installs, finding Kenshi in a second Steam library with an accent" 'run && grep -q "Ángel" "$t/out"' 'cat "$t/out"'
check "the newest stable Meitou, unpacked, runnable" '[ -x "$d/meitou/$mv/MeitouClient" ] && [ ! -e "$d/meitou/$mv-nightly.1" ]'
check "current.json in the client's format" 'grep -q "\"version\": \"$mv\"" "$d/meitou/current.json" && grep -q "\"rid\": \"linux-x64\"" "$d/meitou/current.json" && grep -q "\"exe\": \"MeitouClient\"" "$d/meitou/current.json"' 'cat "$d/meitou/current.json"'
check "meitou.local.json names Kenshi" 'grep -q "Ángel/SteamLibrary/steamapps/common/Kenshi\"" "$d/meitou/$mv/meitou.local.json"' 'cat "$d/meitou/$mv/meitou.local.json"'
check "the client is in client/ and runnable" '[ -x "$d/client/ArtOfWarOnline" ]'
check "menu entry with the link handler, icon, command" 'grep -q "^MimeType=x-scheme-handler/artofwar;" "$H/.local/share/applications/art-of-war-online.desktop" && [ -s "$H/.local/share/icons/hicolor/256x256/apps/art-of-war-online.png" ] && [ -x "$H/.local/bin/artofwar-online" ]'
check "the icon is a real PNG" 'head -c 8 "$H/.local/share/icons/hicolor/256x256/apps/art-of-war-online.png" | od -An -c | grep -q "P   N   G"'
check "Kenshi itself is not changed" 'diff -r "$t/kenshi-before" "$k"'
check "nothing temporary is left" '! find "$d" -name "*.unpacking" -o -name downloads | grep -q .'
echo keep > "$d/client-settings.json"; cp -r "$d" "$t/once"
check "running it again downloads nothing and changes nothing" 'run && grep -q "already installed" "$t/out" && diff -r "$t/once/meitou" "$d/meitou" && diff -r "$t/once/client" "$d/client" && [ "$(cat "$d/client-settings.json")" = keep ]' 'cat "$t/out"'
kill $srv; sleep 0.3
check "offline it fails with a plain message" '! run && grep -q "could not reach GitHub" "$t/out"' 'cat "$t/out"'
mkdir -p "$d-Game/mods/Some"; echo x > "$d-Game/mods/Some/Some.mod"; ln -s "$k/data" "$d-Game/data" # what the client makes for a server with mods
check "uninstall removes it all but leaves Kenshi" 'run --uninstall && [ ! -e "$d" ] && [ ! -e "$d-Game" ] && [ ! -e "$H/.local/share/applications/art-of-war-online.desktop" ] && [ ! -e "$H/.local/bin/artofwar-online" ] && diff -r "$t/kenshi-before" "$k"' 'cat "$t/out"'
[ "$fail" = 0 ] && echo "all good" || exit 1
