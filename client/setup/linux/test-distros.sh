#!/bin/sh
# Runs the Linux setup in Docker on several distributions, against a local imitation of GitHub (see test.sh), as root in the container.
# Ubuntu images install their packages for real (then every library must resolve and Meitou must start); the others only record the
# package command (AOW_FAKE_ROOT), because their mirrors may be out of reach; Alpine (musl) must refuse.
# Usage: client/setup/linux/test-distros.sh <Meitou-X.Y.Z-linux-x64.zip> <ArtOfWarOnline-X.Y.Z-linux-x64.zip>   (needs docker, busybox-static)
set -u
here=$(cd "$(dirname "$0")" && pwd); t=$(mktemp -d); port=$((20000 + $(od -An -N2 -tu2 /dev/urandom) % 20000)); fail=0
trap 'kill $srv 2>/dev/null; rm -rf "$t"' EXIT
"$here/build.sh" "$t/setup.sh" > /dev/null
mv=$(basename "$1" | sed 's/^Meitou-\(.*\)-linux-x64.zip$/\1/'); cv=$(basename "$2" | sed 's/^ArtOfWarOnline-\(.*\)-linux-x64.zip$/\1/')
mkdir -p "$t/web" "$t/bb"; cp "$1" "$2" "$t/web/"; u="http://127.0.0.1:$port"
cp "$(command -v busybox)" "$t/bb/"; for a in wget unzip awk find; do ln -s busybox "$t/bb/$a"; done # only used where the image lacks them
printf '[{"url":"https://api.github.com/r/2","tag_name":"v%s","prerelease":false,"draft":false,"assets":[{"url":"https://api.github.com/a/1","name":"Meitou-%s-linux-x64.zip","digest":"sha256:%s","browser_download_url":"%s/%s"}]}]' "$mv" "$mv" "$(sha256sum "$1" | cut -d' ' -f1)" "$u" "$(basename "$1")" > "$t/web/m.json"
printf '[{"url":"https://api.github.com/r/3","tag_name":"client-v%s","prerelease":false,"draft":false,"assets":[{"url":"https://api.github.com/a/2","name":"ArtOfWarOnline-%s-linux-x64.zip","digest":"sha256:%s","browser_download_url":"%s/%s"}]}]' "$cv" "$cv" "$(sha256sum "$2" | cut -d' ' -f1)" "$u" "$(basename "$2")" > "$t/web/c.json"
(cd "$t/web" && exec python3 -m http.server "$port" --bind 127.0.0.1 > /dev/null 2>&1) & srv=$!; sleep 1
cat > "$t/inner.sh" <<IN
export HOME=/home/player PATH="\$PATH:/opt/bb" AOW_MEITOU_RELEASES=$u/m.json AOW_CLIENT_RELEASES=$u/c.json
mkdir -p "\$HOME/.local/share/Steam/steamapps/common/Kenshi/data"; echo x > "\$HOME/.local/share/Steam/steamapps/common/Kenshi/kenshi_x64.exe"
[ "\$MODE" = real ] || export AOW_FAKE_ROOT=/tmp/pkgs.log
sh /opt/setup.sh --yes --no-launch; rc=\$?; echo "== rc=\$rc"
d=\$HOME/.local/share/ArtOfWarOnline
if [ "\$MODE" = real ] && [ \$rc = 0 ]; then
  for f in \$d/client/ArtOfWarOnline \$d/meitou/*/MeitouClient \$d/meitou/*/libglfw.so.3 \$d/meitou/*/libopenal.so \$d/meitou/*/libcoreclr.so; do ldd \$f | grep "not found" && echo "== missing"; done
  (cd \$d/meitou/$mv && DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 timeout 60 ./MeitouClient --help | grep -q "boots into the world") && echo "== meitou starts"
fi
IN
one() { # image mode expectation
  docker run --rm --network host -e MODE="$2" -v "$t/setup.sh:/opt/setup.sh:ro" -v "$t/inner.sh:/opt/inner.sh:ro" -v "$t/bb:/opt/bb:ro" "$1" sh /opt/inner.sh > "$t/out" 2>&1
  case "$3" in
    refuse) grep -q "musl libc" "$t/out" && grep -q "== rc=1" "$t/out" ;;
    fake) grep -q "== rc=0" "$t/out" && grep -q "would run:" "$t/out" ;;
    real) grep -q "== rc=0" "$t/out" && ! grep -q "== missing" "$t/out" && grep -q "== meitou starts" "$t/out" && grep -q "every library is there" "$t/out" ;;
  esac && echo "ok   $1 ($3)" || { echo "FAIL $1 ($3)"; sed 's/\x1b\[[0-9;]*m//g' "$t/out" | grep -v "^\s*[#0-9.%]" | tail -15; fail=1; }
}
one ubuntu:24.04 real real; one ubuntu:22.04 real real
for i in debian:12 fedora:41 rockylinux:9 archlinux:latest opensuse/tumbleweed opensuse/leap:15.6; do one "$i" fake fake; done
one alpine:3.20 fake refuse
[ "$fail" = 0 ] && echo "all good" || exit 1
