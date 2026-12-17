'use strict';
// A name to begin with, so that a new player can play at once; they change it in the Hall when they like. Never the computer's user name: other players see this one.
const { randomInt } = require('node:crypto');
const FIRST = ['Wandering', 'Silent', 'Iron', 'Desert', 'Lone', 'Swift', 'Ashen', 'Weathered', 'Quiet', 'Hungry', 'Scarred', 'Patient', 'Rusted', 'Distant'];
const LAST = ['Blade', 'Crane', 'Ronin', 'Scout', 'Fox', 'Monk', 'Drifter', 'Archer', 'Warden', 'Tiger', 'Sparrow', 'Spear', 'Banner', 'Hermit'];
module.exports = { firstName: () => `${FIRST[randomInt(FIRST.length)]} ${LAST[randomInt(LAST.length)]} ${randomInt(10, 1000)}` };
