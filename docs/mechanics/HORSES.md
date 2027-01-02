# Horses: taming, dealers, saddles, herds and mounted armies

Horses live in the world as animals of their own, wild in herds where the climate lets them. A player's character tames one by sneaking up on it and
riding it out, or buys one from a horse dealer, and rides it with a saddle. Horse trainers break horses in for a faction. The nations keep them in
stables, and their armies ride them to war. The nations' side is built in `strategic-server/src/horses.js` and, the same to the last bit,
in `src/ArtOfWar.Core/Horses.cs`; the animals, their herds, the trainer's trade and the riding are the Combat Mode mod's
(`mods/meitou/ArtOfWar.CombatMode`, [COMBAT-MODE.md](COMBAT-MODE.md)); the client shows a nation's horses on its **Places** page.

It was asked for on 2026-12-30: horses must exist in the game as living, interactive NPCs with abilities and statistics; some people with a
specialty, such as a horse trainer, turn a free horse into a faction's horse; every army uses horses in war, and that must be as plain to whoever
plays and travels the world; and some places have few horses, by their climate and biome.

More was asked for on 2027-01-02: that anybody can tame a horse by sneaking up on it and riding it out, with a skill of its own that grows by it; that
the tamed horse is named and its stats seen; that horses are bought and sold at a stable with its house or at a nomads' camp with its wagon, each at a
price that its size, speed and beauty make; and that a horse is ridden with a saddle, sewn from a blueprint those dealers sell. See
[Taming a wild horse](#taming-a-wild-horse), [Horse dealers](#horse-dealers) and [Saddles](#saddles).

## The nations' horses

### Herds by the land

Wild horses live round every place, as many as its land carries. A herd breeds towards that number (0.4% a day while it is small) and a few
strays wander in each day, so a land that was emptied is not empty for good. A new world starts with six tenths of what its land carries.

| Land | Carries | Wild horses round a place at most |
|---|---|---|
| Plains | all | 300 |
| Hills | 0.7 | 210 |
| Forest | 0.35 | 105 |
| Desert | 0.25 | 75 |
| Mountain | 0.2 | 60 |
| Swamp | 0.1 | 30 |

In the game the land is the game's own: see [The nations follow the game's land](#the-nations-follow-the-games-land).

### Horse trainers

`horse_trainer` is a job of the court, like gatherer or soldier (`assign_job`). Where a trainer stands, in a place of their nation, they break in
`0.4 x (0.5 + skill)` wild horses a day: between 0.2 and 0.6. All the trainers of a place together take at most 2% of its herd in a day. The horses
go to the nation's **stables**, which hold 60 horses for each place it has; the trainers rest when the stables are full.

A court keeps trainers as it keeps the other trades (6% of a warmonger's people, 4% of a builder's or an opportunist's, half as many again in war),
and none when no land of the nation feeds a herd. A court of six or more workers with pasture always keeps one: somebody idle, else the least skilled
of the trade it has most too many of. Trainers move to the nation's best pasture when they stand outside its land or on pasture under half as good.

A nation with nobody of the trade is not without horses: its ruler sees to the horses of the capital, at half a trainer's pace.

### Mounted armies

- **Raising.** An army takes all the horses it can use when it is raised: half its men at most, of those the stables have. `raise_army` may say
  `horses` (a number, 0 for an army on foot); more than half the men is refused.
- **Remounting.** An army that stands in a place of its own nation takes fresh horses from the stables: the `remount` order (`amount`, or all it can
  use), for whoever commands the army. The AI's idle armies at home do it each day.
- **The charge.** A horse counts 0.6 of a man in the army's attack, times what the ground lets beasts do (plains 1, desert 0.9, hills 0.8, forest
  0.6, mountain 0.5, swamp 0.4). Horses and the kit's beasts together add 40% at most. Men are used to horses: they frighten nobody as elephants do.
- **The march.** A mounted army marches faster: a quarter of the days saved when every horse it can use is under a rider, less in proportion. A
  General of Cavalry's own bonus multiplies with it.
- **Sieges.** Horses climb no walls: against a place they count for nothing.
- **Losses.** Horses fall with the men, in the same proportion. A routed army keeps seven in ten. No army has more horses than half its men: when
  hunger or desertion thins it, the horses over are lost.
- **Coming home.** The horses of an army sent home go back to the stables, and so does the share of those left with a garrison (`station_troops`).
  A unit detached takes its share of the horses with it, and armies that join put theirs together.

### What a member sees and may order

`GET /v1/realm` (and the C# `Realm.Of`) says:

- `horses`: `stock` (horses in the stables), `stables` (their room), `trainers` (how many of the court have the trade and are free), `most` (the
  share of an army that may ride, 0.5);
- of each army, `horses`; of each place, `herd` (the wild horses round it) and `pasture` (how many its land carries);
- `remount` among the orders of whoever commands an army.

The client's **Places** page shows all of it: the wild horses round each place, a panel with the stables and the trainers, each army's riders, and a
**Remount** button for an army that stands at home while the stables have horses.

### What it did to the worlds

Thirty worlds of 2,500 days, against the same thirty before horses: every figure the worlds are watched by stayed within 1.6 standard errors (wars
+3%, places captured +3%, nations gone +9%, nations founded +7%). 87% of the days armies spent in the field were spent mounted (81 to 90% across
the worlds), 82% of the armies were raised with horses, and riders were 22% of the men. A world ended with about 17 trainers and 1,650 horses in
its stables. Two rules that were tried were dropped for what they did to the worlds: a trainer forced on every court (nations gone +16%) and horses
that count at sieges (collapses +57%).

## In the game

### Each horse is an animal

A horse is an animal of the game like any other, of the **War Horse** race, with the game's own stats (strength, toughness, athletics...) and a body
that can be hurt, healed and killed. On top of that each one has its own **age** (a foal, young, in its prime, mature, old), a **breed** rolled once
from its lasting id, **speed** and **strength** that come from both, a **fear** that youth raises and battles lower, and its **battles** themselves,
kept in the save. A frightened horse bolts, or throws its rider. The figures are in [COMBAT-MODE.md](COMBAT-MODE.md#horses); the character panel
of a horse shows them.

### Where horses live

How many wild horses roam a biome follows its **climate**, read from the game's own data: how green, arid or swampy its ground is, how much water
it has, whether its ground and water are acid, and what its weathers do. One figure comes of it, from 0 to 1:

    how well a herd lives = pasture x water x (1 - acid) x storms

    pasture = the most of: green, 0.6 x arid, 0.2 x swamp
    water   = 0.25 + 0.75 x (water, up to 1)
    acid    = the most of: acid ground, the strongest acid rain, 0.6 x acid water
    storms  = 1 - 0.35 x the strongest sandstorm

| Land | From | Herds | Their share of the biome's roaming squads |
|---|---|---|---|
| **Many** | 0.6 | 5 to 10 horses | 30% on the best land |
| **Some** | 0.3 | 3 to 7 | in proportion: 30% x the figure |
| **Few** | 0.15 | 2 to 4 | in proportion |
| **None** | below | | none |

Of the game's 72 biome groups, 8 carry many (Arm of Okran, Empire, Hidden Forest, Okran's Pride, Fishman Island, Fog Islands, Gut, The Shrieking
Forest), 24 some (the Border Zone's neighbours, the coasts, Shem, Vain, the Hook...), 13 few (the Border Zone, the Great Desert, Stenn Desert, the
Swamp, Heng, Skimsands...), and 27 none (the Ashlands, the Deadlands, the Iron Valleys, Venge, the acid and the dead lands). The herds are added to
each biome's own roaming squads; every squad that roamed there before still does. `config/horses.json` holds every figure (`habitat`, `herd`), a list
of biomes that always have some, and one of biomes that never have any.

### Taming a wild horse

Any of a player's characters may try. How it goes is a matter of two of their skills: the game's own **Stealth**, and **Horse Whisperer**, which the
mod adds to the stats window (Thievery column, under "Riding"). Select the character, right-click a wild horse and choose *Tame*.

1. **Sneak up.** The character goes up to the horse sneaking. A wild horse notices any character of any player within 30 m and **bolts** once it has
   noticed enough; its panel shows the **Alarm** growing. Somebody who walks upright is noticed within a second. Somebody who sneaks has from 3.5 s
   (Stealth 0) to 14 s (Stealth 100) in front of the horse, up to two and a half times that right behind it, and twice that at the edge of the
   30 m; a skittish horse takes less time. What it has noticed fades in four seconds once nobody is near. A horse that bolts gallops up to 45 m away,
   by a way that is clear, and alarms those within 15 m of it; nobody gets on its back until it stands again.
2. **Nobody else near.** Every character of every player counts: a second one who comes close fills the Alarm too, and while the horse is being ridden
   out, somebody who comes near spooks it and the rider is thrown.
3. **Ride it out.** Reached unnoticed, the character gets on its bare back. The horse bucks and jumps, and a bar like the one for picking a lock fills
   over it, 8 s long with no skill and 3 s at 100. When it is full, the game rolls:

   | | Chance |
   |---|---|
   | The horse gives in | (0.25 + 0.0065 x Horse Whisperer) / the horse's fear |
   | Otherwise the rider is **thrown**, and the horse bolts: start over from the approach | 0.5 x fear, up to 75% less with Horse Whisperer |
   | Otherwise **another try** starts by itself, with a new bar | the rest |

4. **Every try teaches.** Getting on gives 0.3 of Horse Whisperer, a try that fails 0.6, a horse tamed 2. Riding through danger trains it as well, and
   so does standing within 40 m while somebody else breaks a horse in (2 a horse, up to 20).
5. **Name it.** A tamed horse joins the player's squad and the game's own page for a new animal opens, where it gets its name. Its panel shows what it
   is: age, speed, strength, fear, battles, size, beauty, what it is worth and what it wears.

The notice line says what happened at each step. *Tame* on the horse the character is at already calls it off. The console's
`horse-tame <c:slot.gen>` does what the row does, `horses` lists the wild horses in sight with their alarm, and `horse-news` what happened lately. How
long each thing takes and every chance is in `tuning` (`config/horses.json`).

### The horse trainer's trade

Among those who are no player's, breaking in a wild horse is a trade: a **horse trainer** is somebody whose Horse Whisperer is 20 or more
(`trainerSkill`). They need no stealth: horses let them near.

- **Who they are.** The leader of every squad of **Horse Traders** has the trade, and **every town or village of a people that
  rides, on land where horses live, keeps a Horse Trainer of its own faction**: a squad of one (`aow_horse_trainer`), put there when the town
  first loads and found again by its squad's tag after a load. Each has a skill of their own between 40 and 75, the same for good. Anybody else
  whose Horse Whisperer is high enough counts too. Every two seconds each of them who is free (in no fight, not down, keeping fewer than six horses,
  those of their squad and those they broke in, and rested 40 s from the last horse) goes for the nearest wild horse within 150 m that nobody is
  at: they walk to it, by whatever way leads to the ground it stands on, calm it for some seconds and roll the same chance. A horse they could
  not come near in 60 s they let be for five minutes. A trainer who is only on the way makes room for a player's character who goes for the same horse.
  A town whose trainer was killed gets another when it next loads; one whose town changes hands stays of the faction that put them there.
- **A faction's horse.** The horse they break in leaves Wildlife for **their faction**: into their own squad where the game lets a newcomer in (a
  squad made in this session), else into a squad of its own beside them, a *string* (`aow_faction_horses`), whose horses keep within 22 m of their
  keeper while the keeper is about (the game takes no newcomer into a squad it loaded from a save). The horse carries its keeper's lasting id as a tag, saved with it. The log says each one:
  `horses: <trainer> of <faction> broke in a wild horse (c:12.0): it is <faction>'s now`.

### What a horse is worth

Every horse has its own **price**. Its *size* (0.92 to 1.08 of an average horse) and its *beauty* (0 to 100, most of them middling) are rolled from its
lasting id like its breed, so they are its own for life; beauty shows less in a foal and an old horse. Then:

    worth = 12,000 x speed^4 x strength^2 x size^3 x (0.5 + 1.5 x (beauty / 100)^1.5) x temper x battles x age

A calm horse is worth up to a fifth more and a flighty one up to 30% less, a war-hardened one up to a quarter more, a foal 30% of what it may become and an
old one 40%. Speed counts most, so most horses cost a few thousand cats and a few cost several times that. The panel says what people call it:

| | Worth against 12,000 | |
|---|---|---|
| A nag | under 0.5 | |
| Common | 0.5 to 1.6 | |
| A fine horse | 1.6 to 3 | |
| Sought after | 3 to 5 | about one grown horse in thirty |
| A heavenly horse | over 5 | the best there are |

### Horse dealers

Two kinds, and both **buy and sell**:

| | A stable | Nomads |
|---|---|---|
| Where | In a town: The Hub, Squin, Stack, Admag, Blister Hill, Bad Teeth, and Shark in a swamp house; at World's End the traders stay without a house | On the road, and in a camp in the wilds |
| What it is | A **house** under the animals' sign and, beside it, a fenced **paddock** with awnings and a feeder, where the horses stand | *Horse Traders* with a **large covered wagon** full of their goods, drawn by one of their horses; in a **camp** the wagon stands among tents and a fire |
| Horses | 4 to 8, room for 12 | 3 to 5 on the road, 2 to 5 in a camp, room for 6 |
| Asks | 1.2 x the horse's worth | its worth |
| Pays | 0.55 x | 0.45 x |

The game's livestock caravans (*Merchant Nomads*) lead 1 to 3 horses as well and deal as nomads do.

- **To buy**, right-click a horse that a dealer has for sale (*Buy*, with its price), within 25 m of the horse or of the dealer. Or talk to the dealer: the
  game's own "Buying Animals" window shows each horse at its own price, with its speed, strength, size and beauty. A horse keeps its skills when it is
  bought (the game cuts those of other animals to a quarter).
- **To sell**, bring a horse of yours to a dealer and right-click it: *Sell to ...*, with what they pay. They take no more than they have room for.
- **The horse that draws the wagon** is not for sale. If it is lost, another grown horse of the string takes its place.
- **Their goods:** saddles, now and then barding, the **blueprints** of both (about 3,600 and 13,500 cats), fabrics and leather; the wagon on the road
  carries food and first aid as well. Right-click the dealer, *Trade*. A stable keeps the hours of the game's own shops: it is open from 6 to 23, and its
  people sleep the rest of the night. A horse in the paddock can be bought at any hour.
- The console's `horse-dealers` lists the dealers of the loaded world with every horse and price, and `horse-deal <c:slot.gen>` buys or sells.

The houses and paddocks stand on the game's map as level data of the mod (`leveldata/`, six zones), made by `tools/meitou/Stables`: for each town it
picks the flattest free ground inside the town's circle, off the roads and away from every building and rock. Each house has a number of its own, by
which a save names it as its people's home. `stables.json` beside them says where each house and paddock is: the game would have the horses in the house
with their people, and the mod keeps them in the paddock. The stable's people choose their house before everybody else of the town does.

**In a world made before this**, the house and the paddock stand there as in a new one, and the stable's people move in when the town next loads, as
residents like any other shop's. Camps are laid when a world is made, one in twelve of a land's camps where horses live well and one in twenty-five
where few do, so a world made before has none.

### Saddles

**A tamed horse is ridden with a saddle.** Without one *Ride* is greyed and says so, and the mount key tells the same.

| | Riding Saddle | Lamellar Barding |
|---|---|---|
| What | A leather saddle over a cloth pad, with small bags (8 x 4) | A war saddle with lacquered armour, with a pack bull's bags |
| Costs about | 2,400 | 9,000 |
| Made from | 2 fabrics, 3 leather | 6 fabrics, 12 leather |
| Worn by | the players' horses | the armies' horses |

- **Put it on** as a pack animal's bags: open the horse's inventory and put the saddle in its pack slot.
- **Ride it:** right-click the horse, *Ride*. The character fights and rides in person from then on ([COMBAT-MODE.md](COMBAT-MODE.md)); the mount key (G)
  does the same there, and both get off again.
- **Make one** at the **leather armour bench**, once its blueprint is known: stables, camps and caravans of horse traders sell the blueprints, and a
  right click on one in the bags reads it. A piece takes a smith four hours at a bench with electricity, and its materials cost about three quarters of
  what the piece does.
- Bulls and garrus are ridden as before, without one. A wild horse wears nothing.

### War horses and riders

- **The game's armies take war horses along.** Every squad the game's data marks as roaming military that takes the road (the Holy Nation's and
  the United Cities' armies and patrols, the Shek's attacks, the Anti-Slavers, the raiders...) gets horses among its animals, by its people and by
  the best horse land of the biomes it roams: a horse for every two people on rich land, three for ten on middling land, three for twenty in a poor
  one, none where no horse lives. An army that roams no biome of its own is of the land of its faction's other armies. A squad a town keeps and that
  roams nowhere (a garrison, a headquarters, a watchtower) has none, and Fogmen, the hives and the machines do not ride. With the game's own data
  that is 45 kinds of army with horses (10 of rich land, 16 of middling, 19 of poor) and 7 garrisons without.
- **Their people ride.** In any squad that has horses and is no player's (an army, a caravan, the horse traders), people get on the free horses
  within 6 m of them once the squad has marched for 6 s, outside every town (30 m round a town's buildings count as the town): the squad's leader
  walks, and the horses follow the leader as any animal of a squad does. A rider gets off at the first danger its horse feels, to fight on foot;
  when the squad has stood for 8 s; when it comes into a town; or when its horse has fallen 45 m behind. A horse that panics bolts as any horse
  does. `npcRiding` in the tuning turns this off.
- **An army's horses wear the lamellar barding**; those of traders, trainers and wild herds come bare.
- **A player's own** ride a [saddled](#saddles) horse with the right-click row *Ride* or the mount key (G), fight from the saddle and shoot a bow:
  [COMBAT-MODE.md](COMBAT-MODE.md).

### The nations follow the game's land

Where the game hosts the nations and they stand on its towns ([CITIES.md](CITIES.md#in-the-game)), the land round each place is the game's own: the
share of its biome's roaming squads that are wild herds, against the share on the best land (`herdShareAtBest`, 0.3), says how many horses it
carries, in place of the terrain the strategic world made up. A nation of the green north has herds of 300 round its towns and fills its stables;
one of the Great Desert has herds of 60, and one of the Ashlands none at all. A herd larger than its land now carries is down to it the next day. The
log says it once: `horses: the game's biomes say what the land round N places carries (M of them carry none)`. `herdSquads` in the mod's
`artofwar.json` names the herds' squads; empty, or in a game without the herds, the terrain decides as before.

### The census

With the environment variable `AOW_HORSE_CENSUS` set to a file's path, the Combat Mode mod writes a census there every ten seconds of the world,
whole or not at all: the loaded zones; how horses do in every biome group of the map (land, the figure, the herd's weight among the roaming squads,
which zones are the biome's); every squad with horses, loaded or not (`wild`, `stable`, `caravan`, `trainer`, `string`, `army`, `other`); every
horse with its place, faction, squad, age, speed, strength, fear, battles, the game's stats, its keeper and its rider; everybody about who has the
trade; and how many horses were broken in and how many times somebody got on a horse since the world started.

## The test in the real game

The herds were checked in the real game on 2026-12-30, with Meitou 0.31.1 and the mod loaded as the beta would load it. A single-player session without graphics was sent, through the game's own control channel, to **130 blocks of 3 x 3 zones** spread over the whole map. At each block the game loaded the zones and filled their sectors with roaming squads by its own rules; its log names every squad it makes, and the mod's census listed every horse standing there.

- **1104 of the map's 2742 land zones** were loaded (40%), in 69 of the 69 biome groups that have zones on the map.
- The game made **2084 roaming squads** there; **220 of them were herds, with 1197 horses**.
- 1010 living horses were listed where they stood, each with its own age, breed, speed, strength, fear and the game's stats. Age 0.01 to 1.20, speed x0.61 to x1.25, strength x0.41 to x1.15, fear 0.74 to 1.79.
- 0 horses died while watched.

| Land | Biome groups | Zones on the map | Zones loaded | Roaming squads made | Herds | Horses | Herds of all squads | As designed | Horses a zone | Herd sizes |
|---|---|---|---|---|---|---|---|---|---|---|
| **Many** | 8 | 179 | 175 | 219 | 80 | 622 | 37% | 33% | 3.55 | 5 to 10, 7.8 on average |
| **Some** | 24 | 1053 | 359 | 659 | 81 | 402 | 12% | 13% | 1.12 | 3 to 7, 5.0 on average |
| **Few** | 13 | 768 | 263 | 612 | 59 | 173 | 10% | 7% | 0.66 | 2 to 4, 2.9 on average |
| **None** | 27 | 742 | 307 | 594 | 0 | 0 | 0% | 0% | 0.00 | none |

"As designed" is the herds' weight among the roaming squads in the game's merged data, weighted by the squads made. The game lowers a squad's weight as more of it roam, so what it makes drifts a little from it.

Every biome group, with the zones loaded, the roaming squads the game made there, the herds among them and the horses for each zone loaded:

| Biome group | Land | Figure | Zones | Loaded | Squads | Herds | Horses | Horses a zone |
|---|---|---|---|---|---|---|---|---|
| Arm of Okran | Many | 1.00 | 27 | 27 | 21 | 21 | 160 | 5.93 |
| Hidden Forest | Many | 1.00 | 20 | 20 | 12 | 4 | 35 | 1.75 |
| Okran's Pride | Many | 1.00 | 35 | 35 | 18 | 11 | 96 | 2.74 |
| Fishman Island | Many | 0.80 | 19 | 15 | 30 | 6 | 48 | 3.20 |
| Fog Islands | Many | 0.70 | 38 | 38 | 32 | 9 | 75 | 1.97 |
| Gut | Many | 0.70 | 26 | 26 | 13 | 13 | 86 | 3.31 |
| The Shrieking Forest | Many | 0.65 | 14 | 14 | 93 | 16 | 122 | 8.71 |
| Cannibal Plains | Some | 0.56 | 49 | 25 | 26 | 5 | 22 | 0.88 |
| Greenbeach | Some | 0.56 | 41 | 7 | 25 | 2 | 11 | 1.57 |
| Leviathan Coast | Some | 0.56 | 63 | 27 | 132 | 18 | 87 | 3.22 |
| Northern Coast | Some | 0.56 | 24 | 20 | 19 | 4 | 19 | 0.95 |
| Stormgap Coast | Some | 0.56 | 42 | 10 | 22 | 4 | 25 | 2.50 |
| The Iron Trail | Some | 0.56 | 25 | 13 | 44 | 6 | 30 | 2.31 |
| Darkfinger | Some | 0.48 | 32 | 20 | 12 | 1 | 6 | 0.30 |
| Shem | Some | 0.42 | 52 | 13 | 19 | 2 | 10 | 0.77 |
| Stobe's Garden | Some | 0.42 | 55 | 15 | 23 | 0 | 0 | 0.00 |
| High Bonefields | Some | 0.38 | 22 | 5 | 10 | 1 | 3 | 0.60 |
| Okran's Gulf | Some | 0.38 | 53 | 38 | 34 | 7 | 38 | 1.00 |
| Sinkuun | Some | 0.38 | 45 | 11 | 17 | 2 | 10 | 0.91 |
| The Outlands | Some | 0.38 | 44 | 10 | 29 | 5 | 26 | 2.60 |
| Forbidden Isle | Some | 0.35 | 28 | 7 | 10 | 2 | 12 | 1.71 |
| Howler Maze | Some | 0.35 | 43 | 15 | 50 | 3 | 11 | 0.73 |
| Vain * | Some | 0.35 | 82 | 18 | 15 | 3 | 13 | 0.72 |
| Royal Valley | Some | 0.31 | 43 | 17 | 39 | 3 | 17 | 1.00 |
| The Unwanted Zone | Some | 0.31 | 17 | 5 | 0 | 0 | 0 | 0.00 |
| Spine Canyon | Some | 0.31 | 8 | 8 | 10 | 0 | 0 | 0.00 |
| Bonefields | Some | 0.30 | 88 | 19 | 32 | 1 | 5 | 0.26 |
| Shun | Some | 0.30 | 86 | 21 | 39 | 4 | 22 | 1.05 |
| The Hook | Some | 0.30 | 94 | 22 | 37 | 4 | 18 | 0.82 |
| Berserker Country | Some | 0.30 | 10 | 7 | 12 | 1 | 5 | 0.71 |
| Raptor Island | Some | 0.30 | 7 | 6 | 3 | 3 | 12 | 2.00 |
| Bast | Few | 0.27 | 35 | 28 | 84 | 4 | 11 | 0.39 |
| Border Zone | Few | 0.27 | 69 | 23 | 88 | 23 | 60 | 2.61 |
| Skinner's Roam | Few | 0.27 | 50 | 13 | 12 | 1 | 3 | 0.23 |
| Spider Plains | Few | 0.24 | 58 | 19 | 39 | 2 | 4 | 0.21 |
| Okran's Valley | Few | 0.24 | 24 | 24 | 38 | 4 | 13 | 0.54 |
| The Eye | Few | 0.24 | 23 | 7 | 16 | 1 | 3 | 0.43 |
| South Wetlands | Few | 0.20 | 44 | 11 | 25 | 2 | 7 | 0.64 |
| The Swamp | Few | 0.20 | 93 | 22 | 46 | 3 | 8 | 0.36 |
| Heng | Few | 0.20 | 66 | 20 | 24 | 3 | 9 | 0.45 |
| Skimsands | Few | 0.20 | 49 | 30 | 98 | 6 | 21 | 0.70 |
| Stenn Desert | Few | 0.20 | 47 | 10 | 13 | 1 | 4 | 0.40 |
| The Great Desert | Few | 0.20 | 182 | 53 | 125 | 8 | 26 | 0.49 |
| Flats Lagoon | Few | 0.19 | 28 | 3 | 4 | 1 | 4 | 1.33 |
| Grey Desert | None | 0.12 | 13 | 7 | 10 | 0 | 0 | 0.00 |
| Purple Sands | None | 0.10 | 21 | 18 | 37 | 0 | 0 | 0.00 |
| Burning Forest | None | 0.07 | 29 | 15 | 23 | 0 | 0 | 0.00 |
| Arach | None | 0.00 | 20 | 20 | 75 | 0 | 0 | 0.00 |
| Ashlands | None | 0.00 | 68 | 18 | 28 | 0 | 0 | 0.00 |
| Cheaters Run | None | 0.00 | 27 | 6 | 12 | 0 | 0 | 0.00 |
| Deadlands | None | 0.00 | 34 | 13 | 15 | 0 | 0 | 0.00 |
| Dreg | None | 0.00 | 55 | 33 | 48 | 0 | 0 | 0.00 |
| Floodlands | None | 0.00 | 38 | 27 | 48 | 0 | 0 | 0.00 |
| Greyshelf | None | 0.00 | 47 | 13 | 27 | 0 | 0 | 0.00 |
| Iron Valleys | None | 0.00 | 19 | 17 | 20 | 0 | 0 | 0.00 |
| Obedience | None | 0.00 | 2 | 2 | 2 | 0 | 0 | 0.00 |
| Rebirth | None | 0.00 | 9 | 9 | 0 | 0 | 0 | 0.00 |
| Sniper Valley | None | 0.00 | 9 | 4 | 17 | 0 | 0 | 0.00 |
| Sonorous Dark | None | 0.00 | 34 | 5 | 9 | 0 | 0 | 0.00 |
| Stobe's Gamble | None | 0.00 | 93 | 17 | 39 | 0 | 0 | 0.00 |
| The Black Desert | None | 0.00 | 9 | 9 | 12 | 0 | 0 | 0.00 |
| The Crags | None | 0.00 | 17 | 10 | 10 | 0 | 0 | 0.00 |
| The Crater | None | 0.00 | 20 | 14 | 61 | 0 | 0 | 0.00 |
| The Grid | None | 0.00 | 8 | 8 | 0 | 0 | 0 | 0.00 |
| The Pits | None | 0.00 | 28 | 3 | 10 | 0 | 0 | 0.00 |
| The Pits East | None | 0.00 | 45 | 8 | 11 | 0 | 0 | 0.00 |
| Venge | None | 0.00 | 80 | 16 | 58 | 0 | 0 | 0.00 |
| Watcher's Rim | None | 0.00 | 9 | 7 | 0 | 0 | 0 | 0.00 |
| Wend | None | 0.00 | 8 | 8 | 22 | 0 | 0 | 0.00 |

\* Zones of these groups stood loaded during every block (round a character of the save), so their sectors made squads all through the test.

Every zone of the map, with its biome group, its land, and what stood there when it was loaded, is in [`horse-zones.csv`](../genesis/reports/caballos/horse-zones.csv); the
report in Spanish is [`Prueba de caballos en el mundo.md`](../genesis/reports/Prueba%20de%20caballos%20en%20el%20mundo.md).

### The trade, the war horses and the nations' land

Run the same day in the same real game, in single-player sessions driven through the control channel, with one start of a dedicated server (the
beta's mode) to see that both mods load there ("17 enabled, 17 loaded, 0 problems") and say the same.

- **Trainers in towns.** The log: `horses: a horse trainer of The Holy Nation keeps at Stack`, the same at Blister Hill, and `... of Holy Nation
  Outlaws keeps at The Hub`. The census lists each as *Horse Trainer*, Beast Taming 57 to 67, and the horse traders' leader (*Nomad Animal
  Trader*) with 54 to 57.
- **A free horse becomes a faction's.** With wild horses put near the trainer of Stack: `horses: Horse Trainer of The Holy Nation broke in a wild
  horse (c:290.1): it is The Holy Nation's now, in their own squad`; after a save and a load, five more went into `their string (squad 60)`. In the
  census each of those horses is The Holy Nation's, no longer wild, with its keeper; the string stood 3 to 17 m from the trainer after he had walked
  70 m; with six horses he broke in no more. A horse at the foot of the town's platform, which no path of his led to, was let be.
- **Saved and loaded.** The horse broken in, its faction, its keeper and the trainer's name and skill were the same after a save and a load, also
  in a new process. No barding was lost (before, every load left one out: "saved item aow_warhorse_barding did not fit").
- **The trade for players.** That day only a horse trainer could break a horse in, and Horse Whisperer was called Beast Taming; since then any
  character may [try](#taming-a-wild-horse). `horse-tame` answered a character with Beast Taming 1: "c:0.0 is no horse trainer (Beast Taming 1, the
  trade asks 20)". Standing 4 m from the trainer as he broke a horse in, the character had Beast Taming 3. With the trade opened to everybody in the test
  installation (`trainerSkill` 0), `horse-tame c:482.0` sent the character to a wild herd of Okran's Pride: it walked up, broke the horse in, and
  the horse joined the player's squad (2 members to 3) and faction.
- **War horses and riders.** The data phase: `45 army squad(s) take war horses by the land they are of: a horse for every two people in 10 (rich
  land), about one for three in 16, one for seven in 19, none in 0; 7 that a town keeps (garrisons, headquarters) take none`. In Okran's Pride the
  game made `Holy Army Patrol (phoenix alive) (25)` and `(Seta is alive) (24)`, people and horses together; the census saw the first cross three
  zones with eight soldiers mounted at once, off their horses at a halt and on again (about 30 mounts in ten minutes of the game). *Escaped holy
  servants* and *slave hunters* rode too. In Stack nobody rode (a first build, without the rule of the towns, had the garrison on and off its
  horses 320 times in two and a half minutes; that build also gave the garrisons horses).
- **A foal's stats.** Five of the horses listed over the map were newborn foals whose strength in the game's own terms came out under 1, one of
  them below nothing: the mod's change for a weak foal was larger than the stat itself. A change now never takes a stat under 1; four horses made
  newborn in the game (`animalage 0.01`) then had a strength of 1.0 to 3.4 and an athletics of 6.9 to 11.4.
- **The nations follow the game's land.** The log: `horses: the game's biomes say what the land round 120 places carries (25 of them carry
  none)`. In the save, every one of the nations' 120 places had the pasture of its biome: 1 at World's End, Okran's Fist and the farms of Blister
  Hill, 0.19 to 0.3 in the deserts, and 0 with no herd left at the hive villages, the Black Desert's waystation and the Barrier Tower.

### Taming, dealers and saddles

Run on 2027-01-02, with Meitou 0.31.1 and the mod installed as a player has it: single-player sessions without graphics, driven through the control
channel, in a **new world** and in a **copy of the beta's world**, which was made before any of this.

- **Taming.** A character with Stealth 100 and Horse Whisperer 1 went for six wild horses in a row, by the right-click row (*Tame (sneak up, then ride it
  out)*; on the horse they are at it reads *Leave the horse be*). Four threw them, after one try or two, one saw them coming and bolted, and the sixth
  gave in on the second try; the skill stood at 7.8 by then, and the naming page opened. When another of the player's people stood 12 m from a horse
  that was being ridden out, it was spooked and threw its rider. One of the four was already in flight, past the character, who got on all the same;
  since then nobody does.
- **In flight.** A horse that bolted went 10 m in 8 seconds: the game has every animal walk that is not told otherwise. On a narrow hilltop it stood where
  it was, for it could not go straight away from the danger. Now it gallops, and takes the way that is clear: 44 m in open country, some 20 m on the same
  hilltop, 36 m once it had thrown its rider. From there a character with Stealth 100 was at it again in four seconds. A ridden horse among five bandits
  bolted with its rider on its back, 68 m in nine seconds, and then obeyed again.
- **The stables.** In the new world each of them stood with its dealer and all its horses in the paddock: The Hub 8, Squin 6, Stack 5, Admag 7, Blister
  Hill 8, Bad Teeth 8; at Shark 4 horses stood round the swamp house. Prices ran from 800 to 52,600 cats.
- **A world made before.** In the copy of the beta's world the people of the stable moved in when The Hub loaded (`horses: the people of the stable move
  in at The Hub`). They slept at 5:39, were up at 6:03, and at 7:05 the dealer was at the counter and all 8 horses stood in the paddock. A herd that the
  mod's older version had saved with 4 bardings came back wearing none.
- **Saved and loaded.** In both worlds the same dealer was in the same house after a save and a load, with the same horses (at the same prices, but for
  what some hours of age change), and nobody moved in a second time. Two faults showed up here first and are mended: a house without a number of its own
  is not a home a save can name, and a squad that a mod made travels after a load.
- **Nomads.** The new world had 32 of their camps. One, come upon from 150 m off, had its dealer, four nomads, 4 horses for sale (3,600 to 18,550
  cats) and the wagon standing among the tents. On the road a horse of the string had the wagon hitched and was not for sale; the three others were
  (4,300, 18,450 and 32,000). Their dealer first had no goods to offer: the game gives the row *Trade* only to whom its data calls a trader, which he is now.
- **Goods.** The stable of The Hub sold 3 riding saddles (2,400 cats), 3 bardings (9,000), fabrics (141), leather (690) and the blueprints of the saddle
  (3,600) and of the barding (13,500). A camp had 8 saddles and one barding beside them, and three wagons on the road 8 to 10 saddles, none to 4
  bardings, food and first aid.
- **By the right-click menu.** On a horse in the paddock: *Buy (c.2,450)*, which took 2,450 cats and opened the naming page. On that horse, bare:
  *Ride (it needs a saddle)*, which did nothing, and *Sell to Horse Dealer (c.1,150)*, which paid 1,150 and put the horse back among those for sale.
- **Saddles.** A saddle bought over the counter went from the bags onto the horse's pack slot; the row was *Ride* then, and put the character on its back.
  In open country this horse, one of the cheapest (speed x0.83), ran 44 km/h under its rider, as fast as a runner with athletics 100. The mount key put
  the rider down again. Its name and its saddle were the same after a save and a load, and in a new process.
- **Making one.** The leather bench refused the saddle ("no recipe") until both blueprints, bought from a nomad for 3,600 and 13,500, had been read by a
  right click. With a wind generator beside it a smith of skill 100 took 2 fabrics and 3 leather from their bags, worked an hour and a half by the
  game's clock, and a riding saddle lay in the bench. Without electricity the smith stands idle, as at any bench of the game.
- **An army's horses.** A squad of the United Cities' samurai had two horses, both in lamellar barding.
- **Two players on one server.** A dedicated server ran a copy of the beta's world, and a player joined it from a game of their own. By their own
  right-click menu they tamed a horse (the bar over the character ran from *Horse's alarm* to *Taming*, and the naming page opened), bought another
  for 2,700, were offered no ride on it bare, put a saddle on it, rode it with the commands that the keys send and sold it for 1,250. Then a second
  player joined, with a clan of their own. Their character, come up to 10 m from the horse, was noticed in a second and a half: it threw the first
  player, who was riding it out (*Somebody came too near: the horse is spooked and throws its rider*), and ran when the first was still creeping up on it
  (*Somebody else came near and the horse bolted*). Neither side logged an error.

### What was not seen

- **Nothing was looked at on a screen.** The sessions ran without graphics: where the riders sit, the saddle, the wagon, the horses' clips, the bucking
  and the bar are the mod's as written, not seen. Riding in person was driven with the commands that the keys send; the keys, the camera and fighting
  in person have still not been tried by a player.
- **No long run.** The longest session ran under 40 minutes of the game. What trainers, strings and riding armies do to a world over days of
  play, and to the server's tick with many squads loaded, was not measured.
- **The client's page** was tested against the real rules (`client/desktop/test/places.test.js`), not against a running server.


## Who has it

The Combat Mode mod is in the client's catalogue (`combat-mode`) and among the mods of the beta server (`server/beta.json`) since Art of War 0.8.1,
Combat Mode 0.2.0 and the client 0.7.1 (the release `mods-v0.5.1`): a player's client fetches it by itself when it takes the field. Art of War 0.9.1
(the release `mods-v0.6.1`) is the first package of the mod with the horses of the nations in it.

Taming by sneaking up, the dealers with their stables and camps, and the saddles are in no released package yet: they come after Combat Mode 0.2.0.
A server and its players need the same version of the mod.

## Where it is

| | |
|---|---|
| The nations' rules | `strategic-server/src/horses.js`; hooks in `armies.js`, `battle.js`, `units.js`, `cities.js`, `hierarchy.js`, `realm.js`, `persist.js`, `sim.js`, `world.js`, `bridge.js`; tests `test/horses.test.js` |
| The same in C# | `src/ArtOfWar.Core/Horses.cs` (`HorseRules`) and the same hooks; `test/ArtOfWar.Core.Tests/HorsesTests.cs` replays `golden/horses.json` (`tools/trace/horses.trace.mjs`) |
| The game's land for the nations | `src/ArtOfWar.Core/Hosting/Grazing.cs`, `Anchoring.Graze`, `StrategicSystem.Towns` (the game mod), `herdSquads` and `herdShareAtBest` in `artofwar.json` |
| The animals, the herds and the climate | `mods/meitou/ArtOfWar.CombatMode`: `Rules/HorseRules.cs`, `Rules/HorseHabitat.cs`, `Sim/HorseData.cs`, `Sim/Horses.cs`, `config/horses.json` |
| Taming | `Rules/HorseTaming.cs` (being noticed, the bar, the rolls, what a try teaches), `Sim/Whisperer.cs`; the menu rows, the bar, the naming page and the console commands in `CombatModeMod.cs` |
| What every player's game is told | `Rules/HorseBoard.cs`, `Sim/HorseBoardCodec.cs`: every horse, every player's character, the dealers and what happened lately, sent from the server to who joined; `Rules/HorseConsole.cs` |
| The trainers' trade | `Sim/Trainers.cs` |
| Dealers, prices and goods | `Rules/HorseTrade.cs`, `Sim/Dealers.cs`, `HorseStable` in `Sim/HorseData.cs`, `stable` in `config/horses.json` |
| The stables on the map | `leveldata/` (the houses, the paddocks and `stables.json`), made by `tools/meitou/Stables`; `Rules/HorseYard.cs` |
| Saddles and barding | `Rules/HorseGear.cs`, `Sim/Mounts.cs`; the models by `tools/meitou/horsegear/make.py` |
| War horses and riders | `HorseArmies` in `Sim/HorseData.cs`, `Sim/Mounts.cs` |
| The census | `Sim/HorseCensus.cs`, written by `Sim/Horses.cs` |
| The client | `client/desktop/renderer/places.js`, `test/places.test.js` |
