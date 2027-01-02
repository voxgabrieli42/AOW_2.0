# Together

A [MeitouClient](https://github.com/VlcekM/MeitouClient) code mod that lets every clan on a server use mods written for a game with one player. It comes
with Art Of War Online's beta server; who made those mods, and what of Art of War each one meets, is in [docs/platform/MODS.md](../../../docs/platform/MODS.md).

It ships none of their code and changes none of their files. It finds them once the game has loaded them, does nothing for one that is not on the list, and
must come after them in it (`dependencies`, all optional).

## What goes wrong without it

On a dedicated server in clans mode the world runs on the server, and a player's game only draws what it is sent. So, in a mod written for one player:

| In a joined game | Because | What Together does |
|---|---|---|
| A button or a menu row does nothing | Its order is a command the mod never registered for the network | **Orders go up** (`Guests/Commands.cs`): registers each with a codec made from its type, and a rule: it may name only the sender's own people and buildings |
| "Hitch here" and the like are refused | Meitou 0.31 sends only its own jobs, not those a mod brings | **Jobs go up** (`Guests/Jobs.cs`): the order travels as one of ours, and the server gives the job in the sender's name |
| The mod works for nobody | "The player" is the server's own empty seat | **Every clan is a player** (`Clans/`): where the mod asks whether something is the player's, the answer is yes for any clan; a few methods run for one clan at a time |
| Its news reaches nobody | It posts them to the first player, who is that empty seat | **News go to their clan** (`Clans/Acting.cs`): to the clan the method was working for, or to everyone when it works for nobody in particular |
| No pup is born, and no beast comes out of its capsule | Meitou 0.31 lets a mod put somebody only in a squad of the first player | **Every clan's squads are open** (`Clans/Squads.cs`): that one question of the game's is asked about all clans; whether there is room is still its own to say |
| A friend sent for goes to another clan's base | The mod keeps one thing at a time for "the player" | **Belongings** (`Clans/Belongings.cs`): what it makes while working for a clan is that clan's, also after a load |
| Its windows are empty | They ask the mod's systems, which only run in a world | **Views come down** (`Views/`): the server looks twice a second at what those windows read and sends it when it has changed; the joined game keeps systems that never run, only to hold it |

`Guests/Known.cs` is the whole list: for each mod the version it was tried with, its orders, the methods to run for one clan, what it keeps for one, and what
its windows read. To serve another mod, add it there. Where to look in its code: `world.Player`, `world.Post`, its own `SimCommand`s, its job offers, and what
its windows and menus read from its systems.

At start it logs what it found:

```
storage: 11 commands cross to the server, 7 places serve every clan, 4 views come back (tried with 0.1.42)
2 ways into a player's squad are open to every clan
```

Fewer than before after an update means the mod has moved something: an order that is gone is left out with a line in the log, and the rest goes on.

## What comes from a player's computer is not trusted

- Types are never named in the bytes. Both sides make the same codec from the same type (`Wire/Shape.cs`), and the server refuses undefined enums, missing
  fields, numbers that are not numbers, lists that are too long and bytes left over.
- An order for a character or a building that is not of the sender's clan is refused, and counted by the server as any refused order.
- A joined game reads what the server sends with limits on its size.

## Build and test

```bash
dotnet build -c Release      # net11.0, against Meitou.References 0.31.1
dotnet test tests            # the codec: every shape there and back, and everything it must refuse
../../../tools/mods/pack.sh  # the mod folder, as players get it
```

Limits are in [docs/platform/MODS.md](../../../docs/platform/MODS.md#known-limits). Licence: [GPL-3.0](LICENSE).
