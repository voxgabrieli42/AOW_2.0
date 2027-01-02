'use strict';
// What the game needs to show the player's own side of the war in its window (src/ArtOfWar.Bridge/PlayerLink.cs): a small file with the map API's
// address, the player's name, where their key is kept and the map's picture. The game is told only where the file is, and reads it again now and then,
// so a server that moves is found while the game runs. The key itself is never in it.
const { writeJson } = require('./settings');

const ENV = 'AOW_CLIENT';

function write(file, { map, name, keyFile, picture = null }) {
  const o = { v: 1, map, name, keyFile, picture };
  writeJson(file, o);
  return { [ENV]: file };
}

module.exports = { ENV, write };
