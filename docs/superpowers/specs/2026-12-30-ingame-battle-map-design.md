# The battle map inside Meitou: design

Approved in conversation on 2026-12-30.

## Intent
The old C++ plugin (`client/rekenshi/battlemap`) had the full interface of the war: map, nations, command, government. Players now play through
Meitou, where only a small orders window exists. The two become one window inside the game, in the look of the desktop client's opening screen
(black lacquer, cinnabar, gold, rice paper).

## Goals
- One large window, opened and shut with **F1**. Kenshi's Tutorials window stays on **Ctrl+F1** (F6, first proposed, is kept by Meitou for its cinema).
- Five pages: **Map** 沙盤 (zoom, drag, borders, armies, battles, events), **Realm** 天下 (every nation and its power), **Command** 軍令 (choose armies,
  right-click to march or attack, unit orders, the war table), **Court** 大殿 (court, edicts, treasury, colonies, other nations), **You** 將 (character,
  rank, nation; join, found, leave).
- A button is shown only when the server says the player may give that order (`you.may`). The server decides every order; its answer stands at the foot.
- It replaces the orders window of PR #38, and nothing that window could do is lost.

## Not goals
Trade (later: the C# world has no market yet), the old server browser, chat, Discord, Spanish texts.

## Constraints
- Meitou 0.31.1, mod API 10, the `IUiExtension` node tree; .NET 11; warnings are errors; no Kenshi files in the repository.
- Snapshot extras go to every player, so nothing private may travel in them. Private data is asked for over the map API with the player's own key.
- The key itself is never put in an environment variable, a log or a message: the client passes the path of its key file.
- Text is drawn in Kenshi's font. The seal, the title and the page slips are pictures in the client's own fonts; Han characters use Ma Shan Zheng.

## Approaches
1. **Meitou overlay nodes, private data over the map API (picked).** Uses the engine's own controls, input and clipping, and the server's existing rules.
2. A MyGUI layout window (`AddWindow`): looks like Kenshi's own windows, but a zooming map and this theme do not fit it.
3. Porting the C++ drawing (D3D hook): works against Meitou, which has another renderer, and would be a second interface to keep.
Private data in snapshot extras was ruled out: every player's game receives them.

## How it is made
- `ArtOfWar.Core/Hosting/Desk`: all state and logic, no engine types: `Desk` (pages as columns of rows, each button with an id and what it does),
  `Errand` (an order that asks who, where, how much), `Chart` (zoom and pan), `Lands` (borders as strokes), `Ground` (strategic map ↔ game map).
- `ArtOfWar.Bridge/PlayerLink`: asks `/v1/me`, `/v1/realm`, `/v1/table` while the window is open, sends orders one after another.
- `ArtOfWar.Meitou/ArtWindow`: draws the desk; `Theme` holds the look.
- The desktop client writes `ingame.json` (address, name, key file, map picture) and names it in `AOW_CLIENT`; it is read again when the server moves.
- **Without the client** (Meitou started directly, or a game of one's own): Map and Realm work; Command, Court and You keep what the orders window did
  through the networked command, and say that the rest needs the client.
