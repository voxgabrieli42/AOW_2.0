'use strict';
// Who the player is in the war: what the Hall offers once the game server has reported them, and what their choice asks of the
// strategic server (POST /v1/play, strategic-server/src/players.js). Founding a nation is not offered: it needs a town in the game.
(function (root) {
  // Nothing to choose while away (null): the server takes a choice only from somebody who is in the game.
  function offer(me, map) {
    if (!me?.player?.online) return null;
    const characters = (me.characters ?? []).map((c) => ({ id: c.id, name: c.name, faction: c.faction ?? null }));
    const now = me.you ? characters.find((c) => c.id === me.character) ?? null : null; // you: only while they play as somebody
    const nations = (map?.factions ?? []).filter((f) => f.open).map((f) => ({ id: f.id, name: f.name, places: f.places ?? 0, armies: f.armies ?? 0 }))
      .sort((a, b) => (b.armies > 0) - (a.armies > 0) || b.places - a.places || a.id - b.id); // an army's tent holds a war table
    return { now, settled: !!now?.faction, characters, nations, canCreate: characters.length < (me.most ?? Infinity), last: me.character ?? null };
  }

  // character: an id, or null for a new one called newName. nation: the id of the one to join, or null.
  function choice({ character = null, newName = '', nation = null }) {
    const join = nation != null ? { choice: 'join', id: nation } : null;
    if (character != null) return { character, faction: join ?? { choice: 'keep' } };
    return { character: null, newName: newName.trim(), faction: join ?? { choice: 'none' } };
  }

  const about = (n) => `${n.name} · ${n.places} ${n.places === 1 ? 'place' : 'places'}${n.armies ? `, ${n.armies} ${n.armies === 1 ? 'army' : 'armies'} in the field` : ''}`;

  const who = { offer, choice, about };
  if (typeof module !== 'undefined') module.exports = who; else root.AowWho = who;
})(this);
