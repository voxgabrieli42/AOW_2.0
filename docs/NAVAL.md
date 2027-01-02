# Boats and the archipelago

Status: first build, December 2026. It compiles against MeitouClient 0.31.1 (`Meitou.References`) and its rules pass their unit tests. **It has
not been run in the game yet.** Code: `mods/meitou/ArtOfWar.Naval`. Decided with Gabriel (2026-12-16): islands inside Kenshi's world first,
with every system independent of the map, so a custom archipelago map can use them later.

Kenshi has no boats. Its water is a flat level at Y 100 over the whole map: deep water makes characters swim, and nothing floats. Meitou
(VlcekM's C# Kenshi) added what a boat needs to its mod API: **carriers** (moving things a mod simulates that carry characters, bodies and
buildings, "a vehicle, a ship, a lift"), and **terrain patches** that reshape the ground per save. This mod builds the boats on those.

## What is in

| System | How it works | Meitou surface |
| --- | --- | --- |
| Hull classes | 11 hulls from a log raft to a tower ship (`config/hulls.json`): size, deck height, draft, top speed, turn, sail and oar power, benches, capacity, hull points, beaching, ram | |
| Sailing | Flat-water model: thrust from sails (by the angle to the wind; a junk sail points within 40 degrees) and oars (benches manned x rowers' strength and athletics); quadratic drag holds top speed; the rudder bites with the flow. Deterministic, so a one-world server and its players agree | |
| Wind | One wind over the world from the seed and the game clock, veering through the day round a prevailing way (`tuning.json`) | |
| Boarding | U sends the selected characters to the nearest boat; they walk to its side and step onto a deck spot (benches first). U again takes them ashore: to the nearest dry ground in reach, else over the side to swim | `CharacterCold.Aboard`, `CarrierFloor { Closed }` |
| Helm | N: someone aboard takes the helm and is held there, leaning with the hull. W/S move the throttle a notch (full astern to full ahead), A/D hold the rudder, Space stops; a controller's left stick does both. Or right-click the sea with the helmsman selected: the boat sails there | `CharacterCold.ModHold`, `IOrderTaker` |
| Crew | Rowers are whoever sits on the bench spots; a galley with half its benches empty is slow. The helmsman's Seamanship (a new skill) trims the sails and sharpens the turn, and trains while sailing | `ModSkill` |
| Ferries | `config/routes.json`: a hull loops its stops, waits at each, steers through waypoints; anyone may board while it lies there. Same helm and sailing rules as a player's boat | |
| Hazards | Running into shallows grounds the hull (damage by speed; rafts, sampans and barges may beach); hulls that touch push apart and the faster one rams (the mengchong rams double and takes a third). At 0 hull points it sinks: everyone goes into the water, the wreck mesh stays 5 minutes | |
| Swimmers | A moving hull sweeps a lane ahead; characters in it step aside | `CarrierLane` |
| Islands | `config/islands.json`: each island is a terrain patch that lifts the sea floor into a dome with a beach and a ragged coast. It only raises ground, never digs, and is kept in the save. Navmesh, foliage and the drawn terrain follow the patch | `context.Terrain` (API 5) |
| Army transport | A transport carries 60, a sea-going junk 80, a tower ship 150. Select a squad, right-click a boat, Board; sail; right-click the boat, "Land everyone" puts your faction's people ashore when land is in reach | |
| Picking and panels | Left-click a boat: its panel (ferry, speed in knots, aboard, wind, position, depth). Right-click it: Board, Take the helm, Land everyone | `AddWorldObjects`, `AddObjectPanels`, `AddMenuVerbs` |
| Multiplayer | Every order is a networked command checked against the sender's seat; the boats reach players as a snapshot extra; state is hashed and saved | `RegisterCommand`, `RegisterSnapshotExtra` (API 9), `IModSaveData` |
| War table | New pieces: ship (舟) and sea lane (航), on the server and in the desktop client | `strategic-server/src/wartable.js` |

Stand-in art: the hulls, wrecks and harbour pieces made by the Three Kingdoms pipeline (`assets/`, waterline at 0, bow +Z). Swap any of them by
dropping a mesh of the same name in, or by pointing `hulls.json` at another.

## Controls

| Action | Keyboard and mouse | Controller |
| --- | --- | --- |
| Board the nearest boat / go ashore (selected) | U | |
| Take / leave the helm | N | |
| Throttle a notch up / down | W / S (while a selected character holds a helm) | Left stick up / down |
| Rudder to port / starboard | A / D (held) | Left stick left / right |
| All stop | Space | B |
| Sail to a point | Right-click the water with the helmsman selected | |
| Launch a boat at the pointer / next hull class | Z / Ctrl+Z | |

U, N and Z are free in Meitou's default bindings (B is Build, H Medic, J Rescue). All three are rebindable on the Controls page. While a
selected character holds a helm, W A S D and Space belong to the helm (the camera keys come back when the helm is left or nobody holding it is
selected). The controller works on the Vulkan host only, as in combat mode.

## Placing the islands and ferries

The example islands and the ferry route are **disabled**: their coordinates are guesses near the southern sea and must be checked in game
before they are switched on. To place one: launch a raft (Z) on open water, sail to the spot, left-click the boat and read Position and Depth on
its panel; put that x, z in `islands.json` with `"enabled": true` and start or load a game. Then lie a ferry alongside each landing, read its
position, and fill in `routes.json`. An island larger than about 18 km across does not fit one terrain patch.

## Not done yet

- **Not run in game.** Deck heights, drafts, speeds and the spot layout are first guesses; the throttle notches and rudder feel need play.
- **People on deck stand still.** Each is placed on a fixed spot every tick; walking about the deck, fighting across it and boarding actions
  from another hull need `CarrierPlace.Walk` and the mod's own deck paths.
- **No fares, no shipwright.** Ferries show a fare but take none, and any player can launch any hull for free (`tuning.json` `freeLaunch`).
  Next: a shipwright building (FCS record) that builds hulls for cats and timber, and a dock building where boats can be bought.
- **Ferry factions** in `routes.json` are read but not applied: ferries are neutral.
- **Deck weapons**: turrets on hull floor nodes (`FloorNode`, `CarriedTurret`, `ModShot`), fire ships that burn, the louchuan's archers.
- **Docks and piers** are meshes only; as buildings they would need FCS records and collision (`_col.xml` exist).
- **Ragdolls** on deck do not yet ride the hull (`RagdollSystem.Obstacles`): a body knocked down aboard may be left behind as the boat moves.
- **The strategic layer** only has the war table pieces. Next: fleets as faction assets in `strategic-server` (ships per realm, upkeep,
  naval transport moving an army between coastal sites in fewer days than marching, sea battles resolved like land ones), and ferry routes
  shown on the public map.
- **A custom archipelago map**: the rules read nothing of Kenshi's map except the ground height, so they carry over; the islands file would
  be replaced by the map's own terrain.

## Building and testing

```
dotnet build mods/meitou/ArtOfWar.Naval -p:MeitouTfm=net10.0      # with an SDK 10; net11.0 by default
dotnet test mods/meitou/ArtOfWar.Naval/tests -p:MeitouTfm=net10.0
```

To try it: copy `bin/Release/<tfm>/` (`ArtOfWar.Naval.dll`, `meitou.json`, `config/`, `assets/`) into `mods/ArtOfWar.Naval/` of the game with an
empty `ArtOfWar.Naval.mod` data file, enable it in `mods.cfg`, start a game near water (Bark lake works), select a character on the shore,
point at the water and press Z. Then U to board, N to take the helm, W to get under way.
