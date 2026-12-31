#!/usr/bin/env bash
# Runs the mod's presence end to end: a throwaway strategic server, and tools/meitou/Smoke with a Meitou server's world whose players it must see.
#   tools/meitou/presence.sh <folder with a Meitou build's MeitouClient.dll>      (a release zip, unpacked, will do)
# Needs tools/meitou/pack.sh run before, and npm ci in strategic-server. PORTS="dashboard map bridge" to use others.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
lib="$(cd "${1:?the folder with MeitouClient.dll}" && pwd)"
dotnet="${DOTNET:-$(command -v dotnet || echo "$HOME/.dotnet/dotnet")}"
read -r web map bridge <<< "${PORTS:-4096 4097 4098}"
data="$(mktemp -d)"; server=""
trap '[ -z "$server" ] || { kill "$server" 2>/dev/null; wait "$server" 2>/dev/null; } || true; rm -rf "$data"' EXIT # it saves its world before it goes

(cd "$root/strategic-server" && PORT=$web MAP_PORT=$map BRIDGE_PORT=$bridge DATA_DIR=$data FRESH=1 FRONTLINE=0 exec node src/server.js) > "$data/log" 2>&1 &
server=$!
for _ in $(seq 50); do curl -sf -m 2 "http://127.0.0.1:$map/v1/season" > /dev/null && break; sleep 0.2; done

AOW_BRIDGE_KEYFILE="$data/bridge.key" AOW_BRIDGE_PORT=$bridge AOW_MAP_API="http://127.0.0.1:$map" \
  "$dotnet" run --project "$root/tools/meitou/Smoke" -c Release -p:MeitouLib="$lib"
