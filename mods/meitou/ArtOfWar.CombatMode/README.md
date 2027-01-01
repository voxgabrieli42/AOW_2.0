# ArtOfWar.CombatMode

A Meitou code mod: take direct control of a character and fight it yourself, in third or first person, with keyboard and mouse or a controller, on foot or mounted.
It adds light and heavy attacks, block, parry, riposte and dodge. Stamina and poise come from the character's main stats, Lua brains drive the
NPCs, and stand-in items put combat mode's gear in the game. Horses roam wild where the climate lets them, are sold by livestock caravans and
stables, have their own speed, strength and fear from age and battles, and are calmed with the Beast Taming skill. Breaking in a wild horse is a
horse trainer's trade: every town keeps a trainer who does it for the town's faction, and a player's character learns it by looking on. The
game's armies take war horses along, and their people ride them on the march.

Design, controls, formulas and status: [docs/mechanics/COMBAT-MODE.md](../../../docs/mechanics/COMBAT-MODE.md); the horses, with what the real game made of them:
[docs/mechanics/HORSES.md](../../../docs/mechanics/HORSES.md). **Fighting in person has not been run in the game yet; the horses have, without graphics.**

## Layout

- `Rules/`: stats to stamina, poise, costs and windows; horses' age, experience and fear, the trainer's trade and the riding of those who are no player's (`HorseRules.cs`); where horses live by the climate (`HorseHabitat.cs`). These are pure functions with no game types, and they are unit-tested.
- `Sim/`: the tick system and combat hooks (`CombatModeSystem`), riding, also by those who are no player's (`Mounts.cs`), horses and taming (`Horses.cs`, records and spawns in `HorseData.cs`), the horse trainers (`Trainers.cs`), the census (`HorseCensus.cs`), the commands and their wire codecs, world reads, and the stand-in items.
- `Lua/`, `lua/brains/`: the MoonSharp host and the shipped brains (`default`, `duelist`, `brute`).
- `Host/`: input, camera and HUD on the host's thread. `HostBridge.cs` holds the parts that reach past the public mod API.
- `config/`: `stand-ins.json` (the items and their swap-in fields), `mounts.json` (what can be ridden, seat bone and offset), `horses.json` (the horse records, where horses spawn and are sold, horse tuning) and `tuning.json` (every number, at its default).
- `tests/`: xunit tests for the rules, the brains and the data.

## Build

```bash
dotnet build -c Release                       # net11.0, needs the .NET 11 SDK (standard Meitou builds)
dotnet build -c Release -p:MeitouTfm=net10.0  # legacy macOS set; also a compile check with the .NET 10 SDK
dotnet test tests -p:MeitouTfm=net10.0        # the unit tests
```

Copy `bin/Release/<tfm>/` (`ArtOfWar.CombatMode.dll`, `meitou.json`, `lua/`, `config/`, `assets/`) into `mods/ArtOfWar.CombatMode/` of the game,
together with an `ArtOfWar.CombatMode.mod` data file (it may be empty). Then enable it in `mods.cfg`, after Art of War.

Players and servers need none of that: `tools/mods/pack.sh` packs it as `ArtOfWar.CombatMode-<version>.zip`, the client's catalogue has it as
`combat-mode` (`client/desktop/mods/catalogue.json`), and a server whose `beta.json` names it has every client fetch the same file.

Built against Meitou.References 0.31.1 (`-p:MeitouVersion=` for another release), manifest API 10, `gameVersion >=0.31.0`.
