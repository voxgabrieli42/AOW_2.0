# ArtOfWar.Naval

Boats for Kenshi: Art Of War Online, as a Meitou code mod. Design, controls and status: [docs/NAVAL.md](../../../docs/NAVAL.md).

- `NavalMod.cs`: entry: commands, the system, keys (U board, N helm, Z launch), the Seamanship skill, raising the islands.
- `Rules/`: no game types: hull classes (`Hull.cs`), sailing, wind, grounding and rams (`Sailing.cs`), deck spots (`Deck.cs`), ferry routes and
  the autopilot (`Routes.cs`), island shapes as heightmap samples (`Islands.cs`).
- `Sim/`: the tick system (`NavalSystem.cs`: boats as carriers, boarding, helm, crew, ferries, collisions, save, hash), the commands and their
  wire codecs, the published view.
- `Host/`: drawing the hulls between ticks, picking a boat, its panel and verbs, the helm's keys and gamepad (`HelmInput.cs` reaches the host's
  input as combat mode does).
- `config/`: `hulls.json`, `tuning.json`, `islands.json`, `routes.json` (the islands and the ferry are disabled until placed in game).
- `assets/`: the pipeline's stand-in hulls, wrecks and harbour meshes.

```
dotnet build -p:MeitouTfm=net10.0
dotnet test tests -p:MeitouTfm=net10.0
```

Copy `bin/Release/<tfm>/` (`ArtOfWar.Naval.dll`, `meitou.json`, `config/`, `assets/`) into `mods/ArtOfWar.Naval/` of the game, with an
`ArtOfWar.Naval.mod` data file (it may be empty). Then enable it in `mods.cfg`.
