#!/usr/bin/env bash
# Builds the packages this project hosts itself, for the players' launchers and the server (client/desktop/lib/mods.js): our own game mods, and Sparring
# and Pathfinding Telemetry, whose creators publish their source but no download. Usage: tools/mods/pack.sh [version of the release, as in mods-v0.1.0]
# They go to build/mods/*.zip, to be published as they are in that release, and their size and SHA-256 to client/desktop/mods/catalogue.json. The same
# source and SDK give the same bytes. ONLY="ArtOfWar ArtOfWar.CombatMode" packs those folders alone: the others stay in the catalogue as the release
# that last built them left them.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"; out="$root/build/mods"; release="${1:-mods-v0.1.0}"; work="$(mktemp -d)"; trap 'rm -rf "$work"' EXIT
dotnet="${DOTNET:-$(command -v dotnet || echo "$HOME/.dotnet/dotnet")}"; export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
rm -rf "$out"; mkdir -p "$out"
want() { [ -z "${ONLY:-}" ] || [[ " $ONLY " == *" $1 "* ]]; } # whether a folder is packed in this run
# No file names of this computer and no commit in the assemblies: the same source gives the same bytes anywhere.
build() { "$dotnet" build "$1" -c Release -o "$2" --nologo -v q -p:DebugType=none -p:Deterministic=true -p:ContinuousIntegrationBuild=true -p:IncludeSourceRevisionInInformationalVersion=false "-p:PathMap=$root=/src%2c$work=/work" "${@:3}"; }
folder() { mkdir -p "$work/$1/$1"; python3 -I "$root/tools/meitou/empty_mod.py" "$work/$1/$1/$1.mod" "$2"; } # the data mod a code mod sits beside

# Both of ours are under the GPL, as all that is linked with MeitouClient must be: each goes with the licence and with where its source is.
licence() { # <folder> <what it is> <its folder in this repository> [what else it is made of]
  cp "$root/$3/LICENSE" "$work/$1/$1/"
  cat > "$work/$1/$1/SOURCE.txt" <<TEXT
$2 is part of Art Of War Online, under the GNU General Public License, version 3 (LICENSE).
Its source: https://github.com/voxgabrieli42/AOW_2.0/tree/$release/$3${4:+
with $4, which it is made of}
TEXT
}

# Art of War: the nations on the game's map
if want ArtOfWar; then
folder ArtOfWar "Art of War: nations rise, wage war and fall around you (code mod)"
build "$root/src/ArtOfWar.Meitou" "$work/bin-aow"
cp "$work"/bin-aow/ArtOfWar.{Core,Bridge,Meitou}.dll "$root"/src/ArtOfWar.Meitou/mod/{meitou.json,artofwar.json,border.png,ui-theme.json,tips.txt} "$work/ArtOfWar/ArtOfWar/"
cp -r "$root/src/ArtOfWar.Meitou/mod/ui" "$work/ArtOfWar/ArtOfWar/" # the pictures and the brush characters of the war window (tools/meitou/theme)
cp -r "$root/src/ArtOfWar.Meitou/mod/scripts" "$work/ArtOfWar/ArtOfWar/" # the KenshiLua magistrate (scripts/init/magistrate.lua)
licence ArtOfWar "Art of War, inside the game," src/ArtOfWar.Meitou "src/ArtOfWar.Core and src/ArtOfWar.Bridge"
fi

# Together: the creators' mods for every clan of a server
if want ArtOfWarTogether; then
folder ArtOfWarTogether "Art of War Together: single-player mods for every clan of a server (code mod)"
build "$root/mods/meitou/ArtOfWar.Together" "$work/bin-together"
cp "$work/bin-together/ArtOfWar.Together.dll" "$root/mods/meitou/ArtOfWar.Together/meitou.json" "$work/ArtOfWarTogether/ArtOfWarTogether/"
licence ArtOfWarTogether Together mods/meitou/ArtOfWar.Together
fi

# Combat Mode: the horses of the world, their trainers, dealers and riders, and fighting in person. Its stand-in art, its settings, its stables on the map and
# its Lua brains go with it.
if want ArtOfWar.CombatMode; then
folder ArtOfWar.CombatMode "Art of War Combat Mode: horses, their trainers and riders, and fighting in person (code mod)"
build "$root/mods/meitou/ArtOfWar.CombatMode" "$work/bin-combat"
cp "$work/bin-combat/ArtOfWar.CombatMode.dll" "$root/mods/meitou/ArtOfWar.CombatMode/meitou.json" "$work/ArtOfWar.CombatMode/ArtOfWar.CombatMode/"
cp -r "$root"/mods/meitou/ArtOfWar.CombatMode/{assets,config,leveldata,lua} "$work/ArtOfWar.CombatMode/ArtOfWar.CombatMode/"
licence ArtOfWar.CombatMode "Combat Mode" mods/meitou/ArtOfWar.CombatMode
fi

# Sparring, by Xillcy2 (GPL-3.0): built from the source they published, unchanged, with its licence and a note of where the source is. Against the
# same reference assemblies as our own (the Meitou.References package, restored by the builds above).
if want SparringMeitou; then
repository=https://github.com/Xillcy2/SparringMeitou; commit=ff0f60879714d30002e5d0dc315fdc51c44e414d; meitou="$(grep -oP 'Meitou.References" Version="\K[^"]+' "$root/src/ArtOfWar.Meitou/ArtOfWar.Meitou.csproj")"
git init -q "$work/sparring" && git -C "$work/sparring" fetch -q --depth 1 "$repository" "$commit" && git -C "$work/sparring" checkout -q FETCH_HEAD
build "$work/sparring" "$work/bin-sparring" "-p:GameDir=${NUGET_PACKAGES:-$HOME/.nuget/packages}/meitou.references/$meitou/assemblies/net11.0/publicized"
mkdir -p "$work/SparringMeitou/SparringMeitou"; cp "$work/bin-sparring/SparringMeitou.dll" "$work"/sparring/{meitou.json,SparringMeitou.mod,README.txt,LICENSE} "$work/SparringMeitou/SparringMeitou/"
cat > "$work/SparringMeitou/SparringMeitou/SOURCE.txt" <<TEXT
Sparring is the work of Xillcy2, under the GNU General Public License, version 3 (LICENSE).
This copy was built for Art Of War Online from its creator's source, with no change to it:
$repository/tree/$commit
TEXT
fi

# Pathfinding Telemetry, by kayser195 (MIT): built from the source they published, against the same reference assemblies. 0.4.2 and not the newest: 0.5.0
# is made for Meitou 0.61 and measures no path request on the one the beta runs. Its manifest asks for 0.33.0; that one line is changed, and everything
# that hands the package out says so (SOURCE.txt, "changed" in the catalogue).
if want MeitouPathTelemetry; then
repository=https://github.com/kayser195/MeitouPathTelemetry; commit=3de69fa4f99cab831460780f334f45bbed1c43eb; meitou="$(grep -oP 'Meitou.References" Version="\K[^"]+' "$root/src/ArtOfWar.Meitou/ArtOfWar.Meitou.csproj")"
git init -q "$work/telemetry" && git -C "$work/telemetry" fetch -q --depth 1 "$repository" "$commit" && git -C "$work/telemetry" checkout -q FETCH_HEAD
asks='"gameVersion": ">=0.33.0"'; grep -qF "$asks" "$work/telemetry/meitou.json" || { echo "MeitouPathTelemetry: its manifest no longer has $asks" >&2; exit 1; }
sed -i "s/$asks/\"gameVersion\": \">=$meitou\"/" "$work/telemetry/meitou.json"
echo "<Project><ItemGroup><PackageReference Update=\"Meitou.References\" Version=\"$meitou\" /></ItemGroup></Project>" > "$work/telemetry/Directory.Build.targets" # built against the Meitou it will run on
build "$work/telemetry/MeitouPathTelemetry.csproj" "$work/bin-telemetry"
mkdir -p "$work/MeitouPathTelemetry/MeitouPathTelemetry"; cp "$work/bin-telemetry/MeitouPathTelemetry.dll" "$work"/telemetry/{meitou.json,MeitouPathTelemetry.mod,README.md,LICENSE} "$work/MeitouPathTelemetry/MeitouPathTelemetry/"
cat > "$work/MeitouPathTelemetry/MeitouPathTelemetry/SOURCE.txt" <<TEXT
Pathfinding Telemetry (MeitouPathTelemetry) is the work of kayser195, under the MIT License (LICENSE).
This copy was built for Art Of War Online from its creator's source:
$repository/tree/$commit
One line of it is changed, in meitou.json: "gameVersion" is ">=$meitou" and was ">=0.33.0", so that Meitou $meitou starts it. Its creator has not
tried it there. What that Meitou has no function for is not measured (its log says which): the legs of road routes and the gate-code pass.
TEXT
fi

# Zips with the same bytes for the same files: names in order, one date, one mode
python3 -I - "$root" "$work" "$out" "$release" <<'PY'
import hashlib, json, pathlib, re, sys, zipfile
root, work, out, release = [*map(pathlib.Path, sys.argv[1:4]), sys.argv[4]]
own = []
for folder in ("SparringMeitou", "MeitouPathTelemetry", "ArtOfWarTogether", "ArtOfWar", "ArtOfWar.CombatMode"):
    if not (work / folder / folder).is_dir(): continue  # not packed in this run (ONLY)
    files = sorted(p for p in (work / folder / folder).rglob("*") if p.is_file())
    manifest = json.loads((work / folder / folder / "meitou.json").read_text("utf-8-sig"))
    zip_ = out / f"{folder}-{manifest['version']}.zip"
    with zipfile.ZipFile(zip_, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for p in files:
            info = zipfile.ZipInfo(p.relative_to(work / folder).as_posix(), (2026, 1, 1, 0, 0, 0)); info.compress_type = zipfile.ZIP_DEFLATED; info.external_attr = 0o100644 << 16
            z.writestr(info, p.read_bytes())
    body = zip_.read_bytes()
    own.append({"id": manifest["id"], "version": manifest["version"], "folder": folder, "url": f"https://github.com/voxgabrieli42/AOW_2.0/releases/download/{release}/{zip_.name}", "size": len(body), "sha256": hashlib.sha256(body).hexdigest()})
    print(f"{zip_.name}  {len(body)} bytes, {len(files)} files")
catalogue = root / "client/desktop/mods/catalogue.json"; known = json.loads(catalogue.read_text("utf-8"))
for mod in known["mods"]:
    packed = any(o["id"] == p["id"] for o in own for p in mod["packages"])
    mod["packages"] = [{**p, **next((o for o in own if o["id"] == p["id"]), {})} for p in mod["packages"]]
    if mod.get("own") and packed: mod["page"] = re.sub("/tree/[^/]+/", f"/tree/{release}/", mod["page"]) # the source of these very files
catalogue.write_text(json.dumps(known, indent=1, ensure_ascii=False) + "\n", "utf-8")
PY
echo "$out"
