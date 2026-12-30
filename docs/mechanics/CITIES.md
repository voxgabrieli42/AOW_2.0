# Places: their works, their magistrates, holding them and crossing into them

What a nation's places are made of besides their people and garrison: works that defend them, a magistrate who keeps each one, the troops it takes to
hold one lately taken, and the borders an army may not cross without making war. Built in `strategic-server/src/cities.js` and `sim.js` and, the same
to the last bit, in `src/ArtOfWar.Core/Cities.cs` and `Sim.cs`; seen and ordered from the client's **Places** page; and in the game, the magistrates lock
the towns' gates (below). Spies, who report on all of this, are in [SPIES.md](SPIES.md).

It was asked for on 2026-12-18: occupied cities must be garrisoned, foreign armies that march on a nation's land or by its cities commit an act of war and
are attacked, cities become fortresses with archers, turrets and other defences, and each has a magistrate or governor in charge, using the Lua mod of the
game.

## Works

| Work | Cost | Needs | At most | What it does |
|---|---|---|---|---|
| Wall | 45 | | | +35% to the place's defence, each. Stormed when the place is taken. |
| Fort | 80 | | | +60% to the defence, each; built only on a ruler's orders. |
| **Gatehouse** | 60 | a wall | 1 | +25% to the defence. Stormed when the place is taken. |
| **Archers' tower** | 50 | a wall | 4 | The archers bring down 0.4% of an army before the place every day. |
| **Harpoon turret** | 70 | a tower | 2 | 0.7% a day. |

A tower or a turret shoots only when the garrison can man it: eight soldiers each. With fewer, they shoot less. Towers and turrets shoot both at armies
that besiege the place and at the garrisons of neighbours that raid it. Ladders and trebuchets ([BATTLES.md](BATTLES.md)) count against walls, forts and
gatehouses, not against towers. A place that is taken loses its walls and its gatehouse, and of everything else it keeps seven in ten, rounded down (a lone tower is lost), as before. The AI raises
gatehouses, towers and turrets where it is threatened, and few elsewhere. Thirty worlds of 2,500 days ended with about 12 gatehouses, 3 towers and half a
turret each, and with a fifth fewer walls than before (30 against 37), as the new works compete with them.

## Magistrates

Every place a nation holds has a magistrate who keeps it:

- **its governor**, a member of rank governor who sits there (appointed as before);
- else **somebody of the court sent to keep it**: the ruler, the steward or the governor of the place sends one of their people (`appoint_magistrate`;
  not the ruler, a governor, a child or somebody locked up, nor somebody keeping another place) and may call them back (`dismiss_magistrate`);
- else **a notable of the place**, made up when the place is first held: a name, a skill of 30 to 80%, a loyalty of 45 to 75 (25 to 55 in a place
  just taken). Every 30 days the notable's loyalty moves a fifth of the way towards 40 + 0.4 × the nation's cohesion, less 20 while the place is occupied.

A skilled magistrate holds a besieged place better: the defence counts 0.9 + 0.2 × skill (from 0.9 to 1.1). The best magistrates are also the hardest to
fool: see [spies](SPIES.md).

## Holding what was taken

For 180 days after it was taken, a place is **occupied**. It takes 4 soldiers, and 3 more for every hundred people, to hold it. Each day it has fewer, its
unrest grows by (1 − garrison ÷ what it takes) × (1.5 − the magistrate's skill); with enough, it falls by half a point a day. At 10 the place **rises**:
it goes back to the nation it was taken from, if that nation still exists and is at war with its masters, or else it is free; its garrison is what its
people raise (2 in a hundred). The AI leaves troops of an army standing in such a place until there are enough. In thirty worlds of 2,500 days, 46
places rose in each.

Any army may leave troops with a place of its own nation, all but three (`station_troops`), or take up to four in five of its garrison
(`muster_troops`).

## Borders

An army marches freely through its own land, its allies', nobody's, and the land of nations it is at war with. A road through the land of a nation at
peace with it is refused, and the answer names those nations (`{ ok: false, reason, code: "crossing", lands }`); sent again **knowingly**
(`march_army` with `force: true`), the army takes it. As it comes into each such land, that nation declares war on it, **for crossing its land**, and the
garrison of the place meets it. A nation it serves or rules lets it pass. The land of a protected nation (a newcomer, or players who are away) stays
closed; a newcomer who crosses somebody's land gives up its own protection. The client asks twice: the second press says what it costs.

## In the game

Kenshi's towns are the places of the strategic world ([MEITOU.md](../platform/MEITOU.md)). Each strategic day the game mod writes what their magistrates need to know
into its own folder, as `cities.json` (`src/ArtOfWar.Core/Hosting/CityFeed.cs`): for each place a nation holds, where it stands in the game's world, who
keeps it, whether an enemy army is at it or a day's march away, and whether one of the besiegers' spies opened its gate in the last three days. A world
not yet put on the game's towns writes no places.

The magistrate itself is a **KenshiLua** script of the mod, `scripts/init/magistrate.lua`. KenshiLua is the Lua 5.2 that Meitou runs its Lua mods in
(MoonSharp). Meitou 0.31.1, the beta's, runs them in the world's tick: its assemblies add the Lua mods' step to every world it builds
(`GameMods.AddLuaStep`, `LuaSimulationStep`), and a server's boot, without a window too, starts the mods. So on a server it is the server's world that
runs the script, and what it does reaches every player as orders of the game. The script reads `cities.json` from the mod's own folder, where the game mod
writes it. Every five game seconds it looks at the file, and when the strategic day changes it gives each place's gates their orders:

- under threat, it closes and locks the town's gates (within 2,000 units of its centre, whole, and not a player's);
- once the danger has passed, it unlocks the gates it locked, and only those;
- where a spy opened the gate, it unlocks and opens it;
- the gates it locked in a town that leaves the file (lost, or no longer on the game's map) are unlocked.

KenshiLua lets a mod queue at most sixteen world actions a tick, which the world carries out after it. So once it has given orders, or when the actions
run out, it looks again five seconds later, until a look finds nothing left to do; a lock that was refused is not counted as its own. Between two days it
leaves the gates as they are. A game that runs no nations of its own (one joined to a server) has no `cities.json`, and the script does nothing there.

**Why not MoonScript.** The request named "the lua moonscript mod implemented in the game". MeitouMoonscript (PZA, GPL-3.0-or-later; in our catalogue
as `moonscript`) runs its packs in the player's interface (`PzaUi.EachFrame`), and a joined game refuses its world actions: on a dedicated server it does
nothing, and the beta is one. KenshiLua, built into Meitou, runs in the world's tick on the server, and reads the same Lua.
MoonScript itself is a language that compiles to Lua; nothing here needs it, so the script is plain Lua, which a MoonScript author reads as it is.

**Not yet.** The magistrate is not a person in the game: KenshiLua cannot place characters, and the mod's own C# would have to spawn and keep them
(`PopulationSystem.SpawnPlatoon`). The towers and turrets are not built in the towns either: Meitou's API 10 gives code mods their own turrets
(`ModGun`, `DrawTurret`), but nothing places buildings in an NPC town but a debug command. Both are next.

## Where it is

| | Node | C# |
|---|---|---|
| Works, their costs and limits, the AI's choice, volleys | `sim.js` (`BUILD`, `unbuildable`, `worksOf`, `volleyOf`, `chooseBuilding`), `armies.js` (`siegeRound`) | `Sim.cs`, `Armies.cs` |
| Magistrates, occupation, garrison duty, crossing | `cities.js` | `Cities.cs` |
| Orders | `hierarchy.js` (`station_troops`, `muster_troops`, `CITY_COMMANDS`) | `Hierarchy.cs` |
| What the player sees | `realm.js` (`places[].magistrate`, `works`, `occupied`) | `Realm.cs` |
| The magistrates in the game | | `Hosting/CityFeed.cs`, `ArtOfWar.Meitou/StrategicSystem.cs`, `mod/scripts/init/magistrate.lua` |
| Tests | `test/defences.test.js`, `test/cities.test.js` | `CitiesTests.cs` (golden `cities.json`), `MagistrateTests.cs` (the script in MoonSharp) |
