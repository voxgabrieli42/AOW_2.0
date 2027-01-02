# Names

One name for what players see, one for code, one for files. Use these everywhere new; old names stay only in `client/rekenshi/` and in
the archived `art-of-war-kenshi` repository.

## The product

| Where | Name |
|---|---|
| Title, store page, window title | **Kenshi: Art Of War Online** |
| Subtitle | *Warring States of the Great Desert* |
| Engine line | *powered by Meitou* (always with the engine's own name; we do not ship or rename Meitou) |
| Short form (menus, notices) | Art Of War Online, or Art Of War |
| File and folder names (no colon allowed on Windows) | `ArtOfWarOnline` |
| Start menu shortcut | `Kenshi - Art Of War Online` |

## Repositories

| Repository | What it is |
|---|---|
| `voxgabrieli42/AOW_2.0` | **The project, from now on.** C# (strategic port, Meitou mod), the Node server while it is still the reference, the desktop client and the setup. Suggested rename: `art-of-war-online` (GitHub redirects the old URL). |
| `voxgabrieli42/art-of-war-kenshi` | **Archived:** the first edition, a C++ RE_Kenshi plugin on KenshiMP. Read-only reference and public history; no new work there. |

## Folders in AOW_2.0

| Path | |
|---|---|
| `src/ArtOfWar.<Part>/` | C# projects, namespace `ArtOfWar.<Part>` (`ArtOfWar.Core`, `ArtOfWar.Meitou`, later `ArtOfWar.Steam`) |
| `test/ArtOfWar.<Part>.Tests/` | their tests |
| `strategic-server/` | the Node reference server, until the port replaces it |
| `client/desktop/` | Kenshi: Art Of War Online, the desktop client (Electron) |
| `client/setup/` | the Windows setup (one exe) |
| `server/` | the beta server: one command, for a handful of testers (pm2 names `aow-<part>`) |
| `client/rekenshi/` | **legacy:** the RE_Kenshi plugin `KenshiAoW.dll` and its Linux and Windows installers, kept for players on unmodified Kenshi |
| `discord-bot/`, `loadtest/`, `tools/`, `docs/`, `docs/genesis/reports/`, `docs/genesis/research_notes/` | as before |

## Ids

| | |
|---|---|
| Meitou mod id | `art-of-war` (UI extensions `art-of-war.<part>`) |
| FCS records | `aow_<thing>` (`aow_hq_tent`, `aow_iron_squad`) |
| Link scheme | `artofwar://` (`artofwar://table[/<army>]`) |
| Per-user folder | `%LOCALAPPDATA%\ArtOfWarOnline\`, `~/.local/share/ArtOfWarOnline/`, `~/Library/Application Support/ArtOfWarOnline/` |

## Releases

| Tag | Assets |
|---|---|
| `client-v<version>` | `ArtOfWarOnline-<version>-win-x64.zip`, `ArtOfWarOnline-<version>-linux-x64.zip` (one top folder, `ArtOfWarOnline(.exe)` inside), and `ArtOfWarOnline-Setup.exe` with no version in its name so `/releases/latest/download/ArtOfWarOnline-Setup.exe` always works |
| `mod-v<version>` | `ArtOfWar.Meitou-<version>.zip`, the Meitou mod folder |
| `beta-server` | `server.json`, where the beta server is now; the server writes it ([server/](../../server/README.md)). A pre-release, so it is never "latest" |

## Branches

`main` is what ships. Work goes on `feat/<topic>`, `fix/<topic>` or `port/<module>` and comes back through a pull request. Branches named
after a tool's worktree (`worktree-*`) and GitHub's upload branches (`*-patch-*`) are deleted once merged.
