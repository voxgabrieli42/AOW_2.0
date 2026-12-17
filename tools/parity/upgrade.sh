#!/usr/bin/env bash
# Before a server is updated: worlds saved by the version it runs go on in this one, the same in C# as in Node, whatever their battles held.
#   tools/parity/upgrade.sh <the commit it runs>      (Node 18 or later and .NET; about five minutes)
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
t="$(mktemp -d)"; trap 'rm -rf "$t"' EXIT
git -C "$root" archive "${1:?the commit of the version before}" strategic-server/src strategic-server/package.json | tar -x -C "$t"
node "$root/tools/parity/upgrade.mjs" "$t/strategic-server/src" "$root/strategic-server/src" "$t/worlds.json"
dotnet="${DOTNET:-$(command -v dotnet || echo "$HOME/.dotnet/dotnet")}"
AOW_UPGRADE_WORLDS="$t/worlds.json" "$dotnet" test "$root/test/ArtOfWar.Core.Tests" --filter "FullyQualifiedName~UpgradeTests"
