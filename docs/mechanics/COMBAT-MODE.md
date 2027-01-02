# Combat mode

Status: first build, December 2026. It compiles against MeitouClient 0.31.1 (`Meitou.References`), and its rules, Lua brains and item list pass
their unit tests. **It has not been run in the game yet.** Code: `mods/meitou/ArtOfWar.CombatMode`.

Combat mode lets the player take direct control of one character and fight with it, in third or first person, on keyboard and mouse or a
controller. It adds light and heavy attacks, block, parry, riposte and dodge. Every action costs stamina, and poise decides who staggers. Both
pools come from the character's main stats. NPCs fighting near a combat-mode player get Lua brains that decide how they defend. Three stand-in
items put combat mode's gear in the game until the real art is made.

## Controls

| Action | Keyboard and mouse | Controller (Xbox names) |
| --- | --- | --- |
| Combat mode on/off (selected character) | F (rebindable) | D-pad up |
| Third / first person | V (rebindable) | View |
| Move | W A S D, relative to the camera | Left stick |
| Look | Mouse (the cursor is captured while combat mode is on) | Right stick |
| Light attack | Left click | RB |
| Heavy attack | Hold left click 0.35 s, then release | RT |
| Block (hold) / parry (tap just before the blow) | Right mouse button | LB |
| Parry | Q | LT |
| Dodge | Space | B |
| Lock on / off | Tab | R3 |
| Mount / dismount | G (rebindable) | Y |
| Strike left / right (riding) | Left click / right click | LB / RB |
| Shoot the bow (riding) | R | RT |

While combat mode is on, Space, Tab, Q and W A S D belong to combat mode (Space no longer pauses), and clicks on the world don't select or
move. Clicks on the HUD still work. The two toggles appear on the Controls page as "Combat mode" and "Combat mode: first / third person".

## Mechanics

All numbers below are defaults. `config/tuning.json` changes any of them without a rebuild. Stats are the game's own values, after injuries and
hunger (stored value × body scale × the medical stat multiplier).

| Pool or window | From | Default formula |
| --- | --- | --- |
| Max stamina | Athletics, Toughness | 60 + 0.8 × Athletics + 0.4 × Toughness (60 for a new character, about 180 at 100/100) |
| Stamina regen | Athletics, gear | 14 + 0.22 × Athletics per second, after 0.8 s without spending; 35% of that while guarding |
| Max poise | Strength, Toughness, gear | 30 + 0.5 × Strength + 0.7 × Toughness + gear |
| Poise regen | | 10 per second, after 2 s without being hit |
| Parry window | Dexterity, gear | 0.15 s + 0.003 s × Dexterity |
| Dodge invulnerability | Dexterity | 0.25 s + 0.002 s × Dexterity |
| Riposte window | Dexterity | 1.0 s + 0.01 s × Dexterity |
| Swing speed | Dexterity | × (1 + 0.0025 × Dexterity), × 0.75 heavy, × 0.6 exhausted, × 0.5 after being parried |

| Action | Stamina cost (less with the stat shown, down to half at 125) |
| --- | --- |
| Light attack | 12, Strength |
| Heavy attack | 26, Strength (deals 1.5× damage, 1.8× stagger) |
| Dodge | 20, Dexterity |
| Block | 6 + 12% of the blow's stagger, Melee Defence |
| Parry | 4, Dexterity |

- **Exhaustion.** At 0 stamina the guard breaks. For 1.6 s the fighter cannot defend, swings slower and hits for 80%.
- **Block.** Holding block makes the defender take the game's block technique for each blow. A fighter who can't block (unarmed) dodges instead.
  With no button held, a controlled character does not defend at all.
- **Parry.** A block that starts within the parry window before the blow lands is a parry. It costs little stamina, takes 25 poise from the
  attacker and leaves the attacker open for 1.2 s, unable to defend and slow to swing.
- **Riposte.** For a short window after a parry, the parrier's next hit on that attacker deals 1.6× damage (+0.006× per Strength). It deals
  3× stagger and always knocks the target down.
- **Dodge.** Uses the game's dodge technique and steps 3.5 m in the stick direction, or back from the target. Melee hits during the
  invulnerability window miss.
- **Poise.** While a fighter has poise, light staggers don't interrupt it and heavy staggers become light ones. When poise breaks, the hit
  knocks the fighter back and poise refills.
- **Attacks.** A light or heavy press makes the controlled character attack the locked target, or the nearest enemy in the move direction
  within 30 m. When the press runs out (0.9 s) the character stops attacking. It never starts a fight by itself.

Only fighters near a combat-mode player (within 60 m and in a fight) get stamina and poise. Fights elsewhere run exactly as the game runs them.

## Riding

G (or Y on a controller) mounts the nearest rideable animal of your faction within 4 m. G again dismounts. Without combat mode, right-click a horse of
yours and choose *Ride*: it turns combat mode on for the selected character and gets on that horse. Leaving combat mode, or the mount
dying or going down, also dismounts. `config/mounts.json` lists what can be ridden by race name: the War Horse (below), which needs a saddle, and bulls
and garrus, which do not. A panicked horse can bolt with its rider (no steering until it calms) or throw it.

- **Riding:** the rider sits on the mount's back bone (Meitou bone anchors: `DrawAnchor`, set each tick), held by the mod (`ModHold`) at the
  mount's place. The mount walks where the stick or WASD points, with a longer lead than on foot. A riding clip and a saddle mesh can be set
  per mount kind.
- **Strikes from the saddle:** a strike hits the best enemy within 3.2 m on that side of the mount's spine (not straight ahead, not behind). It
  deals 22 × (1 + 0.01 × Strength), costs 14 stamina (less with Strength) and has a 0.9 s cooldown.
- **Bow:** shoots the locked target, or the nearest enemy ahead of the camera, within 60 m. It leads a moving target with the game's turret
  aim (`GunAim`). It deals 28 × (1 + 0.008 × Dexterity), costs 10 stamina (less with Dexterity) and has a 1.4 s cooldown.
- Strikes and arrows are the game's bolts fired in the rider's name (`CombatSystem.ModShot`), so armour, the hit filters, XP, crime and
  relations work as they do for a crossbow bolt. A strike is a fast, short bolt along the swing, with no animation of its own yet, so
  the rider's arm does not move. Arrows fly as the game's bolt until `arrowMesh` in `config/mounts.json` names the pipeline's arrow.
- A rider never starts a melee fight of its own and doesn't block or parry while mounted.
- Not saved: a loaded game starts everyone on foot.

## Horses

`config/horses.json` makes the **War Horse** in the data phase: race `aow_warhorse` and two animals of it, `aow_warhorse_animal`, which wears nothing,
and `aow_warhorse_armoured`, an army's, which wears barding. They are copies of the Bull (else Garru) records, drawn with the pipeline's stand-in horse
(`assets/aow_warhorse.mesh` on its own `aow_warhorse.skeleton`, with its clips `idle1`, `idle2`, `walk`, `run`, `attack1`, `attack2`, `gotosleep`,
`sleep`). What they wear are copies of the Bull or Garru Backpack: `aow_riding_saddle` and `aow_warhorse_barding`. Swap the art by changing `files`;
the ids stay, so saves keep their horses.

**Where horses come from**

- **Wild:** Wildlife squads, *Wild Horses*, are added to the roaming spawns (`homeless spawns`) of every biome whose **climate** lets a horse
  live, as many and as large as the land carries: herds of 5 to 10 and three squads in ten on the richest grass (`aow_wild_horse_herd_many`),
  3 to 7 on middling land (`aow_wild_horse_herd`), 2 to 4 and seldom met in deserts and swamps (`aow_wild_horse_herd_few`), none where the
  land is acid, ash or dead. The rule, the lands and what the game made of them are in [HORSES.md](HORSES.md#where-horses-live).
- **Horse dealers:** stables in the towns (a house with a paddock), *Horse Traders* who roam with a wagon wherever the Merchant Nomads roam, their camps
  in the wilds, and the livestock caravans (*Merchant Nomads* lead 1 to 3 horses). Each horse has its own price, and all of them buy horses too
  ([HORSES.md](HORSES.md#horse-dealers)).
- **Armies:** the game's roaming military squads take war horses along, by the land they are of, and their people ride them on the march
  ([HORSES.md](HORSES.md#war-horses-and-riders)).
- **Trainers:** horse trainers who are no player's break wild horses in for their faction ([HORSES.md](HORSES.md#the-horse-trainers-trade)).

**Each horse is its own animal.** Its speed, strength and fear come from its age (the game's animal age: 0 a foal, 1 grown, 1.5 old), how
young it still is, its combat experience and a breed rolled from its lasting id (each factor 0.85 to 1.15, the same horse always the same):

| | Foal (0.2) | Young (0.8) | Prime (1.1) | Old (1.5) | Experience |
| --- | --- | --- | --- | --- | --- |
| Speed | x0.80 | **x1.10** | x1.01 | x0.75 | up to +5% |
| Strength | x0.59 | x1.00 | x1.00 | x0.80 | up to +15% |
| Fear | 1.45 | 1.00 | 0.94 | 0.85 | up to -70% |

(The game's own animal-age multiplier applies to every stat on top, so a foal is also weaker in the game's sense.) Experience is
"battles": seconds lived under danger and hits taken; at 20 points a horse is 63% seasoned. It is saved in the horse's STATS record
(`aow horse battles`). Speed reaches the game through athletics (the race runs at 90 to 190 by athletics, a human 70 to 120), strength
through strength and carry capacity, all under the key `artofwar.combatmode.horse` (Meitou stat and carry modifiers).

**Horses don't fight.** A horse never starts a fight, on its own or under a rider (the engagement filter refuses it). Instead, twice a second it
reads the danger around it within 30 m: enemies it or its rider senses that are fighting (0.2 each; a stranger walking up is no danger, so a tamer can approach), other fights (0.08 each) and a hit on it or its rider in the
last 3 s (0.7). Panic builds as danger x fear, eased by the rider's Horse Whisperer, and fades by a quarter each read. Past 1 the horse **bolts**:
it gallops up to 45 m away from the danger, by a way that is clear, and won't take the rider's steering for 4 s. A ridden horse may first **throw** its rider (35% at the
threshold, more past it, less with skill): the rider is set down with no poise and out of breath for 1.5 s.

**Horse Whisperer** is a skill in the stats window (Thievery column, under "Riding"; up to Combat Mode 0.2.0 it was called Beast Taming, and a save keeps
the levels). It calms the horse you ride (up to 75% less fear at 100), lowers the throw chance and is what **tames** a wild horse: right-click it and
choose *Tame*, sneak up on it with nobody else near, and ride it out while the bar fills, try after try
([HORSES.md](HORSES.md#taming-a-wild-horse)). Taming trains it, and so does riding through danger.

**A horse is ridden with a saddle.** Right-click one of your own and choose *Ride*, or press the mount key beside it. Without a saddle or barding in its
pack slot it cannot be ridden ([HORSES.md](HORSES.md#saddles)).

Every number is in `HorseTuning` (`Rules/HorseRules.cs`) and can be overridden in `horses.json` under `tuning`. The panel of a horse shows its
age word, Speed, Strength, Fear, Battles, Size, Beauty, what it is worth and its saddle. Who owns what and what horses are about crosses from a server to
the players who joined as one small record, the *horse board* (`Rules/HorseBoard.cs`): the rows, the panel lines, the notices and the console commands
read it, so they work there too.

## Lua combat brains

`lua/brains/*.lua` decide, five times a second, how each tracked NPC meets the nearest combat-mode player. Each file returns a table with `name`,
`priority`, an optional `match(me)` and `decide(me, foe, ctx)`. The highest-priority brain whose `match` passes is used. `decide` returns
`{ guard = "auto" | "none" | "block" | "parry" | "dodge", heavy = bool, retreat = bool }`.

- `me` and `foe` have `stamina`, `max_stamina`, `poise`, `max_poise`, `exhausted`, `open`, `attacking`, `blocking` and `stats` (`strength`,
  `toughness`, `dexterity`, `athletics`, `melee_attack`, `melee_defence`). `foe.distance` is in world units (10 per metre).
- `ctx.roll()` and `math.random()` give the same numbers for the same tick and fighter on every machine, so fights replay and stay in step
  in multiplayer. `tuning` holds every tuning number.
- When a brain asks for a parry, a dexterity roll decides whether it lands: 30% + 0.4% per Dexterity point.
- Brains run in MoonSharp, the Lua runtime the game ships, sandboxed with no io, os, load or require. A decision that runs past 20,000
  instructions is cut off, and that brain is turned off for the world, with a log line.
- Shipped brains: `default` (blocks swings, punishes openings, backs off when tired), `duelist` (priority 10, for Melee Defence ≥ 40 and
  Dexterity ≥ 30: parries and dodges, presses broken poise), `brute` (priority 5, for Strength ≥ 45 and Dexterity < 30: heavy blows, little
  guarding).

## Stand-in items

`config/stand-ins.json` lists combat mode's items. In the data phase, each one is made as a copy of a vanilla record, using the first `template`
name found or else the first record of its type that has a mesh. The copy gets its own id, name and description, so the item can be traded,
looted and worn before its art exists.

| Id | Item | Effect | Pipeline path |
| --- | --- | --- | --- |
| `aow_cm_stamina_tonic` | Stamina Tonic | Drink: +60% stamina, ends exhaustion | Prop |
| `aow_cm_guard_bracers` | Iron Guard Bracers | Worn: +20 poise | Worn |
| `aow_cm_duelist_sash` | Duelist's Sash | Worn: +6 stamina regen/s, parry window +0.05 s | Worn |

**Art in the mod (December 2026):** `assets/` holds Kenshi meshes the asset pipeline made: the Stamina Tonic's held and ground meshes with
their own textures, wired into `config/stand-ins.json`, and a saddle and an arrow, wired into `config/mounts.json`. All are rigid models in
Ogre's `[MeshSerializer_v1.100]` format. Each one names its own material in `assets/aow_combat_standins.material`, which inherits Kenshi's
`StaticObject` template and sets its texture units. That template is untested against the game's real `objects.material`. The bracers, the sash and the horse wait on Kenshi's skeleton files.

**Swapping in the real art:** put the record's file fields in the item's `files` (for example `"mesh"`, `"ground mesh"` and `"icon"`), or make
the record under the same id in a data mod. A data mod that already has the id wins, and the stand-in is not made. Ids don't change, so saves
keep their items. Each entry's `pipeline` block holds the Three Kingdoms pipeline prompt. The pipeline makes GLB and FBX files. Kenshi needs Ogre
`.mesh` files, and the pipeline has no `.mesh` export yet.

## What it uses in Meitou

| Feature | Meitou surface | Public API? |
| --- | --- | --- |
| Stamina, poise, parry, riposte, dodge | `ICombatDefenceFilter`, `ICombatDefenceObserver`, `ICombatHitFilter`, `IBlowReactionFilter`, `ICombatSpeedFilter`, `ICombatEngageFilter` | Yes |
| Movement, attacks | `World.GiveOrder` (`MoveCusOrdered`, `MeleeAttack`) from the mod's tick system | Yes |
| Player input to the world | `SimCommand`s, registered as networked commands (`RegisterCommand`, API 9) with a seat-owns-character check | Yes |
| Toggles | `AddKeyAction` (Controls page) | Yes |
| HUD | `AddCharacterPanelLines` (stamina and poise bars), `ModFrame.Notify` (parry, riposte, guard break) | Yes |
| Keys while active | `AddKeyInput` | Yes |
| Stand-in items, tonic | `IModDataPhase`, `AddItemUse` | Yes |
| Horses: records and spawns | `IModDataPhase` (`Add`, `Edit` of BIOME_GROUP `homeless spawns`, SQUAD_TEMPLATE `animals`, TOWN `residents`) | Yes |
| Horse speed, strength, carrying | `Stats.Modifiers`, `Stats.CarryModifiers` | Yes |
| Horse experience in the save | `world.SaveFields` (STATS record), breed from `world.LastingIds` | Yes |
| Horse Whisperer | `AddSkill` | Yes |
| Taming | `AddCharacterMenuVerbs`, `ModTaskBar`, `AddConsoleCommand`, `ModHold`, `DrawAnchor`, `ModClip`, joining via `DialogueSystem.JoinPlayer`, naming via `OpenAnimalEditor` | Menu, bar, hold, clips and console yes; joining and naming **No**, internal |
| What a joined player sees of horses | `RegisterSnapshotExtra` with a codec | Yes |
| Horses at their own price in the "Buying Animals" window | Harmony postfixes on `CharacterTrading` (`AnimalPrice`, `AnimalPanel`, `AnimalsForSale`, `BuyAnimals`) | **No**, internal; without them the window keeps the game's own prices |
| Buying and selling | `RegisterCommand`, `DialogueSystem.JoinPlayer`, `SquadManagement.Dismiss`, `PopulationSystem.Defect` | Command yes; the rest **No**, internal |
| The stables on the map | `leveldata/` beside the `.mod` file (`LevelEdits`), TOWN `residents`, SQUAD_TEMPLATE `building`, `layout interior`, `vendors` | Yes |
| The paddock | `CharacterTable.Place`, `World.GiveOrder`, `IWalkability` | Yes |
| The wagon and the war saddle | `CharacterCold.SetBoneMesh` | Yes |
| Saddles at the bench | `IModDataPhase` (FUNCTIONALITY `backpack crafts`, CONTAINER `ingredients`, VENDOR_LIST) | Yes |
| Trainers who are no player's | `World.GiveOrder`, `PopulationSystem.Defect` into their squad or a new one (`world.Squads.Add`), `world.CharacterTags`, `ModSkill.Set` | Yes, but the new squad: **No**, internal |
| A trainer in every town | `ITownLifecycleObserver`, `PopulationSystem.SpawnPlatoon`, `Platoon.ModTags`, `HoldPlatoon` | Yes |
| War horses of the game's armies | `IModDataPhase` (`Edit` of SQUAD_TEMPLATE `animals` where `roaming military`) | Yes |
| Riders who are no player's | `CharacterCold.ModHold`, `DrawAnchor`, `CharacterTable.Place` | Yes |
| The census | plain file output from the tick system (`AOW_HORSE_CENSUS`) | Yes |
| Fear | `CharacterFacts.Senses`, `ICombatHitObserver`, `ICombatEngageFilter` | Yes |
| Lua | MoonSharp from the game's reference set | Yes (library) |
| Third and first-person camera | Harmony prefix on `CameraRig.Update`; head bone from `ModContext.DrawnAt(EffectAnchor.Bone(id, "Bip01 Head"))` | **No**, internal |
| World clicks off while active | Harmony prefix on `PlayerInterface.MouseDown`/`MouseUp` | **No**, internal |
| Controller, raw mouse look | The Vulkan host's Silk.NET input context (`GameLoop._silkInput`) | **No**, internal |

Internal pieces sit behind `Host/HostBridge.cs`, and each fails soft: a game update that moves them logs a line, and combat mode keeps working
without that piece. They need `MeitouPublicized`. If Meitou later adds a camera hook or gamepad input for mods, swapping them should be small.

## Limits and next steps

- **Fighting in person has not been run in the game.** Next is a playtest with a screen, with the checklists below. The horses have run in the
  real game, without graphics, on 2026-12-30: the herds over the whole map, the trainers, a horse broken in for a faction and for a player, the
  war horses and their riders, saving and loading ([HORSES.md](HORSES.md#the-test-in-the-real-game)). How any of it looks was not seen.
- **Animations are the game's own.** Attacks, blocks and dodges play Kenshi's techniques. Dodges get a sidestep on top. A dodge roll, a parry
  clip and a riposte finisher need new animations, through `skill category animation override` or an `IAnimationSource` (Meitou docs
  "Animation").
- **First person** puts the eye at the head bone. The character's own head and hair may clip into view until a "hide head" pass or a near
  plane change is added.
- **Controller on macOS:** the Metal host has no Silk.NET input context, so a controller doesn't work there yet. Keyboard and mouse do.
- **Multiplayer:** the commands are networked and checked per seat, so the server applies a joined player's input. Other seats' stamina and
  poise bars are not replicated yet; that needs a networked snapshot extra (`RegisterSnapshotExtra`). Not yet tried on the dedicated server.
- **No sprint.** Kenshi characters already run. A stamina-costing sprint needs a movement speed hook.
- **Ranged weapons:** a dodge's invulnerability skips melee hits only. Bolts follow the game's rules.

## Horses: in-game checklist

1. Start a game and check the log: `horses: aow_warhorse "War Horse" made from ...`, the number of biomes the wild herds roam, the caravans and
   the stable towns. A line saying a template was not found means a name in `horses.json` needs changing for this install.
2. `animalage` on a horse (dev console) and its panel: Speed, Strength and Fear should follow the table above.
3. Find a wild herd, right-click a horse and choose *Tame*. The character sneaks up; the horse's panel shows its Alarm. Reached unnoticed: the character
   sits on its back, the horse bucks and the bar fills over it. It ends with another try, a fall, or the naming page. Then the same with a second
   character walking up: the horse is spooked. The console's `horses`, `horse-tame <c:slot.gen>` and `horse-news` do the same without the mouse.
4. Go to a stable (The Hub's is east of the town): the house with the animals' sign, the paddock with its awnings, the horses in it. Right-click one: *Buy*
   with its price. Talk to the Horse Dealer: the buying window shows the same prices. Right-click your horse beside the dealer: *Sell to ...*.
   Right-click the bought horse: *Ride* is greyed until it wears a saddle. Meet Horse Traders on the road: one horse draws the wagon.
5. Watch a town's Horse Trainer near wild horses: he walks to one, the *Taming* bar fills, and the horse is his faction's (the log says so).
6. Meet an army on the road (a Holy Army Patrol in Okran's Pride): it has horses, and its soldiers sit on them while it marches and get off to
   fight. Check where they sit and how the horse moves under them.
7. Ride into a fight: the horse never attacks; a young one panics and bolts or throws you; a seasoned one stays.
8. Check the horse's look: the stand-in horse should walk and gallop with its own clips. If it stands in its bind pose, the bull's ANIMATION
   records name clips the horse's skeleton lacks: rename the clips in the pipeline or re-skin the horse on `bull.skeleton`.

## Riding: in-game checklist

1. Buy or tame a horse (or own a bull or garru). Put a character in combat mode next to it and press G: the rider sits on its back and the HUD says "mounted".
2. WASD or the left stick steers the mount. G again sets the rider down beside it.
3. Ride past an enemy: a left or right click hits only an enemy on that side, and the hit shows in the combat log.
4. Lock on (Tab) and press R: an arrow flies and leads a running target.
5. If the rider sits too high or too low, tune that mount's `offset` in `config/mounts.json`. If the bone name is wrong for the race, the rider
   is drawn at the mount's feet; fix `bone`.

## In-game test checklist

1. Enable `ArtOfWar.CombatMode` in `mods.cfg`, start a game, select a character and press F. The camera goes behind the shoulder, and the
   character panel shows Stamina and Poise bars.
2. W A S D walk relative to the camera, and the mouse turns it. Press V for first person. F again hands the camera back where the character stands.
3. Pick a fight with a weak NPC. Left click attacks, and stamina drops per swing. Hold right click and watch blocks drain stamina. Tap right
   click just before a blow: "Parry!" shows, then a left click within a second gives "Riposte!" and a knockdown.
4. Space dodges: stamina drops, the character steps aside, and a swing in that window misses.
5. Run stamina to 0: "Guard broken" shows, and the character can't defend for about 1.6 s.
6. A gamepad (Windows/Linux) does the same with the sticks and buttons in the table.
7. Trader or console: give `aow_cm_stamina_tonic`, `aow_cm_guard_bracers` and `aow_cm_duelist_sash`. Wearing the bracers raises max poise by
   20, and drinking the tonic refills stamina.
8. The game log has a `brains: duelist (10), brute (5), default (0)` line and no "bridge off" lines.
