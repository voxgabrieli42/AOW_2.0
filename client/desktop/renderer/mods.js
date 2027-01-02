'use strict';
// The Mods page (百工, the hundred crafts): whose work the server plays with, what each mod does, what of Art of War it meets, and what else there is and
// what it waits for. The credits come first: none of this is ours.
const AowMods = (() => {
  const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const mb = (n) => `${Math.max(1, Math.round(n / 1048576))} MB`;
  const many = (n, one, more = `${one}s`) => `${n} ${n === 1 ? one : more}`;
  const link = (to, text) => `<a href="#" data-open="${esc(to)}">${esc(text)}</a>`;

  // [what the catalogue says of it, its title, what that means]; the first two are not its 'use': what the server plays with, and our own
  const GROUPS = [
    ['on', '用', 'On the server', 'You have these when you take the field.'],
    ['own', '本', 'Ours', 'What ties them to Art of War and to each other.'],
    ['yes', '備', 'Ready', 'They work here. Whoever keeps the server chooses which are on it.'],
    ['later', '待', 'Not yet', 'Something is still to be done, here or at their creator\'s.'],
    ['permission', '請', 'For their creator to say', 'They have no licence, so only their creator may let others hand them out. Until then they are yours to get from the Steam Workshop.'],
    ['player', '賞', 'For your own games', 'A matter of taste, and on a server everybody has to have the same mods.'],
    ['engine', '異', 'Of another engine', 'Made for the original Kenshi. They are here because their idea is good.'],
    ['tool', '器', 'A tool for makers', ''],
  ];

  const uses = (mod, server) => (mod.packages ?? []).some((p) => server.some((m) => m.id === p.id && p.sha256.startsWith(m.file)));
  const built = (m) => (m.packages ?? []).find((p) => p.built)?.built;
  const changed = (m) => (m.packages ?? []).find((p) => p.changed)?.changed; // what is not as its creator published it
  const groups = ({ catalogue, server }) => GROUPS.map(([key, han, title, means]) => ({ key, han, title, means, mods: catalogue.filter((m) => (m.own ? 'own' : uses(m, server) ? 'on' : m.use) === key) })).filter((g) => g.mods.length);

  // Whose work the server plays with: "5 mods by TheIvoryDisaster and teppuM".
  function credits({ catalogue, server }) {
    const on = catalogue.filter((m) => !m.own && uses(m, server)), names = [...new Set(on.map((m) => m.creator))];
    return { mods: on.length, names: names.length > 1 ? `${names.slice(0, -1).join(', ')} and ${names.at(-1)}` : names[0] ?? '' };
  }

  function state(s) { // one line: where the files are
    if (s.unread) return ['bad', 'The server plays with mods this client cannot read about. It updates itself when it starts: close it and open it again in a few minutes.'];
    if (s.progress) return ['busy', `Fetching ${s.progress.name}, ${s.progress.n} of ${s.progress.of}: ${mb(s.progress.done)} of ${mb(s.progress.total)}`];
    if (s.problem) return ['bad', s.problem];
    if (!s.server.length) return ['', 'The server plays without mods for now.'];
    return s.toFetch ? ['', `${mb(s.toFetch)} are still to come. They are fetched by themselves, or when you take the field.`] : ['ok', 'All of them are in place.'];
  }

  function card(m, on) {
    const version = (m.packages ?? []).map((p) => p.version)[(m.packages ?? []).length > 1 ? 1 : 0];
    return `<article class="mod${on ? ' on' : ''}"><h4>${link(m.page, m.name)}${m.licence ? ` <span class="licence" title="Its licence">${esc(m.licence)}</span>` : ''}</h4>`
      + `<div class="by">by <b>${link(m.link, m.creator)}</b>${m.team ? `, ${esc(m.team)}` : ''}</div>`
      + `<p>${esc(m.what)}</p><p class="meets" title="What of Art of War it meets"><span class="han">兵法</span> ${esc(m.meets)}</p>${m.why ? `<p class="why">${esc(m.why)}</p>` : ''}${changed(m) ? `<p class="why">Changed here: ${esc(changed(m))}</p>` : ''}`
      + `<div class="foot">${[on && version ? `version ${esc(version)}` : '', link(m.page, 'its page'), m.workshop ? link(m.workshop, 'Steam Workshop') : '', built(m) ? link(built(m), 'built here from its source') : ''].filter(Boolean).join(' · ')}</div></article>`;
  }

  function page(s) {
    const c = credits(s), [kind, line] = state(s), p = s.progress;
    return `<h2><span class="han">百工</span> Mods</h2>`
      + `<p class="lead">${c.mods ? `The server plays with ${many(c.mods, 'mod')} by <b>${esc(c.names)}</b>. Thank you.` : 'Other people\'s work that Art Of War Online knows, and whose it is.'} `
      + 'Everything below belongs to the people named with it, who gave it away. The client fetches it as they published it and changes nothing in it' + `${s.catalogue.some(changed) ? ', except where a card says so' : ''}.</p>`
      + `<div class="panel modstate ${kind}"><div>${esc(line)}</div>${p ? `<div class="progress"><div class="bar" style="width:${p.total ? Math.round((p.done / p.total) * 100) : 0}%"></div><span></span></div>` : ''}`
      + (s.server.length ? '<div class="muted small">A mod can be a program, and a program can do on your computer what you can. These are fixed versions, tried here before they were chosen: the client refuses any file that is not exactly the one that was tried. Your Kenshi folder is left as it is.</div>' : '') + '</div>'
      + groups(s).map((g) => `<h3><span class="han">${g.han}</span> ${esc(g.title)}</h3>${g.means ? `<div class="hint modhint">${esc(g.means)}</div>` : ''}<div class="mods">${g.mods.map((m) => card(m, uses(m, s.server))).join('')}</div>`).join('');
  }
  return { page, state, groups, credits, uses };
})();
if (typeof module !== 'undefined') module.exports = AowMods;
