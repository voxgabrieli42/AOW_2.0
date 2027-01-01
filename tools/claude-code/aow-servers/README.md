# aow-servers

A Claude Code plugin that adds an `/aow` command: a pane beside the chat showing the Art of War servers live (the war's day and season, who is online, battles going on and the last ones fought, and the Crimson Caravan bot's last log line). It polls the live-map API every 10 seconds (`MAP` in `hooks/register.tsx`, default `http://127.0.0.1:4043`).

## Install

Plugin source only (no build step). Load the folder as a local plugin, then run `/aow`. The pane API is only in Claude Code builds that support plugin panes. Where `--plugin-dir` is available:

```bash
claude --plugin-dir tools/claude-code/aow-servers
```

Edit `MAP` and `BOT_LOG` at the top of `hooks/register.tsx` for your setup (hooks have no environment access; `BOT_LOG` is empty by default).

`tests/pane.test.tsx` uses `claude-code/testing`, which ships with the plugin tooling; `types/index.d.ts` holds the plugin's own types. The generated `.claude-plugin/types/` folder (which `tsconfig.json` extends) is not included, so type-checking needs the plugin tooling to regenerate it. Not run from this repository.
