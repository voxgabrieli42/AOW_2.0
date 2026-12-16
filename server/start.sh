#!/usr/bin/env bash
# The beta server, in one go: installs what it needs under this user, starts its four programs with pm2 and keeps them started. Run it again after
# a `git pull` to update. No root, no open ports, no configuration.
#   server/start.sh                       players find it at the address it prints
#   AOW_PUBLISH=owner/repository …        also publishes that address, so that every player's client finds it by itself
# The game server starts by itself once there is a copy of Kenshi in ~/kenshi (or KENSHI_PATH); until then the nations can be played.
set -euo pipefail
cd "$(dirname "$0")"
need() { command -v "$1" > /dev/null || { echo "missing: $1 ($2)" >&2; exit 1; }; }
need node "Node 18.19 or later"; need npm "it comes with Node"
node -e 'const [a, b] = process.versions.node.split(".").map(Number); process.exit(a > 18 || (a === 18 && b >= 19) ? 0 : 1)' || { echo "Node $(node -v) is too old: 18.19 or later" >&2; exit 1; }
command -v pm2 > /dev/null || npm install --global --prefix "$HOME/.local" pm2
export PATH="$HOME/.local/bin:$PATH"
if ! command -v cloudflared > /dev/null; then
  echo "installing cloudflared in ~/.local/bin"; mkdir -p "$HOME/.local/bin"
  curl -fsSL "https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-linux-$(uname -m | sed 's/x86_64/amd64/; s/aarch64/arm64/')" -o "$HOME/.local/bin/cloudflared.new"
  chmod +x "$HOME/.local/bin/cloudflared.new" && mv "$HOME/.local/bin/cloudflared.new" "$HOME/.local/bin/cloudflared"
fi
(cd ../strategic-server && npm ci --no-audit --no-fund --silent && npm run build --silent > /dev/null)
npm ci --no-audit --no-fund --silent
data="${AOW_SERVER_HOME:-$HOME/aow-server}/data"; mkdir -p "$data"
[ -z "${AOW_PUBLISH:-}" ] || echo "$AOW_PUBLISH" > "$data/publish.repository" # remembered for the next time
started="$(date +%s)"
pm2 startOrRestart ecosystem.config.cjs --update-env > /dev/null
pm2 save > /dev/null
echo "started: aow-strategic, aow-gate, aow-game, aow-tunnel (pm2 logs <name>)"
for _ in $(seq 120); do
  [ -f "$data/server.json" ] && [ "$(stat -c %Y "$data/server.json")" -ge "$started" ] && break; sleep 1
done
node -e 'const r = (f) => { try { return JSON.parse(require("fs").readFileSync(f, "utf8")); } catch { return null; } };
const a = r(process.argv[1] + "/server.json"), g = r(process.argv[1] + "/game.json");
console.log(a ? `address: ${a.map}` : "no address yet: pm2 logs aow-tunnel"); console.log(`game server: ${g ? [g.state, g.why].filter(Boolean).join(", ") : "starting"}`);' "$data"
