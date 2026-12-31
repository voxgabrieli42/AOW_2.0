#!/usr/bin/env bash
# Builds ArtOfWarOnline-Setup.exe: one static Windows .exe (MinGW-w64, posix threads), nothing to install to run it.
# Usage: client/setup/build.sh [output, default ~/kenshi-download/ArtOfWarOnline-Setup.exe] [client zip to bundle, optional]
# The bundled client zip (ArtOfWarOnline-<v>-win-x64.zip, one top folder with ArtOfWarOnline.exe) is only used when GitHub has no client-v* release.
# Needs: x86_64-w64-mingw32-g++ (posix), x86_64-w64-mingw32-windres; ImageMagick only to remake assets/app.ico.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd); out=${1:-$HOME/kenshi-download/ArtOfWarOnline-Setup.exe}; bundle=${2:-}
version=${SETUP_VERSION:-0.1.0}
t=$(mktemp -d); trap 'rm -rf "$t"' EXIT; mkdir -p "$(dirname "$out")"
[ -f "$here/assets/app.ico" ] || "$here/assets/make-icon.sh"
cp "$here/assets/app.ico" "$here/app.manifest" "$t/"
{ echo '1 ICON "app.ico"'; echo '1 24 "app.manifest"'
  [ -n "$bundle" ] && { cp "$bundle" "$t/client.zip"; echo '300 10 "client.zip"'; }
  cat <<RC
1 VERSIONINFO FILEVERSION ${version//./,},0 PRODUCTVERSION ${version//./,},0
BEGIN BLOCK "StringFileInfo" BEGIN BLOCK "040904b0" BEGIN
  VALUE "CompanyName", "Art Of War Online"
  VALUE "FileDescription", "Kenshi: Art Of War Online Setup (powered by Meitou)"
  VALUE "FileVersion", "$version"
  VALUE "ProductName", "Kenshi: Art Of War Online"
  VALUE "ProductVersion", "$version"
  VALUE "OriginalFilename", "ArtOfWarOnline-Setup.exe"
END END BLOCK "VarFileInfo" BEGIN VALUE "Translation", 0x409, 1200 END END
RC
} > "$t/app.rc"
( cd "$t" && x86_64-w64-mingw32-windres app.rc -O coff -o app.o )
x86_64-w64-mingw32-gcc -O2 -c -w -DMINIZ_NO_STDIO -DMINIZ_NO_TIME -D_LARGEFILE64_SOURCE -o "$t/miniz.o" "$here/third_party/miniz/miniz.c"
x86_64-w64-mingw32-g++ -std=c++20 -O2 -s -static -municode -mwindows -Wall -Wextra -Wno-missing-field-initializers -Wno-cast-function-type \
  -DSETUP_VERSION="\"$version\"" -DMINIZ_NO_STDIO -DMINIZ_NO_TIME -D_WIN32_WINNT=0x0A00 -I"$here/third_party/miniz" \
  -o "$out" "$here/setup.cpp" "$t/miniz.o" "$t/app.o" \
  -lwinhttp -lbcrypt -lole32 -lshell32 -luuid -lmsimg32 -lgdi32 -luser32 -ladvapi32 -lcomctl32
echo "ready: $out ($(stat -c %s "$out") bytes)"
