# Siege: wall materials and building destruction

Siege weapons damage town buildings, and a building that reaches 0 becomes its ruin. The rules are in `src/ArtOfWar.Core/Siege.cs`
(tested in `test/ArtOfWar.Core.Tests/SiegeTests.cs`); the game side is `src/ArtOfWar.Meitou/SiegeSystem.cs`. The full list of models still
to make (walls, castles, engines, elephants, boats, aircraft) is the "Art Of War Online: assets still to make" doc.

## The rule

A hit does **base damage × material multiplier**, taken from the building's strength. Meitou keeps a building's condition from 1 (whole) to 0,
so each hit lowers it by `damage / strength` (`Siege.Share`). A multiplier of 0 means that weapon cannot hurt that material at all.

| Material | Strength | Burns |
|---|---|---|
| Timber palisade | 400 | yes |
| Timber gate | 600 | yes |
| Rammed earth | 900 | no |
| Fired brick | 1200 | no |
| Iron-plated gate | 1500 | no |
| Dressed stone | 2000 | no |
| Iron-banded stone | 3000 | no |

| Weapon (base damage) | Palisade | Timber gate | Earth | Brick | Iron gate | Stone | Banded |
|---|---|---|---|---|---|---|---|
| Battering ram (120) | 1.5 | 2.0 | 0.5 | 0.75 | 0.5 | 0.25 | 0 |
| Elephant charge (60) | 1.0 | 1.0 | 0 | 0 | 0 | 0 | 0 |
| Traction trebuchet (180) | 1.25 | 1.0 | 0.75 | 1.0 | 0.5 | 0.5 | 0.25 |
| Counterweight trebuchet (300) | 1.25 | 1.0 | 0.75 | 1.0 | 0.75 | 1.0 | 0.5 |
| Catapult stone (150) | 1.25 | 1.0 | 0.5 | 0.75 | 0.25 | 0.25 | 0 |
| Fire pot (40, sets fire) | 1.0 | 1.0 | 0 | 0.1 | 0 | 0 | 0 |
| Ballista bolt (40) | 0.75 | 0.5 | 0 | 0 | 0 | 0 | 0 |
| Cannon shot (250) | 1.5 | 1.5 | 0.5 | 1.25 | 1.0 | 1.0 | 0.75 |
| Aerial bomb (350, sets fire) | 1.5 | 1.5 | 1.0 | 1.25 | 1.0 | 1.0 | 0.75 |
| Burning (20 a second, 8 s) | 1.0 | 1.0 | 0 | 0 | 0 | 0 | 0 |
| Ladder, siege tower | 0 | 0 | 0 | 0 | 0 | 0 | 0 |

Cannon shot and counterweight stones also hit other buildings within 40 units at half damage, bombs within 120.

## Which material a building is

By record id (`Siege.MaterialOf`), following [NAMING.md](../genesis/NAMING.md):

| Record ids | Material |
|---|---|
| `aow_wall_palisade*`, camp and timber buildings (`aow_hq_*`, `aow_camp_*`, `aow_house_*`, `aow_temple`, `aow_palace_hall`, any other `aow_`) | timber palisade |
| `aow_gate_*` (except `aow_gate_iron`) | timber gate |
| `aow_gate_iron` | iron-plated gate |
| `aow_wall_earth*`, `aow_house_earth*` | rammed earth |
| `aow_wall_brick*`, `aow_tower_brick`, `aow_castle_*` (not the keep), `aow_pagoda` | brick |
| `aow_wall_stone*`, `aow_tower_stone`, `aow_castle_keep`, `aow_paifang`, `aow_harbour*` | stone |
| `aow_wall_banded*`, `aow_wall_palace*`, `aow_palace_gate` | iron-banded stone |
| Kenshi's own buildings | stone |
| `aow_fig_*`, `aow_ammo_*` | cannot be damaged |

## Which projectile is which weapon

Kenshi's only projectiles are bolts. A siege engine is therefore a turret (or a weapon) whose `live ammo` mesh names the shot
(`Siege.WeaponOfAmmo`): `aow_ammo_stone` traction trebuchet, `aow_ammo_stone_heavy` counterweight trebuchet, `aow_ammo_stone_small`
catapult, `aow_ammo_iron` cannon, `aow_ammo_bolt` ballista, `aow_ammo_firepot` fire pot, `aow_ammo_bomb` aerial bomb. Kenshi's harpoon
turrets count as ballistae. Ordinary crossbow bolts do nothing to buildings.

## In the game

`SiegeSystem` runs in the tick (serial, `SlowWorld`), so every client of a shared world does the same and it enters the state hash:

1. Each tick it looks at the bolts (`CombatSystem.PublishProjectiles`) and takes the ones that stuck since the last look.
2. A siege shot hits the nearest town building whose origin is within 150 units, and splashes others as above.
3. The damage goes to Meitou's `world.Fixtures.DamageBuilding`. At 0 Meitou ruins the building: its ruin mesh shows, its doors and
   furniture go, and its residents move out.
4. Fire pots and bombs set timber burning for 8 seconds; a new fire hit starts the count again.
5. Rams and elephant charges have no projectile: code queues them with `SiegeSystem.Strike(building, weapon)`.

Limits that come from Meitou (0.28): only buildings of registered towns that are not the player's own, and that have a ruin (a
`destroyed mesh`, or a wall gate), can be damaged. Fires are not saved; a load puts them out. Needs Meitou 0.28.0 or later.
