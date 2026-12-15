#!/usr/bin/env bash
# Regenerates test/ArtOfWar.Core.Tests/golden/*.json by running the Node strategic server's own JavaScript (tools/trace/*.trace.mjs).
# The server is this repository's strategic-server unless a path is given (or AOW_SERVER is set). It is only read.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
server="${1:-${AOW_SERVER:-$root/strategic-server}}"
server="$(cd "$server" && pwd)"
out="$root/test/ArtOfWar.Core.Tests/golden"
only="${TRACES:-}"
mkdir -p "$out"
for t in "$root"/tools/trace/*.trace.mjs; do
  name="$(basename "$t" .trace.mjs)"
  if [ -n "$only" ] && [[ " $only " != *" $name "* ]]; then continue; fi
  node "$t" "$server" "$out/$name.json"
  echo "golden/$name.json"
done
# Which JavaScript the goldens come from: the last commit that changed the server folder, plus "-dirty" when it has changes not committed.
if commit="$(git -C "$server" log -1 --format=%h -- . 2>/dev/null)" && [ -n "$commit" ]; then
  [ -z "$(git -C "$server" status --porcelain -- . 2>/dev/null)" ] || commit="$commit-dirty"
else
  commit="unknown"
fi
printf '%s\n' "$commit" > "$out/COMMIT"
