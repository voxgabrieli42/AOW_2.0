# The broadcast

A picture of the war made to be watched: a director follows the battles and the armies on the march by itself, a controller can take
the camera, and the same picture goes to YouTube, Twitch, Instagram and TikTok at once, with an announcement to Discord.

It films the **war map**, not Kenshi's 3D world. The map is what this server has: every place, army and battle, live. Kenshi's own
picture needs a player's game and a graphics card to capture it, which is the later part of the broadcast in
[docs/mechanics/BATTLES.md](../docs/mechanics/BATTLES.md).

```
 map API (/v1/map)                      server.mjs, port 4046                      stream.mjs
 the strategic server  ── read ──►  the one director: which shot is on air  ◄── read ──  render workers ─► ffmpeg (H.264)
                                    /          the stage, as a page                         ├─► YouTube   1920x1080, 60 fps
                                    /control   the controller (token)                       ├─► Twitch    1920x1080, 60 fps
                                                                                            ├─► Instagram  720x1280, 30 fps
                                                                                            └─► TikTok     720x1280, 30 fps
```

## Run it

```sh
cd broadcast && npm install
PORT=4046 MAP=http://127.0.0.1:4043 node server.mjs       # the stage: http://127.0.0.1:4046/   the controller: /control
node stream.mjs --record sample.mkv --seconds 30          # try the stream with no platform: 30 seconds to a file
node stream.mjs                                           # send to every platform that has a key
```

Or with pm2: `pm2 start ecosystem.config.cjs --only aow-broadcast`, and `--only aow-broadcast-stream` when it is time to go live.

The server needs Node 18.19 or later; the stream also needs `ffmpeg` with libx264 (6.1 was used) and `mkfifo`, so Linux.

## What the director shows

Every shot has a score, and the director holds one for 12 seconds (the controller can change that) before moving to the best one it has
not just shown:

| Shot | Score | What is framed |
|---|---|---|
| A battle | fight 100, orders 75, parley 65, plus a little for its size | The place it is fought for |
| A march | siege 50, attack 45, return 25, plus size, plus 15 against an enemy at war | The armies of one nation going to one place, and that place |
| The whole map | 15, growing while it has not been seen | Everything |

A fight that breaks out interrupts a lesser shot after 4 seconds. Between places far apart the picture dips to dark and comes back;
between near ones the camera glides. Armies are drawn part of the way between the world's steps, so they march instead of jumping.

The server is the only director. The page, the controller's preview and each stream are told which shot is on air and show the same one.

## The controller

`/control` asks for the control token: `data/control-token`, made the first time the server starts, or `BROADCAST_CONTROL_TOKEN`.
`/control#<token>` opens it directly; the token is taken out of the address at once. Without the token nothing can be changed.

| | Mouse | Keyboard | Gamepad (buttons can be reassigned on the page) |
|---|---|---|---|
| Director chooses | Automática | A | button 1 |
| Whole map | Panorama | O | button 9 |
| Next shot | Siguiente plano | N or space | button 0 |
| Pin a battle, an army | click it in the lists | B, M (the next one) | buttons 2, 3 |
| Free camera | drag and wheel on the preview | F, arrows, + and − | left stick moves, right stick zooms, buttons 4 and 5 |

Also: zoom on top of the director's framing, seconds per shot, layers (territory, names, trails, caravans, the card, nations, news), and
a **delay** of up to 15 minutes. The map shows every army to everybody, so a live picture tells a player where the enemy is marching;
with a delay the picture shows the war as it was that long ago.

## Platforms and keys

Keys are read from the environment or from the `BROADCAST_` lines of `~/.env.services` (`BROADCAST_ENV_FILE` names another file).

| Platform | Set | Picture |
|---|---|---|
| YouTube | `BROADCAST_YOUTUBE_KEY` | wide |
| Twitch | `BROADCAST_TWITCH_KEY` (`BROADCAST_TWITCH_URL` for an ingest server near you) | wide |
| Instagram | `BROADCAST_INSTAGRAM_URL` and `BROADCAST_INSTAGRAM_KEY`, from Live Producer, new every session | tall |
| TikTok | `BROADCAST_TIKTOK_URL` and `BROADCAST_TIKTOK_KEY`, for accounts TikTok lets stream from outside, new every session | tall (`BROADCAST_TIKTOK_RENDITION=wide` for the wide one) |
| Discord | `BROADCAST_DISCORD_WEBHOOK`, `BROADCAST_WATCH_URLS` (the links to post), `BROADCAST_DISCORD_TEXT` | a message when the stream goes live |

**Discord takes no stream from outside.** Video in Discord is somebody sharing a screen in a voice channel (Go Live). To show the broadcast
there, open the stage page or the YouTube or Twitch stream on a PC and share that window. The webhook only announces it.

Other settings: `BROADCAST_WIDE_SIZE=1280x720`, `BROADCAST_WIDE_FPS=30`, `BROADCAST_WIDE_KBPS` (6000), `BROADCAST_WIDE_WORKERS` (2),
`BROADCAST_X264_PRESET` (veryfast), `BROADCAST_TALL_KBPS` (3500), `BROADCAST_AUDIO` (a sound file played in a loop; silence without it),
`BROADCAST_SERVER` (http://127.0.0.1:4046), `BROADCAST_DATA` (the `data` folder).

A destination that fails is tried again by itself, after 3 seconds and then longer, and the others never notice. The controller shows
which are live.

### Keys on a shared machine

A stream key is a password, and on Linux every user can read every process's command line. So a key is never put on one: ffmpeg is given
the ingest address without it and reads the key from a file only its owner can read (`data/run/*.ffpreset`, removed when the stream
stops). Keys are also kept out of the log and out of what the controller is told.

## What it costs to run

Measured on the staging host (8 cores, no graphics card, shared with the game server), drawing the live map:

| Picture | Frames drawn of those sent | Processor |
|---|---|---|
| 1920x1080 at 60 | 46 to 51 of 60; the encoder repeats the rest, so the stream still carries 60 | about 4.5 cores |
| 1280x720 at 60 | 59 of 60 | about 3.5 cores |
| 1920x1080 at 30 | 30 of 30 | about 3.3 cores |
| 720x1280 at 30 (tall) | 30 of 30 | about 1 core |

Memory stays near 500 MB for the drawing and 500 MB for the encoder. More workers or a faster x264 preset do not raise the first figure
there: that host has no cores left. On a machine with them, or one with a graphics card running OBS with the stage page as a browser
source (`/` or `/?layout=tall`), 1080p at 60 is drawn in full.

## Files

| Path | What it is |
|---|---|
| `server.mjs` | The stage and controller pages, the public copy of the map, the picture's state, the one director |
| `stream.mjs` | Starts a pipeline for each picture that has somewhere to go; writes `data/stream-status.json` |
| `lib/pipeline.mjs`, `lib/render-worker.mjs` | Render workers into a named pipe, the encoder, one pusher per destination |
| `lib/destinations.mjs`, `lib/renditions.mjs`, `lib/announce.mjs` | Keys to addresses, sizes and rates, the Discord message |
| `public/shared/` | What the browser and the stream both run: `director.js`, `timeline.js`, `camera.js`, `stage.js`, `render.js`, `state.js` |
| `public/stage.*`, `public/control.*` | The two pages |

`npm test` runs 108 tests in about 40 seconds. The pipeline tests use the real ffmpeg and an RTMP server on this machine; nothing leaves
it. Tests listen on ports 4081 to 4099.
