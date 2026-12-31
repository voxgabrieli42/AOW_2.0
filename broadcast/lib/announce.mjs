// Discord takes no stream from outside (only a person sharing a screen in a voice channel can show video there),
// so what it gets is a message saying the broadcast is on and where to watch it, through a webhook of the server's own.
const WEBHOOK = /^https:\/\/(?:discord\.com|discordapp\.com)\/api\/webhooks\/\d+\/[\w-]+$/;

// What to post and where, or null when there is no webhook. The message pings nobody, whatever its words say.
export function announcement(env) {
  const url = String(env.BROADCAST_DISCORD_WEBHOOK ?? '').trim(); if (!WEBHOOK.test(url)) return null;
  const links = String(env.BROADCAST_WATCH_URLS ?? '').split(/[\s,]+/).filter((l) => /^https?:\/\/\S+$/.test(l));
  const text = String(env.BROADCAST_DISCORD_TEXT ?? '').trim() || 'Art of War está en vivo: las batallas y las marchas de los ejércitos, en directo.';
  return { url, body: { content: [text.slice(0, 1500), ...links].join('\n').slice(0, 2000), allowed_mentions: { parse: [] } } };
}

export async function announce(env, say = () => {}) {
  const a = announcement(env); if (!a) return false;
  try { const r = await fetch(a.url, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(a.body), signal: AbortSignal.timeout(8000) }); say(r.ok ? 'Discord was told the broadcast is on' : `Discord refused the announcement (${r.status})`); return r.ok; }
  catch { say('Discord could not be reached for the announcement'); return false; }
}
