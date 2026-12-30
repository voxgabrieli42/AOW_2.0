# In-game battle map Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task.

**Goal:** One F1 window inside Meitou with the old plugin's map, realm, command and court, in the desktop client's look.

**Architecture:** An engine-free `Desk` in Core makes rows, map marks and wishes; `PlayerLink` in Bridge talks to the map API; `ArtWindow` in the mod draws.

**Tech Stack:** C#/.NET 11, Meitou.References 0.31.1, xunit, Electron client (node:test), Chromium for assets and previews.

**Spec:** docs/superpowers/specs/2026-12-30-ingame-battle-map-design.md

## Global Constraints
- Meitou mod API 10, `gameVersion >=0.31.0`; warnings are errors; no engine type in Core or Bridge.
- F1 opens; Ctrl+F1 is left to the game. No trade page.
- The key never leaves `PlayerLink` except as the Authorization header; no redirects are followed.
- Order field names are those of `client/rekenshi/battlemap/src/command.hpp`.

## Review Focus
1. Server unreachable or moved while the window is open: last data stays, the foot says so, the hand-off file is read again.
2. An army, person or unit chosen that no longer exists: dropped from the choice, never sent.
3. Odd or missing fields in the realm document: a gap, not a crash.
4. Small (1024×720) and 4K screens: everything inside the window, text scaled.
5. A window opened before the first snapshot or in a world without nations: a message, no exception.

## Tasks
- [ ] **1. The world's standing in the view.** `NationView.Standing` (`Score`, `Military`, `Territory`, `Economy`, `Diplomacy`, `Trade`, `Troops`, `Allies`, `Wars`),
  filled by `StrategicHost.MakeView` and `MapDocument`. Test: both sources give the scores of `PublicMap.Nations`; the packet carries them.
- [ ] **2. Map geometry.** `Lands.Between(places)`, `.Strokes(owners)` → `(X1,Y1,X2,Y2,Nation)`; `Chart` (`Zoom`, `ToScreen`, `ToMap`, `Drag`, `Wheel`, `Fit`, `Focus`); `Ground`.
  Tests: a stroke separates only different owners; the point under the pointer stays under a wheel; `Ground` puts API places where the view has them.
- [ ] **3. Errand and Desk.** Rows, pages, choices, `Outbox` of `Wish`. Tests per page: exact JSON of every order; no button without `may`; review focus 2, 3, 5.
- [ ] **4. PlayerLink.** Against the real `MapServer`: me, realm, order refused and given, table edit; review focus 1; key never in errors.
- [ ] **5. The client's hand-off.** `client/desktop/lib/ingame.js` (`write`, `ENV`), `launch({ingame})`, `main.js`. node tests.
- [ ] **6. Theme and window.** Assets by `tools/meitou/theme/make.js`; `ArtWindow`; replaces `OrdersWindow`; pack.sh. Smoke: F1, clicks, right-click march, review focus 4.
- [ ] **7. Previews, docs, version 0.10.0**, full test run, review, push.
