// Where the picture is sent: one RTMP address per platform, made from the keys in the environment.
// wide: 1920x1080 at 60 frames a second (YouTube, Twitch). tall: 720x1280 at 30 (Instagram, TikTok).
// Discord takes no stream from outside: it gets an announcement and the watch page instead (see announce.mjs).
//
// A stream key is a password. On a shared machine every user can read every process's command line, so the key is
// never put on one: the address goes on ffmpeg's command line without it, and the key in a file only its owner reads
// (presetText, given to ffmpeg with -fpre).
const PLATFORMS = [
  { name: 'youtube', rendition: 'wide', url: 'rtmp://a.rtmp.youtube.com/live2' },
  { name: 'twitch', rendition: 'wide', url: 'rtmp://live.twitch.tv/app' },
  { name: 'instagram', rendition: 'tall', url: null }, // Live Producer gives a new address and key every session
  { name: 'tiktok', rendition: 'tall', url: null },    // so does TikTok, to the accounts it lets stream from outside
];
const clean = (v) => (typeof v === 'string' ? v.trim() : '');

export function destinationsFrom(env) {
  const out = [];
  for (const p of PLATFORMS) {
    const N = p.name.toUpperCase(), key = clean(env[`BROADCAST_${N}_KEY`]), url = (clean(env[`BROADCAST_${N}_URL`]) || p.url || '').replace(/\/+$/, '');
    const m = /^rtmps?:\/\/[^\s/]+\/(\S+)$/i.exec(url);
    if (!key || !m || /[\r\n\0]/.test(key) || key.length > 900) continue; // a line break in a key would be a second line in the key file
    const asked = clean(env[`BROADCAST_${N}_RENDITION`]);
    out.push({ name: p.name, rendition: asked === 'wide' || asked === 'tall' ? asked : p.rendition, url, app: m[1], secret: key });
  }
  return out;
}

// The file ffmpeg reads the key from: the place on the server (so ffmpeg does not take it for the key) and the key.
export const presetText = (d) => `rtmp_app=${d.app}\nrtmp_playpath=${d.secret}\n`;

// For anything that goes to a log or a status file, in case a key turns up in what ffmpeg says.
export function redact(text, destinations) {
  let out = String(text);
  for (const s of destinations.map((d) => d.secret).filter(Boolean).sort((a, b) => b.length - a.length)) out = out.split(s).join('***');
  return out;
}

// The BROADCAST_ lines of an env file (~/.env.services), and nothing else from it.
export function parseEnvFile(text) {
  const out = {};
  for (const line of String(text).split(/\r?\n/)) {
    const m = /^\s*(?:export\s+)?(BROADCAST_[A-Z0-9_]+)\s*=\s*(.*?)\s*$/.exec(line); if (!m) continue;
    const q = /^(['"])(.*)\1$/.exec(m[2]);
    out[m[1]] = q ? q[2] : m[2];
  }
  return out;
}
