# Other people's mods

Art Of War Online can play with mods that other people made for [MeitouClient](https://github.com/VlcekM/MeitouClient). This page says whose they are,
what each one has in common with a mechanic of Art of War and how both live together, how they reach a player, and what was checked.

Three rules:

1. **They are theirs.** Nobody's file is changed, but for one line of one manifest (Pathfinding Telemetry, below), and its card says which. The client's
   Mods page names the creator, the licence and the creator's own page for every mod, used or not, before anything of ours.
2. **Only what their creator lets others hand out is installed**, from where the creator published it. A mod without a licence is credited and linked,
   never fetched.
3. **Everybody has the same files.** Meitou refuses a player whose mods are not the server's, byte for byte, so each file is pinned by its SHA-256.

## What each one meets in Art of War

State: **on** works with many clans on one server and is in the beta's list; **later**, **asks** (no licence: its creator has to say yes), **own games**,
**other engine** and **tool** are explained under the table.

| Mod, creator | What it does | What Art of War has like it | How both live together | State |
|---|---|---|---|---|
| [Building Variety](https://github.com/teppuM/BuildingVariety), teppuM | 96 buildings in five styles | A nation's farms, markets and walls (`buildings` of a place): numbers on the war map | No overlap: one is a place to live in, the other what it yields | on |
| [Kenshi Races](https://github.com/Meitou-Modding-Ecosystem/KenshiRaces), TheIvoryDisaster | Races for the character editor (we take six packs), 229 animations | Nations, which a player joins or founds | No overlap: a nation never asks for a race. It loads before the mods that give races clips | on |
| [Husbandry](https://github.com/Meitou-Modding-Ecosystem/Husbandry), TheIvoryDisaster | Hitching posts, breeding, training, beast capsules | The war horses of our Combat Mode (ridden, tamed; still in the making) | It takes any animal, so a war horse can be hitched, bred and trained: ours is for riding into battle, theirs for keeping it | on |
| [Storage](https://github.com/Meitou-Modding-Ecosystem/Storage), TheIvoryDisaster | Storehouses, haulers, a network that feeds machines | Trade routes, caravans and armies' supplies | Theirs moves goods inside a base, ours between nations. Both wanted the N key: it is Storage's, and our news are in the Art of War menu (F1) | on |
| [KenZzz](https://github.com/Meitou-Modding-Ecosystem/KenZzz), TheIvoryDisaster | People tire and need sleep | Morale and supplies of an army; the stamina of Combat Mode, back in seconds | Three clocks of three sizes: an army's season, a person's day, a fighter's blow. None reads another | on |
| [Sparring](https://github.com/Xillcy2/SparringMeitou), Xillcy2 | Practice fights between your own people | [Duels](../mechanics/DUELS.md) in a battle, which may decide it and may kill | One teaches, the other decides. A bout breaks off when a real enemy strikes | on |
| [The Wasteland Remembers](https://github.com/Meitou-Modding-Ecosystem/TheWastelandRemembers), aaallleeeccc | Towns gossip, rivals return, a wronged town hires hunters | Laws, trials, bounties, grudges and rumours between nations | Two sets of hunters after one person would be one too many: its towns should ask our courts first | later |
| [Rivalry Core](https://github.com/Meitou-Modding-Ecosystem/RivalryCore), TheIvoryDisaster | What other mods build rivals with: grudges, raids, hunts | Wars, bounties and spies that send somebody after you | It could give our orders a body: squads that really come. By itself it does nothing, and it follows one player | later |
| [WASD & Controller Support](https://github.com/PZA-Mods/PZAMeitouWASDController), PZA | Walk, jump and look with your own hands | Combat Mode: the same place behind one fighter, to fight | Same keys (V) and same camera: one at a time. It also lets anybody glide and fly, which would decide every siege | later |
| [Major Mesh Fixes](https://github.com/PZA-Mods/PZAMajorMeshFixes), PZA | Clothes that no longer cut through bodies | Nothing | No overlap. Its files are on the Steam Workshop only, where nobody can pin a version | later |
| [MeitouMoonscript](https://github.com/PZA-Mods/MeitouMoonscript), PZA | Lua programs inside the game | The fighters' brains of Combat Mode, also in Lua | On a common box players could write their fighters'. It changes nothing in a joined game for now | later |
| [TownWalls](https://github.com/Xillcy2/TownWalls), Xillcy2 | Closes the big towns' walls; they can be broken and are raised again | Sieges that break walls by what they are made of ([SIEGE.md](../mechanics/SIEGE.md)) | More walls for our engines. Both would damage the same pieces, so one of them has to keep the count | asks |
| [Bounty Dossiers](https://github.com/Xillcy2/BountyDossiers), Xillcy2 | Barkeeps sell what they know of the people on posters | Nations' bounties on each other's leaders, and spies | Barkeeps could sell news of our leaders too: it has an interface for other mods | asks |
| [Recap](https://github.com/Xillcy2/Recap), Xillcy2 | Your squad's great moments, told when you load | The chronicle of each nation | Theirs is yours, ours is everybody's. It speaks on loading, and on a server nobody loads: it would have to speak on joining | asks |
| [NPC Walk Pattern](https://github.com/Xillcy2/NpcWalkPattern), Xillcy2 | Patrols walk calmly and wait for each other | Armies on the march | It leaves wars and raids alone already | asks |
| [Facade Decor](https://github.com/Xillcy2/FacadeDecor), Xillcy2 | Lanterns and banners on the houses in town | The banners of the nations players found | A nation's banner could hang in the towns it holds | asks |
| [Town Furniture Variety](https://github.com/Xillcy2/Town-Furniture-Variety), Xillcy2 | No two houses furnished alike | Nothing | No overlap | asks |
| [Post-FX](https://github.com/PZA-Mods/PZAMeitouLooks), PZA | Ink, film noir, comic and other looks | Nothing | No overlap | own games |
| [NUE](https://github.com/dimasazizh/nue), dimasazizh | Kenshi's windows, tidier, and a map with borders | The map of the nations | Its borders are those of Kenshi's factions, ours those of the nations: the player would see both | own games |
| [Nitoryu](https://github.com/enths0/Nitoryu), enths0 | A blade in each hand | Combat Mode, one weapon at a time | What Combat Mode lacks most. dxseba has a version for Meitou on the Workshop | other engine |
| [LEAF](https://github.com/PZA-Mods/LEAF), PZA | Tassels and pendants that swing | Nothing | No overlap | other engine |
| [Pathfinding Telemetry](https://github.com/kayser195/MeitouPathTelemetry), kayser195 | Measures how people find their way: slow paths, who stands stuck, squads that fall apart | The horses, riders and people our mods put in the world, who walk the game's own ground | It changes nothing in the game. It tells us where ours get stuck, with the place and the names | on |
| [Squad Arena](https://github.com/Meitou-Modding-Ecosystem/SquadArena), TheIvoryDisaster | Measures squads in repeated fights | How battles weigh training and equipment | It can tell us how far our numbers are from real fights | tool |

- **later**: The Wasteland Remembers was made for an older Meitou; the others wait for what the table says.
- **asks**: the repository has no licence, so only its creator may let others hand it out. All six are on the Steam Workshop.
- **own games**: a matter of taste, and on a server everybody would have to have it. NUE's published version does not start without a screen.
- **other engine**: made for the original Kenshi with RE_Kenshi. Meitou is another program.
- **tool**: for makers of mods. It puts fighters in the world to measure them, so it never goes on a server. Pathfinding Telemetry is a tool too, but it
  only looks, so it is on the beta while the beta is being measured ([how to read it](#measuring-the-server)).

## Three mods of ours beside them

**Together** (`mods/meitou/ArtOfWar.Together`, [how it works](../../mods/meitou/ArtOfWar.Together/README.md)). The creators wrote for a game with one
player. On a server of clans what a player does in those mods never left the player's computer, and the server ran them for a player who is not there.
Together takes the orders to the server, which checks that each names only the sender's own people and buildings, makes "the player" mean every clan
there, brings each clan its own news, and brings back what the mods' windows show. It finds the mods in memory and touches none of their files.

**Combat Mode** (`mods/meitou/ArtOfWar.CombatMode`, [HORSES.md](../mechanics/HORSES.md), [COMBAT-MODE.md](../mechanics/COMBAT-MODE.md)). The horses of the world: wild herds
where the climate lets them live, a horse trainer in every town who breaks them in for the town's faction, armies that take war horses along and ride
them, and the nations' pasture taken from the game's own biomes. It also lets a player fight in person, which has not been played with a screen yet. It
goes last in the load order, after Art of War, and is on the beta since the release `mods-v0.5.1`.

**Art of War** (`src/ArtOfWar.Meitou`, [MEITOU.md](MEITOU.md#on-a-server)). The nations inside the game, beside all of the above: the same places,
armies and battles as on the client's war table, on the game's own map; the weightiest news every two minutes; all the rest in the Art of War menu, on F1.

| Key | Whose |
|---|---|
| N | Storage: manage the storehouse |
| F1 | Art of War: the menu. Kenshi's tutorials are on Ctrl+F1 |
| G, V | Combat Mode (ours, not on the beta yet). WASD & Controller Support wants V as well |

## How they get to a player

- **The catalogue** (`client/desktop/mods/catalogue.json`) is part of the client: every mod with its creator, licence, pages and what it meets in Art
  of War, and for those that may be installed the exact file: address, size and SHA-256. Nothing else can be installed.
- **The server** names what it plays with in `server/beta.json` (`mods`: names from the catalogue). The keeper installs them, and the door tells the
  clients which files they are (`/server.json`): id, version, and the beginning of the SHA-256, because creators publish other files under the same
  version. An empty list is a server without mods.
- **The client** fetches them as soon as it knows of them, checks each, and starts the game with those and no others. One it does not know means the
  client is the older one: it updates itself and says so.
- **The player's Kenshi is never written to.** The game is shown a folder beside the client's own (`ArtOfWarOnline-Game`; on the server
  `kenshi-with-mods`) that looks like an install: links to Kenshi's `data` and `locale`, three small copied files, and a `mods` folder with the server's.
  Mods the player has of their own, on the Workshop or in Kenshi's folder, are neither used nor touched. The uninstallers remove it without going
  through its links: the Windows one walks folders by itself, because its compiler's `remove_all` does go through them.

A code mod is a program that runs on the player's computer with the player's rights. The Mods page says so. What stands against a bad one is that each
file is fixed, was tried here, and cannot be exchanged without a new client.

## Add, change or drop one

```bash
node tools/mods/check.mjs                    # does each creator still publish the file we pinned, and is there a newer one
node tools/mods/check.mjs --take storage     # put the newest in the catalogue
tools/mods/pack.sh mods-v0.1.1               # our own packages, and Sparring and Pathfinding Telemetry from their creators' source; also writes the catalogue
ONLY="ArtOfWar ArtOfWar.CombatMode" tools/mods/pack.sh mods-v0.5.1   # only the packages that changed: the others stay as their release left them
```

1. Change the catalogue, then try it: the mods that Together serves are tied to what is inside them (`Guests/Known.cs` says which version it was tried
   with). Its log says at start how many orders, places and views it found of each; fewer than before means something moved.
2. Our own packages first, when they changed: a GitHub release with the name `pack.sh` was given and the files of `build/mods`, as they are, made from the
   very commit that has their SHA-256 in the catalogue. The client links to that commit for their source.
3. Then the client, from the same commit ([CLIENT.md](CLIENT.md#releases-of-the-client)). Clients look for a new one at start and every six hours, and
   change to it when they are started again or the player presses *Restart*.
4. Then the server: `server/beta.json`, and `server/start.sh`. From here on a client that was not started again cannot play: a version before 0.3.0 knows
   nothing of mods and Meitou refuses it at the door; later ones say that they have to be started again.

`pack.sh` needs the .NET 11 SDK. The same source and SDK give the same bytes.

A creator may take a file away or put another in its place. Whoever has it already goes on playing; a new player cannot fetch it, and the client says which
mod is missing. `check.mjs` finds out before they do: it fails when a file is not the one we pinned. Their licences let us publish a copy of our own then.

## What was checked

With Meitou 0.31.1 on Linux, 2026-12-16, a dedicated server and real joined games, each side with its own copy of the sixteen packages:

- **From nothing to the world.** The keeper installed all of them from the creators' pages; the client found the server, fetched Meitou and the 261 MB
  of mods, both sides had the same bytes, and Play joined. Then three more mods on the server: the client fetched only those.
- **Orders from a joined game**: a bout from the right-click menu begins and ends; a storehouse's rules, priorities, haulers and network from its
  window; animals hitched, and listed in the post's window; a pup born to the player's own clan, and the news of it; a beast caught in a capsule, let out
  and called back; an animal and its trainer at the training post, both learning; a friend asked of Marlo, who came to that player's base three days and
  one load later; 96 more buildings in the build menu, placed and saved; a new race from the editor.
- **Two clans at once** spar, store and breed side by side, and each reads only its own news. An order for somebody else's character or storehouse is
  refused, and a friend one clan has sent for stays theirs when the other asks for one.
- **Saving and loading** with all of them: rules, haulers, hitched animals and clans are there. The beta's own save, made without mods, loads with them.
- **The nations** in a joined game: the same day, nations, armies and wars as the strategic server; seen on the map, in its tooltips and in the report of the version measured (now the menu's Realm page).
- **Cost**: the server took about 2.2 GB, as without them. The nations are 6 KB to each player once a strategic day, about every ten seconds; the windows'
  contents of a busy base 1 KB, when they change. With everything on, a player's link carried 18 to 48 KB/s.
- **The mods' calls into Meitou**, followed four calls deep for anything that asks for the first player alone. Two things do, and Together changes both:
  news, and who may be put in a squad. Three more look as if they did and need nothing: two ask again about every clan (removing a band, caging a prisoner),
  and one only colours the numbers over a blow.

Not checked: Windows (the links are junctions there), and more than two players with mods.

**Pathfinding Telemetry**, 2027-01-01, with Meitou 0.31.1 on Linux: the package as it is published, beside the other seventeen, on a dedicated server of
our own with a copy of the beta's save, and a real game joined to it. All eighteen loaded on both sides with no problem. Twelve of its fourteen probes
work there; of its own 510 checks against that Meitou seven fail, all for three functions that Meitou does not have. In three minutes it counted 264
paths asked for, and the game's own counters said the same. With one player in, the server took about 61% of one core with it and 52% without (one run of
each, three samples of 15 seconds once the start was over), and the world ran as fast either way. Not tried: Windows, and more than one player.

## Measuring the server

Pathfinding Telemetry writes two files, `path-telemetry.txt` to read and `path-telemetry.json` to work with, every ten minutes and when the game is
stopped by its console (`stop`, as the keeper does), and keeps the last twenty sessions beside them. They are in `~/.local/share/MeitouPathTelemetry` of
whoever runs the server. Nothing is sent anywhere. The summary at the top has what matters: the slowest paths, walks given up, people who stand stuck,
and the worst places with their zone and coordinates, which the console's `tp` takes.

The players' games have it as well, because Meitou wants the same mods on both sides. A joined game finds no paths of its own, so the report there is
empty; on Windows it is in `%LOCALAPPDATA%\MeitouPathTelemetry`, and deleting that folder loses nothing. Take `path-telemetry` out of `server/beta.json` when the
measuring is over.

It is version 0.4.2 and not the newest. 0.5.0 is made for Meitou 0.61 and asks for it; on 0.31.1 it finds no function to measure a path with. 0.4.2 asks
for 0.33.0, and with that one line of its manifest changed it measures all but two things: the legs of road routes, and the pass that labels the gates'
regions. When the beta moves to a newer Meitou, take the version made for it and drop the change.

## Known limits

- What the windows show of one clan also reaches the games of the others, where nothing shows it: Meitou sends mods' data to every player alike.
- KenZzz has one Auto-Sleep switch for the whole world, so players cannot turn it. It stays as a new world has it, on: the tired go to bed by themselves.
- Marlo of Kenshi Races sends for one friend at a time in the whole world. While one is on the way, the next clan has to wait.
- A bout between a clan's prisoners cannot be ordered from a joined game: they are nobody's own people.
- Meitou 0.31.1 lets no joined player give a job that a mod brings ("Hitch here"), and no mod put somebody in the squad of any clan but the first.
  Together sends the jobs another way and widens that one question. Those are the two places where it changes something of the engine's own.

## Licences

Building Variety is in the public domain (Unlicense), and Pathfinding Telemetry is under the MIT licence. The others installed are GPL-3.0, and each
player gets them from their creators' own releases, not from us. Pathfinding Telemetry has none on GitHub, so we build a package from its creator's
source with the one line changed, its licence and a note of both (`SOURCE.txt`). Sparring has no such release, so we build a package from the source
Xillcy2 published, unchanged, with its licence and a note of where the source is (`SOURCE.txt`). Our two mods are GPL-3.0 too, as all that is linked
with MeitouClient has to be: the licence is beside their source and in their packages. For Art of War that is
[src/ArtOfWar.Meitou](../../src/ArtOfWar.Meitou/LICENSE) with `src/ArtOfWar.Core` and `src/ArtOfWar.Bridge`, which it is made of; for Together, [its own
folder](../../mods/meitou/ArtOfWar.Together/LICENSE).
