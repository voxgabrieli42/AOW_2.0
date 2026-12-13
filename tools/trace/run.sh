#!/usr/bin/env bash
# Regenerates tests/ArtOfWar.Strategic.Tests/golden/*.json from the Node strategic server at a pinned commit of the Art of War repository.
# The spec is extracted with git archive into a temporary folder; the Art of War repository itself is only read.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
repo="${AOW_REPO:-$HOME/art-of-war-kenshi}"
commit="${AOW_COMMIT:-2f801cc}"
spec="$(mktemp -d)"
trap 'rm -rf "$spec"' EXIT

git -C "$repo" archive "$commit" strategic-server | tar -x -C "$spec"
out="$root/tests/ArtOfWar.Strategic.Tests/golden"
mkdir -p "$out"
for t in "$root"/tools/trace/*.trace.mjs; do
  name="$(basename "$t" .trace.mjs)"
  node "$t" "$spec/strategic-server" "$out/$name.json"
  echo "golden/$name.json"
done
printf '%s\n' "$commit" > "$out/COMMIT"
