# The Battle Map window inside the game (Meitou)

## Intent

A player leads their nation without leaving Kenshi. The KenshiMP plugin had this: a window on F1 with tabs (map, factions, command,
government, trade, play; `docs/BATTLEMAP.md`, `client/rekenshi/battlemap`). Meitou does not load that plugin. The mod now shows the
nations, borders and armies on the game's own map, says the news, and has the `nation` console command; the desktop client has the Hall, the
War Table and the Battle page. What is missing is the window. `docs/MEITOU.md` lists it as still to do.

## Goals

- One key opens and closes a window over the game, with tabs:
  - **Map**: opens the game's own world map (Overview, tab 0), which already has the borders, places and armies, and puts beside it a
    column with the news (newest first, with category filters) and the counts (nations, wars, armies, events).
  - **Factions**: the table of nations as the old plugin had it (rank, nation and ruler, share of the map, armies, cities, cats, routes,
    allies, power) and, for the chosen one, its power score by part, regions, wars and vassals. "See on the map" opens Map on it.
  - **Command**: for whoever leads troops, their nation's armies (troops, morale, food, mission, units) and the orders the map API takes:
    march to a place, attack, hold, return, and the unit orders. A refused order says why, in the server's words.
  - **Government**: what the player's rank lets them see of their nation (`Realm.Of`) and the decisions it lets them take.
  - **Play**: character and nation, as the Hall: choose or name a character, join a nation that takes players. Founding stays in the game
    (`nation found`), as the Hall says.
- It looks like the old plugin: dark panels, the red accent, the same tables and words (`client/rekenshi/battlemap`, `preview` draws it).
- Every answer is the server's: the same rules and the same refusals as the desktop client, because they come from the same place.
- It works on the beta server (a joined game) and in a game of one's own (the mod runs the world itself).

## Non-goals

- Trade: the mod's world has no players' market yet.
- A map drawn inside the window: Meitou's windows cannot draw lines; the game's map has the borders already.
- Replacing the desktop client: it stays, for players outside the game and for the War Table and the Battle page.
- New rules: nothing changes in the strategic world; the golden traces stay as they are.

## Anti-goals

- A player sees what their rank or their nation does not let them see (another nation's government, armies that are hidden).
- The window slows the game: no waiting for the network on the game's thread, and no work every frame beyond laying out what is shown.
- Somebody else's order goes out under a player's name: the key never leaves the player's computer except to the server it belongs to.

## Constraints

- Meitou 0.31.1, code-mod API 10: windows are `UiNode` trees in `UiSlots.Overlay` (panels, labels, buttons, images, text boxes, scroll
  views; draggable with `Delta`), keys through `AddKeyAction` (rebindable), the game's map through `context.Interface.OpenScreen(Overview,
  tab 0)` and `ScreenBounds`. Both of Meitou's interface styles draw the overlay.
- What the server sends every game (`StrategicView`, the snapshot extra) is the same for everybody, so it may only hold what is public. A
  player's own government, armies and characters come from the map API (`/v1/me`, `/v1/realm`, `/v1/order`, `/v1/play`), which checks
  their key.
- The server and every player run the same build of the mod: a change means a new ArtOfWar version, the catalogue, a client release, then the
  server (`docs/MODS.md`).
- The beta's clock: a strategic day every 109 seconds. Nothing in the window needs to refresh faster than every few seconds.

## Approaches

1. **The window asks the map API, with the player's key (chosen).** The desktop client launches the game, so it can tell it the server's
   address, the player's name and their key (environment variables of the game process, read by the mod in a joined game). The window asks
   on a thread of its own and draws the last answer. In a game of one's own there is no server: the same requests are answered by the mod's
   own host (`MapApi` in the process), with no network and a key made for the local player. One request layer, two ways to answer it.
   *Trades:* needs the client to start the game (it does, through Play); a game started by hand on a server gets only the public tabs.
2. **Ask the server through Meitou's networked commands.** No key needed: the server knows the seat. But the server can only answer a seat
   with chat text (`World.Post`), and what it sends every game is the same for all, so a player's government would have to go to everybody,
   or be squeezed into text. *Rejected:* it shows what should stay private, or it cannot carry tables.
3. **Port the old plugin's drawing.** Draw everything into one picture, as the KenshiMP plugin did, and show it as an image. *Rejected:*
   Meitou does not take a picture that changes every frame, clicks would need their own hit tests, and the game's map would be duplicated.

## Decided

- The in-game window, with the five tabs above (the user, 2026-12-30). Trade left out (proposed, accepted).
- The look of the old plugin (proposed, accepted).
- Approach 1 (the designer's call; the user handed over the how).

## Left to the builder

- The key that opens it: one the game and the beta's other mods leave free (F1 is Kenshi's help; U is the mod's report; F is Combat Mode).
- The names of the environment variables, and how the client passes the key. They must not be `AOW_MAP_URL` or `AOW_MAP_LISTEN`, which tell
  a server where its nations are.
- How often each tab asks again (on opening, on a change of tab, then every few seconds while open), and what it shows while waiting or when
  the server does not answer.
- Splitting the work so each tab can ship and be tried alone, Factions and Map first, since they need no key.
- How to check it: the UI trees built without a game (as `tools/meitou/Smoke` does), the requests against `MapApi` in the process, and one
  look in a real joined game under Xvfb.
