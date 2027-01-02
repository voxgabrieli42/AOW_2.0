'use strict';
// The Battle page (陣前, before the lines): the battles of the player's nation and single combat in them (docs/mechanics/DUELS.md). It only draws what GET /v1/realm says
// and what the player is choosing (ui); app.js asks, sends the orders and keeps ui. A day of a duel is five exchanges that arrive together: they are shown one by one.
const AowBattle = (() => {
  const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const many = (n, one, more = `${one}s`) => `${n} ${n === 1 ? one : more}`;
  const CHOICES = { p: ['攻', 'Press', 'pressed'], g: ['守', 'Guard', 'guarded'], f: ['詭', 'Feint', 'feinted'] }, NEXT = { p: 'g', g: 'f', f: 'p' };
  const WILLS = { honour: ['Leave when honour lets you', 'once the drum is silent, unless you are the stronger or ahead'], stand: ['Stand to the end', 'until one falls or night does'], hurt: ['Flee when badly hurt', 'a disgrace before the drum is silent'] };
  const MERCIES = { spare: ['Spare them', 'they leave the battle wounded'], take: ['Take them prisoner', 'their nation may ransom them'], kill: ['Kill them', 'their nation will remember it'] };
  const STAGES = { parley: 'The leaders speak between the lines', orders: 'The leaders give their orders', duel: 'Both armies stand and watch', fight: 'The fight goes on', over: 'It is over' };
  const ENDS = { refused: 'refused', unanswered: 'nobody answered', 'broken off': 'the battle swept them apart', 'broken in': 'troops broke in', night: 'night fell, and neither had yielded', honour: 'they parted with honour', fled: 'fled', fall: 'fell' };

  const fresh = () => ({ battle: null, me: null, plan: 'pgfpg', as: 'honour', method: 'spare', touched: false, sure: null, message: '', shown: new Map(), rules: false });
  const key = (b) => `${b.id}:${b.duel?.day}:${b.duel?.from}`;

  // The battle to show: the one chosen, else one with a duel that concerns the player, else the newest still fought.
  function pick(realm, ui) {
    const now = (realm?.battles ?? []).filter((b) => !b.result);
    return now.find((b) => b.id === ui.battle) ?? now.find((b) => b.room?.called || b.room?.plan) ?? now.find((b) => b.duel?.fight && !b.duel.end) ?? now[0] ?? null;
  }
  // How far the blows have been told: marks left to each, and whether there are more to tell.
  function told(b, ui) {
    const f = b.duel?.fight; if (!f) return null;
    const n = Math.min(ui.shown.get(key(b)) ?? f.blows.length, f.blows.length), marks = [...f.full];
    for (const [by, hit] of f.blows.slice(0, n)) if (by != null) marks[1 - by] -= hit;
    return { n, marks: marks.map((x) => Math.max(0, x)), more: n < f.blows.length, drum: Math.max(0, f.drum - n) };
  }
  // A duel seen for the first time is told at once as far as it has gone; what comes later, blow by blow. True while there is something left to tell.
  function tell(realm, ui) {
    let more = false;
    for (const b of realm?.battles ?? []) { const f = b.duel?.fight; if (!f) continue; const k = key(b); if (!ui.shown.has(k)) ui.shown.set(k, f.blows.length); else if (ui.shown.get(k) < f.blows.length) { ui.shown.set(k, ui.shown.get(k) + 1); more ||= ui.shown.get(k) < f.blows.length; } }
    return more;
  }

  const pips = (left, full) => `<span class="pips" title="${left} of ${full} marks left">${'<i class="on"></i>'.repeat(left)}${'<i></i>'.repeat(Math.max(0, full - left))}</span>`;
  const meter = (o) => `<div class="meter" title="You fell them ${o.win}%, they fell you ${o.lose}%, and the rest end with both standing"><span class="win" style="width:${o.win}%"></span><span class="none" style="width:${Math.max(0, 100 - o.win - o.lose)}%"></span><span class="lose" style="width:${o.lose}%"></span></div>`;
  const button = (what, text, { kind = 'lacquer', off = false, title = '', data = '' } = {}) => `<button class="${kind} small" data-do="${what}"${data}${off ? ' disabled' : ''}${title ? ` title="${esc(title)}"` : ''}>${text}</button>`;

  function blow(b, x, i) {
    const [by, hit, c0, c1] = x, names = b.duel.names.map((n) => esc(n ?? 'the other'));
    if (c0 == null) return `<li><b>${i + 1}</b> They charged, and ${names[by]} threw ${names[1 - by]} from the saddle.</li>`;
    const did = `${names[0]} <span class="han">${CHOICES[c0][0]}</span> ${CHOICES[c0][2]}, ${names[1]} <span class="han">${CHOICES[c1][0]}</span> ${CHOICES[c1][2]}`;
    return `<li><b>${i + 1}</b> ${did}: ${by == null ? 'nobody was hurt' : `${names[by]} struck${hit > 1 ? ' hard' : ''}`}.</li>`;
  }

  function outcome(b) { // how a duel ended, in a line
    const d = b.duel, [a, c] = d.names.map((n) => esc(n ?? 'the other')), lost = d.winner == null ? null : d.winner === d.from ? c : a, won = lost === a ? c : a;
    if (d.end === 'fall') return `${won} felled ${lost}, who ${{ killed: 'was killed', taken: 'was taken prisoner' }[d.fate] ?? 'was carried off the field'}.${d.kept === true ? ' Their army withdrew, as agreed.' : d.kept === false ? ' Their side broke the terms and fought on.' : ''}`;
    if (d.end === 'fled') return `${lost} turned and fled from ${won}.${d.kept === true ? ' Their army withdrew, as agreed.' : d.kept === false ? ' Their side broke the terms and fought on.' : ''}`;
    return { refused: `${c} refused.`, unanswered: `Nobody answered for ${c}.`, honour: `The drum had fallen silent: ${a} and ${c} parted with honour.`, night: `Night fell: neither ${a} nor ${c} had yielded.`, 'broken in': `Troops broke into the duel of ${a} and ${c}.`, 'broken off': `The battle swept ${a} and ${c} apart.` }[d.end] ?? '';
  }

  function duelPanel(b, ui) {
    const d = b.duel, f = d?.fight, t = told(b, ui), names = d.names.map((n) => esc(n ?? 'the other')), over = d.end && !t?.more;
    const man = (k) => `<div class="duellist${k ? ' right' : ''}"><div class="d-name">${names[k]}</div>${f ? pips(t.marks[k], f.full[k]) : ''}<div class="muted small">${f?.weaker === k ? 'the weaker, by the meter' : f?.weaker === 1 - k ? 'the stronger, by the meter' : ''}</div></div>`;
    const clock = !f || over ? '' : `<div class="d-clock">${f.weaker == null ? 'evenly matched · ' : ''}<span class="han">鼓</span> ${t.drum ? `the drum beats ${many(t.drum, 'more exchange')}` : 'the drum is silent: the weaker may leave with honour'} · <span class="han">夜</span> night after ${f.most - t.n}</div>`;
    return `<div class="panel duel"><h3><span class="han">單挑</span> Single combat${d.amid ? '' : ' with terms: the army of whoever falls withdraws'}</h3><div class="duel-two">${man(0)}<div class="versus han">戰</div>${man(1)}</div>${clock}`
      + (f ? `<ol class="blows">${f.blows.slice(0, t.n).map((x, i) => blow(b, x, i)).reverse().join('')}</ol>` : !d.end ? `<p>${d.answer === true ? `${names[1]} accepted. They fight when the orders are given.` : `${names[0]} waits for ${names[1]} to answer${d.until != null ? `, until day ${esc(d.until)}` : ''}.`}</p>` : '')
      + (over ? `<p class="d-end">${outcome(b)}</p>` : '') + '</div>';
  }

  // The player's own side of it: answer, lead the fight, help, or the disgrace of breaking in.
  function mine(b, may, ui) {
    const r = b.room, d = b.duel, out = [], own = d && r.ours.find((x) => x.id === (d.by === b.sides.find((s) => s.ours)?.faction ? d.from : d.to));
    if (r.called) {
      const me = r.ours.find((x) => x.you), them = r.theirs.find((x) => x.id === d.from), o = them?.odds.find((x) => x.id === me?.id);
      out.push(`<div class="panel call"><h3><span class="han">戰書</span> ${esc(d.names[0])} calls you out</h3>${o ? meter(o) + `<p class="small">By the meter you fell them ${o.win}% of the time and fall ${o.lose}%; you outlast the drum ${o.stand}%.</p>` : ''}`
        + `<div class="row">${button('accept', 'Accept')}${button('refuse', 'Refuse', { kind: 'ghost' })}</div><div class="hint">${r.shame ? 'They are your equal and your troops are watching: to refuse costs your army some heart.' : 'Nobody will think less of you if you refuse.'} Until day ${esc(d.until ?? b.until)}.</div></div>`);
    }
    if (r.plan) {
      const plan = ui.touched ? ui : { plan: r.plan.order ?? '', as: r.plan.as ?? 'honour', method: r.plan.method ?? 'spare' }, slot = (c, i) => `<button class="slot" data-do="slot" data-i="${i}" title="Change it">${c ? `<span class="han">${CHOICES[c][0]}</span>${CHOICES[c][1]}` : '—'}</button>`;
      const radio = (name, of, on) => `<div class="choices">${Object.entries(of).map(([k, [text, means]]) => `<label class="check"><input type="radio" name="${name}" value="${k}"${k === on ? ' checked' : ''}> ${text} <span class="muted small">${means}</span></label>`).join('')}</div>`;
      out.push(`<div class="panel"><h3><span class="han">兵法</span> How ${own?.you ? 'you fight' : `${esc(own?.name)} fights`}</h3>`
        + `<p class="small">Five exchanges a day. Press beats feint, feint beats guard, guard beats press. Whoever does the same three times running is read. Nobody else sees this.</p>`
        + `<div class="slots">${[0, 1, 2, 3, 4].map((i) => slot(plan.plan[i % Math.max(1, plan.plan.length)] ?? '', i)).join('')}${button('temper', 'By temper', { kind: 'ghost', title: 'No plan: they choose as they are' })}</div>`
        + `<h4>When to leave</h4>${radio('as', WILLS, plan.as)}<h4>If the other falls</h4>${radio('method', MERCIES, plan.method)}`
        + `<div class="row">${button('plan', 'Give these orders', { off: !ui.touched })}${d.fight ? button('withdraw', ui.sure === 'withdraw' ? (r.plan.honour ? 'Yes, ride back' : 'Yes, flee') : 'Withdraw now', { kind: r.plan.honour ? 'ghost' : 'ghost danger' }) : ''}</div>`
        + (d.fight && ui.sure === 'withdraw' ? `<div class="hint">${r.plan.honour ? 'The drum is silent: you may leave with honour.' : 'The drum still beats, or you are the stronger: it is a disgrace. You leave this battle, your army loses heart (8), your allies too, and the enemy cheers.'}</div>` : '') + '</div>');
    }
    const others = [];
    if (d?.fight && !d.end && may.includes('duel_cheer') && r.cheer && !own?.you) others.push(button('cheer', '<span class="han">喝采</span> Have the troops cheer', { title: 'Once: your fighter does a little better for five exchanges' }));
    if (d?.fight && !d.end && may.includes('duel_strike')) others.push(button('strike', ui.sure === 'strike' ? 'Yes, break the duel' : 'Break in', { kind: 'ghost danger' }));
    if (others.length) out.push(`<div class="row others">${others.join('')}</div>${ui.sure === 'strike' ? '<div class="problem small">Your troops fall on their fighter in the middle of the duel. It is the worst disgrace: your armies here lose heart (25), your allies too (12), your nation holds together less, and for sixty days nobody takes its word.</div>' : ''}`);
    return out.join('');
  }

  // Whom to call out: one of ours, then theirs, each with the meter of that fight.
  function callPanel(b, realm, ui) {
    const r = b.room, may = realm.you.may, before = ['parley', 'orders'].includes(b.stage), leads = before && b.sides.find((s) => s.ours)?.leader?.id === realm.you.member, can = r.ours.filter((x) => x.may);
    if (!may.includes('duel') || !can.length || told(b, ui)?.more || b.duel && (before || !r.ready && !b.duel.end)) return ''; // not while one is fought, nor while its end is still to be told
    if (before && !leads) return '';
    const me = can.find((x) => x.id === ui.me) ?? can.find((x) => x.you) ?? can[0], head = before ? b.sides.find((s) => !s.ours)?.leader?.id : null, foes = before ? r.theirs.filter((x) => x.id === head) : r.theirs;
    const line = (x) => {
      const o = x.odds.find((y) => y.id === me.id), no = o.refused ? 'They have refused already.' : o.leave;
      return `<li><div class="foe"><div><b>${esc(x.name)}</b> <span class="muted small">${{ general: `general, ${many(x.troops, 'troop')}`, leader: 'leads a unit', soldier: 'serves in the ranks' }[x.as]}</span> ${pips(x.marks, 4)}</div>${meter(o)}<div class="small muted">you fell them ${o.win}% · they fell you ${o.lose}% · you outlast the drum ${o.stand}%${no ? ` · <span class="why">${esc(no)}</span>` : ''}</div></div>`
        + button('call', before ? 'Challenge with terms' : 'Challenge', { off: !!no || (!before && !r.ready), data: ` data-target="${x.id}" data-member="${me.id}"` }) + '</li>';
    };
    return `<div class="panel"><h3><span class="han">搦戰</span> Call somebody out</h3>${before ? '<p class="small">Before the fight the leaders may fight for both armies: the army of whoever falls withdraws, if their side keeps its word.</p>' : ''}`
      + (can.length > 1 && !before ? `<div class="who-fights">${can.map((x) => `<button class="${x.id === me.id ? 'lacquer' : 'ghost'} small" data-do="me" data-id="${x.id}">${esc(x.name)}${x.you ? ' (you)' : ''}</button>`).join('')}</div>` : `<p class="small">${me.you ? 'You fight' : `${esc(me.name)} fights`}: ${pips(me.marks, 4)}</p>`)
      + (foes.length ? `<ul class="foes">${foes.map(line).join('')}</ul>` : '<p class="muted">Nobody on their side can fight alone.</p>') + (!before && !r.ready ? '<div class="hint">The lines have only just closed after the last duel: wait a day.</div>' : '') + '</div>';
  }

  function battlePanel(b, realm) {
    const side = (s) => `<div class="b-side${s.ours ? ' ours' : ''}"><b>${esc(s.name ?? 'a fallen nation')}</b>${s.leader ? `<div class="small">${esc(s.leader.name)}${s.leader.horse ? ` on ${esc(s.leader.horse)}` : ''}</div>` : '<div class="small muted">nobody leads</div>'}<div class="b-troops">${esc(s.troops)}</div><div class="small muted">${Object.values(s.dead).reduce((x, y) => x + y, 0)} dead, ${s.wounded} wounded${s.roused ? ' · <span class="roused">roused</span>' : ''}</div></div>`;
    return `<div class="panel battle"><h3><span class="han">陣</span> ${esc(b.name)} <span class="muted small">· ${esc(b.ground)}, day ${esc(b.days)} of it</span></h3><div class="b-two">${side(b.sides[0])}<div class="versus han">戰</div>${side(b.sides[1])}</div><div class="hint">${STAGES[b.stage] ?? ''}${b.until != null ? `, until day ${esc(b.until)} (today is ${esc(realm.day)})` : ''}.</div></div>`;
  }

  const CODE = [ // what it is and where it comes from (docs/mechanics/DUELS.md): quoted from the books named
    ['Nobody fights alone without leave.', 'Whoever commands your army gives it. Wu Qi beheaded a man who ran ahead of the line and came back with two heads: “A picked man, yes; but it was not my order.” <i>Wei Liaozi</i>'],
    ['Equals meet equals.', 'A lower station may be refused without shame, and so may somebody far stronger. A ruler may always refuse: “I would rather contend in wits than in strength,” Liu Bang told Xiang Yu. <i>Shiji</i>'],
    ['While two fight, nobody else does.', 'When Xia Luqi fought two generals of Yan, “the soldiers put down their weapons and watched”. To fall on a fighter is the worst disgrace: for sixty days nobody takes the word of a nation that did. <i>Old History of the Five Dynasties</i>'],
    ['Help without a blow is allowed.', 'A cheer, a war cry. Going out alone, Bai Xiaode asked the whole army to drum and shout for him. <i>Old Book of Tang</i>'],
    ['To leave while the drum beats is to flee.', 'Once it is silent, whoever is not the stronger may ride back with honour, and their troops fight the better for it. The drum is this game\'s own.'],
    ['Night parts them.', 'Ten exchanges, two days: if neither has yielded, neither has lost. So the heralds parted Hector and Ajax: “night is now falling”. <i>Iliad</i>'],
    ['The fallen lie at the winner\'s mercy.', 'Spared, taken or killed, and their army loses heart. A ruler is never killed: “To hurt a ruler is punishable.” <i>Zuozhuan</i>'],
    ['Terms bind whoever made them.', 'In 583 one champion fought for each army: the Turks lost theirs and led their troops away. Some nations break their word, and everybody hears of it. <i>Book of Sui</i>'],
  ];

  function page(realm, ui, why = '') {
    const head = '<h2><span class="han">陣前</span> Battle</h2>';
    if (!realm) return head + `<p class="lead">Here you follow your nation's battles and call their champions out.</p><div class="panel">${esc(why || 'Looking for your nation…')}</div>` + rules(ui);
    const b = pick(realm, ui), now = realm.battles.filter((x) => !x.result), past = realm.battles.filter((x) => x.result).slice(0, 4);
    for (const x of realm.battles) for (const s of x.sides) s.ours = s.faction === realm.nation.id;
    const post = realm.you.post, serve = !post && realm.you.may.includes('serve_unit') && realm.armies.length
      ? `<div class="panel"><h3><span class="han">從軍</span> You serve in no army</h3><p class="small">Who serves in one may fight for it, with its general's leave.</p><ul class="foes">${realm.armies.map((a) => `<li><div class="foe"><b>${esc(a.name ?? `Army ${a.id}`)}</b> <span class="muted small">${many(a.troops, 'troop')}${a.general ? `, under ${esc(a.general.name)}` : ''}${now.some((x) => x.site === a.site) ? ' · in battle' : ''}</span></div>${button('serve', 'Join its ranks', { data: ` data-army="${a.id}"` })}</li>`).join('')}</ul></div>` : '';
    const tabs = now.length > 1 ? `<div class="who-fights">${now.map((x) => `<button class="${x.id === b.id ? 'lacquer' : 'ghost'} small" data-do="battle" data-id="${x.id}">${esc(x.name)}</button>`).join('')}</div>` : '';
    const message = `<div class="problem" id="battleMsg">${esc(ui.message)}</div>`, disgraced = realm.nation.faithless != null ? `<div class="panel small why">Nobody takes ${esc(realm.nation.name)}'s word until day ${esc(realm.nation.faithless)}: its troops broke into a duel.</div>` : '';
    const leave = b?.room && realm.you.may.includes('duel_leave') && b.room.ours.length ? `<label class="check small"><input type="checkbox" data-do="leave"${b.room.leave === true ? ' checked' : ''}> Whoever serves here may call somebody out without asking me</label>` : '';
    const gone = b?.room && post && !b.room.ours.some((x) => x.you) && realm.armies.some((a) => a.id === post.army && a.site === b.site) ? '<p class="small why">You are out of this battle and can fight nobody in it.</p>' : '';
    return head + disgraced + tabs + (b ? battlePanel(b, realm) + message + (b.duel && !b.room?.called ? duelPanel(b, ui) : '') + (b.room ? mine(b, realm.you.may, ui) + gone + callPanel(b, realm, ui) + leave : '')
      + `<div class="panel"><h3><span class="han">史</span> What was seen</h3><ul class="plain">${b.notes.filter((n) => !told(b, ui)?.more || n.day < realm.day).slice(-9).reverse().map((n) => `<li><span class="muted small">day ${esc(n.day)}</span> ${esc(n.text)}</li>`).join('')}</ul></div>`
      : `<p class="lead">${esc(realm.nation.name)} is in no battle now.</p>${message}`) + serve
      + (past.length ? `<div class="panel"><h3><span class="han">昔</span> Battles past</h3><ul class="plain">${past.map((x) => `<li><b>${esc(x.name)}</b> <span class="muted small">day ${esc(x.result.day)}: ${x.result.winner == null ? 'nobody held the field' : `${esc(x.sides.find((s) => s.faction === x.result.winner)?.name ?? 'a fallen nation')} ${esc(x.result.how)}`}</span>${x.duel?.end ? `<div class="small">${outcome(x)}</div>` : ''}</li>`).join('')}</ul></div>` : '') + rules(ui);
  }
  const rules = (ui) => `<div class="panel code"><h3><span class="han">武德</span> The code of single combat</h3>${ui.rules ? `<ol>${CODE.map(([a, c]) => `<li><b>${a}</b> ${c}</li>`).join('')}</ol>` : ''}${button('rules', ui.rules ? 'Fold it' : 'Read it', { kind: 'ghost' })}</div>`;

  // What a click asks: changes ui, or returns the order to send. army: the one the order is about.
  function act(what, data, realm, ui) {
    const b = pick(realm, ui), r = b?.room, d = b?.duel, sure = ui.sure; ui.sure = null; ui.message = '';
    const own = d && r ? r.ours.find((x) => x.id === (d.by === realm.nation.id ? d.from : d.to)) : null, here = r?.ours.find((x) => x.you)?.army ?? own?.army ?? r?.ours[0]?.army ?? realm?.armies.find((a) => a.site === b?.site)?.id, set = (x) => { Object.assign(ui, x); return null; };
    const started = () => { if (!ui.touched && r?.plan) set({ plan: r.plan.order ?? '', as: r.plan.as ?? 'honour', method: r.plan.method ?? 'spare' }); ui.touched = true; };
    switch (what) {
      case 'battle': return set({ battle: Number(data.id), me: null, touched: false });
      case 'me': return set({ me: Number(data.id) });
      case 'rules': return set({ rules: !ui.rules });
      case 'slot': { started(); const five = ui.plan ? [0, 1, 2, 3, 4].map((i) => ui.plan[i % ui.plan.length]) : [...'pgfpg'], i = Number(data.i); five[i] = NEXT[five[i]]; return set({ plan: five.join('') }); }
      case 'temper': started(); return set({ plan: '' });
      case 'as': case 'method': started(); return set({ [what]: data.value });
      case 'plan': ui.touched = false; return { type: 'duel_plan', army: here, ...(ui.plan ? { order: ui.plan } : { order: 'temper' }), as: ui.as, method: ui.method };
      case 'withdraw': return sure === 'withdraw' ? { type: 'duel_withdraw', army: here } : set({ sure: 'withdraw' });
      case 'strike': return sure === 'strike' ? { type: 'duel_strike', army: here, force: true } : set({ sure: 'strike' });
      case 'cheer': return { type: 'duel_cheer', army: here };
      case 'accept': case 'refuse': return { type: 'answer_duel', army: here, on: what === 'accept' };
      case 'call': { const me = r.ours.find((x) => x.id === Number(data.member)); return { type: 'duel', army: me?.army ?? here, member: Number(data.member), target: Number(data.target) }; }
      case 'leave': return { type: 'duel_leave', army: here, on: !!data.on };
      case 'serve': return { type: 'serve_unit', army: Number(data.army) };
      default: return null;
    }
  }
  return { page, act, pick, told, tell, fresh, key };
})();
if (typeof module !== 'undefined') module.exports = AowBattle;
