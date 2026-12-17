#!/usr/bin/env bash
# The beta server, in one go: installs what it needs under this user, starts its programs with pm2 and keeps them started. Run it again after
# a `git pull` to update: the world and the game are saved first. No root, no open ports, no configuration.
#   server/start.sh                       players find it at the address it prints
#   AOW_PUBLISH=owner/repository …        also publishes that address, so that every player's client finds it by itself
#   AOW_MAP_HOST=0.0.0.0 …                also answers the map API on this machine's own addresses (port 4053), for clients set to them
# What it is given this way it remembers for the next time (data/start.env). The game server starts by itself once there is a copy of Kenshi in
# ~/kenshi (or KENSHI_PATH); until then there is nothing to play, unless the nations are the strategic server's (README, "Whose nations").
set -euo pipefail
cd "$(dirname "$0")"
need() { command -v "$1" > /dev/null || { echo "missing: $1 ($2)" >&2; exit 1; }; }
need node "Node 18.19 or later"; need npm "it comes with Node"; need curl "to fetch cloudflared"
node -e 'const [a, b] = process.versions.node.split(".").map(Number); process.exit(a > 18 || (a === 18 && b >= 19) ? 0 : 1)' || { echo "Node $(node -v) is too old: 18.19 or later" >&2; exit 1; }
export PATH="$HOME/.local/bin:$PATH"
command -v pm2 > /dev/null || npm install --global --prefix "$HOME/.local" pm2
if ! command -v cloudflared > /dev/null; then
  echo "installing cloudflared in ~/.local/bin"; mkdir -p "$HOME/.local/bin"
  curl -fsSL "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-linux-$(uname -m | sed 's/x86_64/amd64/; s/aarch64/arm64/')" -o "$HOME/.local/bin/cloudflared.new"
  chmod +x "$HOME/.local/bin/cloudflared.new" && mv "$HOME/.local/bin/cloudflared.new" "$HOME/.local/bin/cloudflared"
fi
data="${AOW_SERVER_HOME:-$HOME/aow-server}/data"; mkdir -p "$data"; touch "$data/start.env"
for v in AOW_PUBLISH AOW_MAP_HOST AOW_SPEED KENSHI_PATH; do
  [ -z "${!v:-}" ] || { sed -i "/^$v=/d" "$data/start.env"; printf '%s=%q\n' "$v" "${!v}" >> "$data/start.env"; }
done
set -a; . "$data/start.env"; set +a

(cd ../strategic-server && npm ci --no-audit --no-fund --silent && npm run build --silent > /dev/null 2>&1) || { echo "the strategic server could not be built: cd strategic-server && npm ci && npm run build" >&2; exit 1; }
npm ci --no-audit --no-fund --silent
started="$(date +%s)"
for app in aow-tunnel aow-gate aow-game aow-strategic; do pm2 delete "$app" > /dev/null 2>&1 || true; done # a restart would keep the old options
pm2 start ecosystem.config.cjs > /dev/null
pm2 save > /dev/null
echo "started: $(node -p 'require("./ecosystem.config.cjs").apps.map((a) => a.name).join(", ")') (pm2 logs <name>)"
for _ in $(seq 150); do
  [ -f "$data/server.json" ] && [ "$(stat -c %Y "$data/server.json")" -ge "$started" ] && break; sleep 1
done
node -e 'const fs = require("fs"), r = (f) => { try { return fs.statSync(f).mtimeMs / 1000 >= Number(process.argv[2]) && JSON.parse(fs.readFileSync(f, "utf8")); } catch { return null; } };
const a = r(process.argv[1] + "/server.json"), g = r(process.argv[1] + "/game.json");
console.log(a ? `address: ${a.map}` : "no address yet: pm2 logs aow-tunnel"); console.log(`game server: ${g ? [g.state, g.why].filter(Boolean).join(", ") : "starting"}`);
console.log(process.env.AOW_PUBLISH ? `published on ${process.env.AOW_PUBLISH}: players find it by themselves` : "not published: no client finds it by itself (AOW_PUBLISH)");' "$data" "$started"
