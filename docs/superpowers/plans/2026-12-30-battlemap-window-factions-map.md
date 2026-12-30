# Battle Map window: Factions and Map tabs — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A window over the game, opened with L, with the tabs Factions and Map; the other tabs of the design come in later plans.

**Architecture:** Everything these two tabs show is public, so it travels in the view every game already gets (`StrategicView`, packed as
JSON by `ViewPacket`). Each nation gains its standing (ruler's title, share of the map, regions, armies, cities, cats, routes, allies, wars,
vassals, power by part, score), read by one parser from the same rows the map API serves. What the window shows is worked out in Core
(`BattleMapModel`, pure and tested there); the Meitou project only turns it into `UiNode` trees and handles the key and the clicks.

**Tech Stack:** C# / .NET 11, Meitou.References 0.31.1 (code-mod API 10), xUnit, `tools/meitou/Smoke` against the real game assemblies.

**Spec:** `docs/superpowers/specs/2026-12-30-battlemap-window-design.md`

## Global Constraints

- Meitou 0.31.1, code-mod API 10; the window is a contribution to `UiSlots.Overlay` (`"hud.overlay"`), made of `UiNode`s.
- The key is an `AddKeyAction` (rebindable), default `Key.L`; it must not be F1 (Kenshi's help), U (the report), F, G or V (other mods).
- The map tab opens the game's own map: `context.Interface.OpenScreen(ModScreen.Overview, target with Tab = 0)`.
- Nothing changes in the strategic world: no rule, no golden trace (`tools/fixtures.sh` must give the same files).
- No waiting on the game's thread; the window lays out only what it shows, from the last view.
- The look of the old plugin: dark panels, the red accent, the Factions table's columns as `client/rekenshi/battlemap` draws them.
- Code, comments and docs in English; repository style (`docs/PORT.md` "Porting rules"; one rule, one place).

## Review Focus

- A server or save from before this change sends nations without a standing: the window must show the table with the parts it has, never throw.
- A nation that dies while the window shows it chosen: the choice falls back to none, and the details panel says nothing of it.
- More nations than the table fits (31 in a grown world): the table scrolls; nothing is cut off silently.
- The view not yet there (just joined, or a server whose nations are elsewhere and have not come): the window says it is waiting.
- The key pressed while typing in a text box (chat, console): the game's own rule applies; the window does not open under the player's fingers.

---

### Task 1: Each nation's standing in the view

**Files:**
- Create: `src/ArtOfWar.Core/Hosting/NationStanding.cs`
- Modify: `src/ArtOfWar.Core/Hosting/StrategicView.cs` (add `NationStanding? Standing = null` as the last parameter of `NationView`)
- Modify: `src/ArtOfWar.Core/Hosting/StrategicHost.cs` (`MakeView` fills it)
- Modify: `src/ArtOfWar.Core/Hosting/MapDocument.cs` (a served map fills it from its `factions`)
- Test: `test/ArtOfWar.Core.Tests/BattleMapTests.cs` (new)

**Interfaces:**
- Produces:
  - `public sealed record NationStanding(string Title, string? Ruler, string Rank, double Occupation, IReadOnlyDictionary<string, int> Regions, int Armies, int Cities, int Towns, double Troops, double Population, double Cats, int Routes, IReadOnlyList<int> Allies, IReadOnlyList<int> Wars, IReadOnlyList<int> Vassals, int? Lord, IReadOnlyDictionary<string, double> Power, double Score)`
  - `public static NationStanding? NationStanding.Read(JsonElement row)`: a row of `/v1/map`'s `factions` (the shape `PublicMap.Nations` writes); null when it lacks `power` or `score` (an older server).
  - `public static IReadOnlyDictionary<int, NationStanding> NationStanding.Of(World w)`: `PublicMap.Nations(w)` written as JSON and read back with `Read`, by nation id. One parser for both ways.

- [ ] **Step 1: Write the failing tests** in `BattleMapTests`:
  - `A_view_tells_each_nation_s_standing_as_the_map_api_does`: grow `Sim.CreateWorld(new WorldOptions(Seed: 5, Bots: 3))` 400 days; `MakeView`; for every nation, `Standing` equals `NationStanding.Read` of the matching row of `JsonDocument.Parse(WorldJson.Json(PublicMap.Document(w, bounds, 0.5)))`'s `factions`, compared field by field (`Assert.Equivalent`).
  - `The_standing_survives_the_way_to_a_joined_game`: `ViewPacket.Unpack(ViewPacket.Pack(view))` keeps every `Standing` (`Assert.Equivalent`).
  - `A_served_map_brings_the_standing_too`: `MapDocument.Read` of that same document gives nations whose `Standing` equals the host's.
  - `An_older_server_s_nations_have_no_standing`: a `factions` row with `power` and `score` removed reads as `Standing == null`, and `MapDocument.Read` still gives the nation.

- [ ] **Step 2: Run them to see them fail**

Run: `~/.dotnet/dotnet test test/ArtOfWar.Core.Tests --filter BattleMapTests`
Expected: build error, `NationStanding` does not exist.

- [ ] **Step 3: Implement `NationStanding` and fill it in `MakeView` and `MapDocument.Read`** as the Interfaces block says. `Title` is `ruler.title`, `Ruler` is `ruler.name`; numbers as the row has them.

- [ ] **Step 4: Run the tests, and all of Core**

Run: `~/.dotnet/dotnet test ArtOfWar.slnx --nologo -v q`
Expected: all pass; `tools/fixtures.sh` then `git status --short test/` shows no change.

- [ ] **Step 5: Commit** — `git commit -m "Each nation's standing in the view every game gets"` (with the repository's attribution lines).

### Task 2: What the window shows (`BattleMapModel`)

**Files:**
- Create: `src/ArtOfWar.Core/Hosting/BattleMapModel.cs`
- Test: `test/ArtOfWar.Core.Tests/BattleMapTests.cs`

**Interfaces:**
- Consumes: `StrategicView`, `NationView.Standing` (Task 1).
- Produces:
  - `public enum BattleMapTab { Map, Factions }` (later plans add Command, Government, Play at the end).
  - `public sealed record FactionRow(int Rank, int Id, string Name, string Ruler, (double R, double G, double B) Colour, string Share, string MainRegion, string Armies, string Cities, string Cats, string Routes, string Allies, string Wars, double Score, double ScoreOfBest)`: texts as the table prints them (`"25.8 %"`, `"23.0k"` for cats over 9,999, `"—"` where the standing is missing).
  - `public static IReadOnlyList<FactionRow> BattleMapModel.Factions(StrategicView v)`: strongest first (by `Score`, then id); nations without standing after those with one, by places.
  - `public sealed record FactionDetail(string Name, string Ruler, IReadOnlyList<(string Part, double Points, double Most)> Power, double Score, IReadOnlyList<(string Region, int Places)> Regions, IReadOnlyList<string> AtWarWith, IReadOnlyList<string> Vassals, string? Lord, int Places, double Population, int? Capital)`
  - `public static FactionDetail? BattleMapModel.Detail(StrategicView v, int? nation)`: null when the nation is gone.
  - `public sealed record MapCounts(int Nations, int Wars, int Armies, int Events)` and `public static MapCounts BattleMapModel.Counts(StrategicView v)`.
  - `public static IReadOnlyList<NewsView> BattleMapModel.News(StrategicView v, IReadOnlySet<string> hidden)`: newest first, without the categories in `hidden`.
  - `public static readonly IReadOnlyList<(string Key, string Label)> BattleMapModel.Categories`: the news filters, in this order: combat, conquest, diplomacy, trade, court ("interior" in the old plugin).
  - The power parts in `POWER_WEIGHTS` order with their most: military 300, territory 250, economy 200, diplomacy 150, trade 100.

- [ ] **Step 1: Write the failing tests**:
  - `The_table_puts_the_strongest_first_and_prints_as_the_old_map`: on the Task 1 world, rows are in descending `Score`; the first row's `Share` ends in `" %"` with one decimal; a nation with 23,000 cats prints `"23.0k"`.
  - `A_nation_without_standing_is_listed_with_dashes`: a view whose last nation has `Standing = null` lists it last with `"—"` in every standing column, and does not throw.
  - `The_details_of_a_nation_that_is_gone_are_none`: `Detail(v, 9999)` and `Detail(v, null)` are null; `Detail(v, first.Id).Power` has the five parts in order with their most.
  - `The_news_hides_the_categories_asked_and_keeps_the_order`: hiding `"combat"` leaves no combat event, the rest newest first.

- [ ] **Step 2: Run them to see them fail** — `--filter BattleMapTests`; expected: `BattleMapModel` does not exist.

- [ ] **Step 3: Implement `BattleMapModel`** as the Interfaces block says. The main region is the one with most places (`PublicMap.Regions` names).

- [ ] **Step 4: Run** `~/.dotnet/dotnet test test/ArtOfWar.Core.Tests --filter BattleMapTests` — expected: PASS.

- [ ] **Step 5: Commit** — `"What the Battle Map window shows: the nations' table, details, counts and news"`.

### Task 3: The window in the game: key, tabs, Factions and Map

**Files:**
- Create: `src/ArtOfWar.Meitou/BattleMap.cs` (the `IUiExtension`: state, layout, actions)
- Modify: `src/ArtOfWar.Meitou/ArtOfWarMod.cs` (register it, the key action, and an `AddFrame` that hands it the last view)
- Modify: `tools/meitou/Smoke/Program.cs` (checks below)
- Create: `src/ArtOfWar.Meitou/mod/` nothing new unless an image is needed (then `tools/mods/pack.sh` and `tools/meitou/pack.sh` copy it)

**Interfaces:**
- Consumes: `BattleMapModel` (Task 2), `StrategicView`.
- Produces:
  - `sealed class BattleMap(string id, ModInterface screens) : IUiExtension` with:
    - `internal void Toggle()` (the key action), `internal void See(StrategicView? view)` (from `AddFrame`, each frame: keeps the reference only),
    - `internal UiNode? Layout(UiFrameContext frame)` (the overlay contribution; null while closed),
    - `internal void Press(string argument)` (the one registered action; arguments `tab:map`, `tab:factions`, `nation:<id>`, `see:<id>`, `news:<category>`, `close`),
    - `internal BattleMapTab Tab`, `internal int? Chosen`, `internal bool Open` for the Smoke checks.
  - Layout: a window of 80 % of the viewport, centred, draggable by its title bar; a title bar with "ART OF WAR", the tab buttons, the day and season, and a close button; under it the tab.
  - Factions tab: a `ScrollView` table with the columns of `FactionRow` (rank, nation and ruler, share, armies, cities, cats, routes, allies, power bar), a row press chooses the nation; on the right, the `FactionDetail` panel with a "See on the map" button (`see:<id>`).
  - Map tab: pressing it (or `see:<id>`) calls `screens.OpenScreen(ModScreen.Overview, new ScreenTarget { Tab = 0 })` and closes the big window; while the game's map shows (`screens.IsOpen(ModScreen.Overview)`), a column docked right of `screens.ScreenBounds(ModScreen.Overview)` shows `MapCounts`, the category buttons and the `News` list. The column closes with the map.
  - While no view has come: one line, "The nations have not reached this game yet."

- [ ] **Step 1: Write the failing Smoke checks** in `tools/meitou/Smoke/Program.cs`, on the world it already grows (`world`, `view`):
  - `"the Battle Map opens and closes with its key"`: `Toggle()`; `Open` true; `Layout(...)` not null; `Toggle()`; `Layout` null.
  - `"the Factions tab lists every nation, strongest first"`: after `Press("tab:factions")`, the layout's table has one row node per nation in `view.Nations`, in `BattleMapModel.Factions` order (find row nodes by id prefix `factions.row.`).
  - `"a row chooses its nation, and a dead one is let go"`: `Press($"nation:{id}")` sets `Chosen`; after `See` with a view without that nation, `Chosen` is null.
  - `"a long table scrolls"`: the rows' parent is a `UiNodeKind.ScrollView`.
  - `"without a view it says it waits"`: a new `BattleMap`, `See(null)`, opened: the layout has the waiting line and no table.
  - Lay out with a `UiFrameContext` of 1600 x 900 the way the Smoke can make one; if it cannot, `Layout` takes `UiRect viewport` instead and the overlay contribution passes `frame.Viewport`.

- [ ] **Step 2: Run them to see them fail**

Run: `tools/meitou/pack.sh >/dev/null && ~/.dotnet/dotnet run --project tools/meitou/Smoke -p:MeitouLib=$HOME/aow-server/meitou/0.31.1`
Expected: build error, `BattleMap` does not exist.

- [ ] **Step 3: Implement `BattleMap` and register it** (`context.AddUi(battleMap)`, `context.AddKeyAction("battlemap", "Art of War: the Battle Map", battleMap.Toggle, Binding.Of(Key.L))`, `context.AddFrame(f => battleMap.See(f.Snapshot.Extra<StrategicView>()))`). Styles registered once in `Register` (dark panel, red accent from the old plugin's palette in `client/rekenshi/battlemap/src/ui.hpp`).

- [ ] **Step 4: Run Smoke and all tests**

Run: the Smoke command above, then `~/.dotnet/dotnet test ArtOfWar.slnx --nologo -v q`
Expected: every Smoke line `ok`, no `FAIL`; all tests pass.

- [ ] **Step 5: Commit** — `"The Battle Map window in the game: L opens it, with the nations' table and the news beside the map"`.

### Task 4: Seen in a real game, and written down

**Files:**
- Modify: `docs/MEITOU.md` (the window: key, tabs, what comes from where; remove it from "still to do" for these two tabs)
- Modify: `docs/BATTLEMAP.md` (a line at the top: in Meitou, the window is `src/ArtOfWar.Meitou/BattleMap.cs`; the rest describes the KenshiMP plugin)

- [ ] **Step 1: Look at it in a joined game** with the rehearsal used before (a copy of the beta's save served by `server/game.mjs` on ports 4073-4076, a client with `--low-end --texture-quality 4` under Xvfb on `:97`, a guard that stops it below 900 MB free): press L, take a picture of Factions; press a row, then "See on the map", take a picture of the map with the news column. Open the chat and type a word with an L in it: the window must not open. Expected: both readable, the table and the column inside the screen at 1400 x 900, no `art-of-war` error in either log.
- [ ] **Step 2: Write the docs** as listed above, with the two pictures' findings (not the pictures) in `docs/MEITOU.md`.
- [ ] **Step 3: Commit and push** the branch `battlemap-window`, and open a draft PR into `meitou-0.30-multiplayer` that says what was seen and what was not (the other tabs; a release needs ArtOfWar, catalogue, client, server in that order).
