# ArtOfWar.SquadTactics

A Meitou code mod: the player's squads pick their own targets in a fight.

Tick **Fight on their own** in the squad overview's AI tab (it applies to all of the player's squads, like the game's own AI tab options, and is saved with the game). Then, every half second:

- Idle squad members attack hostile enemies the squad senses within 400 (40 on Hold). Each enemy gets about its fair share of attackers (the squad's fighters over the enemies, rounded up). An enemy that is under its share comes first, then one that is fighting a squad mate, then the nearest.
- Members already fighting keep their target. When it falls, the game's own re-pick is steered away from enemies that already have their share, so the squad spreads out.
- Orders you give always win: a member with anything in its order queue is left alone, as are Passive and sneaking members, and anyone fleeing, carried, carrying someone, caged or manning a turret.

## Build

```bash
dotnet build -c Release                      # net11.0, needs the .NET 11 SDK (standard Meitou builds)
dotnet build -c Release -p:MeitouTfm=net10.0 # legacy macOS set; also a quick compile check with the .NET 10 SDK
```

Copy `bin/Release/<tfm>/ArtOfWar.SquadTactics.dll` and `meitou.json` into `mods/ArtOfWar.SquadTactics/` of the game, with an `ArtOfWar.SquadTactics.mod` data file (it may be empty), and enable it in `mods.cfg`.

Built against Meitou.References 0.30.1 (`-p:MeitouVersion=` for another release). Not yet tried in a running game. Multiplayer is untested: the AI tab's press is a mod command, which may need Meitou's networked commands (API 9) to reach the server.
