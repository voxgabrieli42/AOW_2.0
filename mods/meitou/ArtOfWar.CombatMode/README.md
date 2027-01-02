# ArtOfWar.CombatMode

A Meitou code mod: take direct control of a character and fight it yourself, in third or first person, with keyboard and mouse or a controller, on foot or mounted.
It adds light and heavy attacks, block, parry, riposte and dodge. Stamina and poise come from the character's main stats, Lua brains drive the
NPCs, and stand-in items put combat mode's gear in the game.

Horses roam wild where the climate lets them, and have their own size, speed, strength, fear and beauty. Anybody can tame one: sneak up on it unseen,
get on, and ride it out; every try trains the Horse Whisperer skill. Horse dealers buy and sell them, each at its own price, from a stable with its
house in the towns of horse country or from a nomads' camp with its wagon. A horse is ridden with a saddle, sewn of cloth and leather at the leather
bench from a pattern the dealers sell. Every town also keeps a horse trainer who tames for the town's faction, and the game's armies take war horses
along and ride them on the march.

Design, controls, formulas and status: [docs/mechanics/COMBAT-MODE.md](../../../docs/mechanics/COMBAT-MODE.md); the horses, with what the real game made of them:
[docs/mechanics/HORSES.md](../../../docs/mechanics/HORSES.md). **Fighting in person has not been run in the game yet; the horses have, without graphics.**

## Layout

- `Rules/`: stats to stamina, poise, costs and windows; horses' age, experience and fear, the trade and the riding of those who are no player's (`HorseRules.cs`), taming (`HorseTaming.cs`), what a horse is worth and its dealers' stock (`HorseTrade.cs`), the stables' paddocks (`HorseYard.cs`), saddles and barding (`HorseGear.cs`), what the panel and the menus say (`HorseBoard.cs`); where horses live by the climate (`HorseHabitat.cs`). These are pure functions with no game types, and they are unit-tested.
- `Sim/`: the tick system and combat hooks (`CombatModeSystem`), riding, also by those who are no player's (`Mounts.cs`), horses (`Horses.cs`, records and spawns in `HorseData.cs`), taming by the players' people (`Whisperer.cs`), the dealers (`Dealers.cs`), the horse trainers (`Trainers.cs`), the census (`HorseCensus.cs`), the commands and their wire codecs, world reads, and the stand-in items.
- `Lua/`, `lua/brains/`: the MoonSharp host and the shipped brains (`default`, `duelist`, `brute`).
- `Host/`: input, camera and HUD on the host's thread. `HostBridge.cs` holds the parts that reach past the public mod API.
- `config/`: `stand-ins.json` (the items and their swap-in fields), `mounts.json` (what can be ridden, seat bone and offset), `horses.json` (the horse records, where horses spawn and are sold, horse tuning) and `tuning.json` (every number, at its default).
- `leveldata/`: the stables' houses and fences as the game's own zone files, and `stables.json` with where each one and its paddock is. Made by `tools/meitou/Stables`, never by hand.
- `tests/`: xunit tests for the rules, the brains and the data.

## Build

```bash
dotnet build -c Release                       # net11.0, needs the .NET 11 SDK (standard Meitou builds)
dotnet build -c Release -p:MeitouTfm=net10.0  # legacy macOS set; also a compile check with the .NET 10 SDK
dotnet test tests -p:MeitouTfm=net10.0        # the unit tests
```

Copy `bin/Release/<tfm>/` (`ArtOfWar.CombatMode.dll`, `meitou.json`, `lua/`, `config/`, `assets/`, `leveldata/`) into `mods/ArtOfWar.CombatMode/` of the game,
together with an `ArtOfWar.CombatMode.mod` data file (it may be empty). Then enable it in `mods.cfg`, after Art of War.

Players and servers need none of that: `tools/mods/pack.sh` packs it as `ArtOfWar.CombatMode-<version>.zip`, the client's catalogue has it as
`combat-mode` (`client/desktop/mods/catalogue.json`), and a server whose `beta.json` names it has every client fetch the same file.

Built against Meitou.References 0.31.1 (`-p:MeitouVersion=` for another release), manifest API 10, `gameVersion >=0.31.0`.
