# Spies who are people

A nation sends one of its own people to another, where they serve as anybody does, rise as that nation raises them, and tell their masters what they see.
Built in `strategic-server/src/spies.js` and, the same to the last bit, in `src/ArtOfWar.Core/Spies.cs`; sent, called home and read on the client's
**Places** page. The places they report on are in [CITIES.md](CITIES.md).

It was asked for on 2026-12-18: spies sent to other nations work their way through the ranks and send information back to their commander, detailing the
cities, to be used for capturing them later.

The networks of spies that nations already had (`send_spies`, a level from 0 to 1 with each nation, behind bribes, threats and abductions) stay as they
were. These spies are something else: one person, with a name, in one place.

## Sending one

The ruler, or in an empire its chancellor, envoy chamberlain or censor, sends somebody (`send_spy`, with `member` and `faction`). Only one of the nation's
own, who is not a player (a person decides for themselves), of rank officer or lower, free, grown, with no office, house, fief, colony, wardenship, mission,
army or place to keep, and not in the middle of a duel. It costs 40 gold (more in a rich empire). A nation has at most four people abroad, and the other
nation must have room for one more. A protected nation takes nobody.

They leave their court and join the other nation as a **recruit**, under the name they always had and with their skill; nothing there says who they are.
They act loyal. Their own court remembers them as they were and takes them back when they come home, with whatever they learned, up to forty people.

## Rising

Nothing moves them up but the other nation's own promotions: its ruler, its AI, its governors. One who comes to **rule** it rules it for their masters:
from the next day the nation is theirs to bleed (`sway`, as with a puppet), and they can no longer be called home.

In ten worlds of 2,500 days the AI sent 1,175 spies. Three in four were promoted at least once, more than half became officers, a quarter rose to
governor, marshal or steward, and 28 came to rule the nation they spied on.

## What they tell

Every ten days they tell their masters what they have seen, and each report replaces the last one of that place (a nation keeps sixty):

- a recruit or a member: the place where they serve;
- an officer: also the places of that nation round it;
- a governor, a marshal or a steward: every place of that nation.

A report holds the place's owner, its garrison and people counted, its works (walls, fort, towers, turrets, gatehouse) and its magistrate with their skill
and loyalty. Each report also raises the nation's spy network there by five points. The public map rounds every place's garrison to the nearest
ten, and a nation sees its own exactly on its Places page; reports give the count.

A report less than thirty days old:

- weakens the place's works by 15% in a siege, as the besiegers know where they are weak;
- tells the AI the place's strength almost exactly (5% instead of up to 50% off).

## Opening a gate

One of them of rank member or higher, posted in a place their masters' army besieges, opens its gate: that day its walls, fort and gatehouse add nothing
to its defence and the besiegers do not pay to storm them; the archers on its towers still shoot. Their cover is spent and they come home. Once.

## Being unmasked

Every day each of them may be unmasked. The chance is 0.12% × (1 + their rank: 0 for a recruit, 1 for a member, 2 for an officer, 3 for a governor,
a marshal or a steward) × (1 + 2 × how watchful the nation is: 0.12, up to 0.62 in an empire whose censor and guard chamberlain are able and loyal)
× (0.6 + 0.8 × the skill × the loyalty of the magistrate of the place where they serve) × (1.3 − their own skill). That is about one day in two thousand
for a skilled recruit of a nation that is no empire, and about one in seventy for a clumsy marshal of a watchful empire, in a place an able and loyal
magistrate keeps. Unmasked, they are removed from that nation, whatever they led there left without them; that nation holds a grudge (1.5), and the
spying nation's network there falls by 25 points. Then:

- by a warmonger nation, six times in ten, they are **put to death**;
- otherwise they are **held captive**, and their nation may ransom them as any captive;
- if their own court already has forty people, they are **driven out** and lost.

Nobody locked up and nobody in the middle of a duel is unmasked meanwhile.

## The AI

Every fifteen days, one time in four, a nation the AI runs sends its most skilled free person (skill above 50%) to the first nation it is at war with or
bears a grudge against, while fewer than two of its people are abroad. Thirty worlds of 2,500 days ended with about ten spies abroad
each and 240 reports in hand; two or three gates were opened by treachery in each, and the spies caught or unmasked rose from 158 to 198 a world.

## Where it is

| | Node | C# |
|---|---|---|
| Sending, rising, reports, unmasking, treachery, the AI | `spies.js` | `Spies.cs` |
| Reports in sieges and the AI's estimate | `armies.js` (`siegeRound`, `pickTarget`) | `Armies.cs` |
| Orders `send_spy`, `recall_spy` | `spies.js` (`AGENT_ORDERS`), `hierarchy.js` | `Spies.cs` (`Orders`), `Hierarchy.cs` |
| What the player sees | `realm.js` (`intel`, `agents`) | `Realm.cs` |
| The public map's rounded garrisons | `mapapi.js` | `PublicMap.cs` |
| Tests | `test/spies.test.js` | `CitiesTests.cs` (golden `cities.json`) |
