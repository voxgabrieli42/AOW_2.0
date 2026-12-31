#!/usr/bin/env bash
# The mod on a real Meitou server with a real joined game, neither with a window: a player lists the nations, joins one, is refused an order
# above their rank (at the door, with the reason), asks for the court and the war tables; the server saves, starts again from the save, and the player is still of that nation.
#   tools/meitou/live.sh <folder with MeitouClient> <Kenshi install>      (a Linux release zip, unpacked; the install is only read)
# Needs tools/meitou/pack.sh run before, about 4.5 GB of free memory and five minutes. PORTS="game rcon" to use others.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
game="$(cd "${1:?the folder with MeitouClient}" && pwd)/MeitouClient"
install="$(cd "${2:?the Kenshi install}" && pwd)"
read -r port rcon <<< "${PORTS:-4085 4086}"
free="$(awk '/MemAvailable/ { print int($2 / 1024) }' /proc/meminfo)"
[ "$free" -ge 4500 ] || { echo "only $free MB of memory free: a server and a game take 4500"; exit 1; }

t="$(mktemp -d)"; server=""; player=""
stop() { for p in $player $server; do kill "$p" 2>/dev/null && wait "$p" 2>/dev/null || true; done; player=""; server=""; }
trap 'stop; [ -n "${KEEP:-}" ] && echo "logs: $t" || rm -rf "$t"' EXIT

# An install of links with a mods folder of its own, so nothing is written into the real one. The strategic days run fast.
mkdir -p "$t/kenshi/mods" "$t/server" "$t/player" "$t/ask"
for f in "$install"/*; do [ "$(basename "$f")" = mods ] || ln -s "$f" "$t/kenshi/"; done
cp -r "$root/build/ArtOfWar" "$t/kenshi/mods/"
sed -i 's/"daysPerGameHour": 1,/"daysPerGameHour": 60,/' "$t/kenshi/mods/ArtOfWar/artofwar.json"
printf 'ArtOfWar.mod\r\n' > "$t/mods.cfg"
password="$(head -c 24 /dev/urandom | od -An -tx1 | tr -d ' \n')"
common=(--no-gpu --transport tcp --no-steam-online --mods-cfg "$t/mods.cfg")

wait_for() { for _ in $(seq 100); do grep -q "$1" "$2" && return 0; sleep 3; done; echo "never saw \"$1\""; tail -20 "$2"; exit 1; }
serve() {
  (cd "$t/server" && KENSHI_PATH="$t/kenshi" MEITOU_DATA_DIR="$t/server" MEITOU_RCON_PASSWORD="$password" \
    exec "$game" --server --listen "$port" --rcon-port "$rcon" --player-mode clans --max-players 2 --nav-prebake none "${common[@]}" "$@") > "$t/server.log" 2>&1 &
  server=$!
  wait_for "hub       listening" "$t/server.log"
}
join() {
  rm -f "$t/ask/"*
  (cd "$t/player" && KENSHI_PATH="$t/kenshi" MEITOU_DATA_DIR="$t/player" \
    exec "$game" --connect "127.0.0.1:$port" --player-id Ana --low-end --texture-quality 4 --control-dir "$t/ask" "${common[@]}") > "$t/player.log" 2>&1 &
  player=$!
  wait_for "no-gpu    world ready" "$t/player.log"
  sleep 8
}
n=0
say() { n=$((n + 1)); echo "$n $1" >> "$t/ask/cmd"; sleep 4; }
heard() { grep -qF "$1" "$t/player.log" && echo "ok   $2" || { echo "FAIL $2"; failed=1; }; }
failed=0

serve --new-game
join
say "nation"; heard "You serve no nation" "a joined game sees the server's nations"
say "nation join 1"; heard "You now serve" "the player joins one, and is told so"
say "nation"; heard "You are Ana, member of" "and sees their place in it"
say "nation order raise_army amount=10"; heard "relations Refused:" "an order above their rank is refused"
say "nation order set_law offence=theft punishment=banish"; heard "Refused: only the ruler writes law" "a recruit's order of law is turned away at the door, with its reason"
say "nation court"; heard "The court of" "the court is listed to the player"
say "nation table"; heard "ar table" "the war tables are asked for, and answered"
say "nation found The Red Sun"; heard "A nation is founded from your own town" "and a nation is not founded without a town"

python3 -I - "$rcon" "$password" "save live" <<'P'
import socket, struct, sys
s = socket.create_connection(("127.0.0.1", int(sys.argv[1])), 60)
def ask(i, kind, body):
    body = body.encode() + b"\0\0"
    s.sendall(struct.pack("<iii", len(body) + 8, i, kind) + body)
    return s.recv(struct.unpack("<i", s.recv(4, socket.MSG_WAITALL))[0], socket.MSG_WAITALL)
ask(1, 3, sys.argv[2])
ask(2, 2, sys.argv[3])
P
for _ in $(seq 20); do [ -d "$t/server/save/live/meitou-mods" ] && break; sleep 1; done
sleep 3
stop
serve --load "$t/server/save/live"
join
say "nation"; heard "You are Ana, member of" "after the server starts again from its save they are still of that nation"
say "nation leave"; heard "You left the service of" "and can leave it"
grep -hE "a request of .* failed|could not be read" "$t/server.log" && failed=1
exit $failed
