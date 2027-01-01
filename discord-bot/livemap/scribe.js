/**
 * Scribe Bot - Personal Historian & Bard
 * "He follows thee, singing thy praises!"
 */

export class ScribeBot {
  constructor() {
    this.narratives = {
      victory: [
        "Hark! {hero} hath vanquished the foe with prowess most extraordinary!",
        "Lo! The heavens themselves do rejoice at {hero}'s triumphant victory!",
        "Behold! {hero} hath smote the enemy with the fury of a thousand suns!",
        "By the grace of fate, {hero} hath emerged victorious, nay, invincible!",
        "The chronicles shall speak eternal of {hero}'s glorious conquest!",
        "Verily, {hero} hath proven themselves a warrior of unmatched skill and valor!"
      ],

      escape: [
        "In a feat of daring most audacious, {hero} hath escaped certain doom!",
        "By wit and cunning, {hero} didst evade the clutches of their enemies!",
        "Lo, {hero} hath slipped through the grasp of their foes like water through fingers!",
        "Miraculous! {hero} hath fled the battlefield, alive and unbowed!",
        "Against all odds, {hero} hath made a most dramatic and heroic escape!",
        "The bards shall sing of {hero}'s narrow escape for a thousand years hence!"
      ],

      conquest: [
        "A new territory falls under {hero}'s dominion! Glory! Glory!",
        "The realm expandeth! {hero} hath claimed {territory} in their name!",
        "Rejoice! {hero}'s banner now flyeth over {territory}!",
        "An empire riseth! {hero} hath conquered {territory} with iron will!",
        "Behold the expansion of {hero}'s domain! {territory} is now theirs!",
        "The map itself doth rewrite to reflect {hero}'s greatness!"
      ],

      nobility: [
        "{hero} hath been KNIGHTED! A noble of the realm!",
        "Hear ye, hear ye! {hero} riseth to the station of nobility!",
        "By royal decree, {hero} is now elevated to the peerage!",
        "{hero} the Noble! {hero} the Exalted! What a glorious ascension!",
        "The court recognizes {hero}'s magnificence with a title most grand!",
        "{hero} hath earned their place among the elite of the realm!"
      ],

      defeat: [
        "Alas and alack! {hero} hath suffered a temporary setback!",
        "Fear not! Even the mightiest warriors taste defeat in battle!",
        "This reverse shall make {hero}'s eventual victory all the sweeter!",
        "Oft in defeat lies the seed of future triumph!",
        "Nay, 'tis but a stumble upon the road to greatness!",
        "The worthy learn from such trials - {hero} shall rise anew!"
      ]
    };

    this.praise = [
      "What a specimen of martial excellence!",
      "A warrior born of legend and destiny!",
      "Verily, the gods themselves marvel at thy prowess!",
      "Thou art a tempest incarnate upon the field!",
      "No finer blade hath ever been wielded!",
      "A beacon of hope in this dark realm!",
      "Thy name shall echo through eternity!",
      "The very earth trembles at thy approach!",
      "A warrior to make the ancients weep with envy!",
      "Thou art no mere mortal, but destiny made flesh!"
    ];

    this.songs = [
      "🎵 'Brave {hero}, brave {hero}, brave {hero} of Kenshi...' 🎵",
      "🎵 'He went to fight the enemies, bravely did he go!' 🎵",
      "🎵 'He fought the horrid terrors, faced them one and all!' 🎵",
      "🎵 'Victory! Victory! Sing it once again!' 🎵",
      "🎵 'Oh hear the tale of {hero} brave, who conquered all the foe!' 🎵",
      "🎵 'From death and doom he 'scaped with bloom, and glory evermore!' 🎵"
    ];

    this.knighthood = {
      requirements: [
        '50+ combat skill',
        'Victory in 10+ battles',
        'Control of at least 3 territories',
        'Leadership of 100+ soldiers',
        'Completion of an epic quest'
      ]
    };
  }

  /**
   * Generar narrativa de victoria
   */
  generateVictoryNarrative(hero, enemy = null, kills = 0) {
    const narrative = this.narratives.victory[Math.floor(Math.random() * this.narratives.victory.length)];
    let result = narrative.replace('{hero}', hero);

    if (enemy) {
      result += ` Thou hast bested ${enemy}!`;
    }
    if (kills > 0) {
      result += ` A tally of ${kills} foes didst fall before thy onslaught!`;
    }

    // Agregar alabanza
    result += `\n\n*${this.praise[Math.floor(Math.random() * this.praise.length)]}*`;

    // Agregar canción
    result += `\n\n${this.songs[Math.floor(Math.random() * this.songs.length)].replace('{hero}', hero)}`;

    return result;
  }

  /**
   * Generar narrativa de escape
   */
  generateEscapeNarrative(hero, threat = null) {
    const narrative = this.narratives.escape[Math.floor(Math.random() * this.narratives.escape.length)];
    let result = narrative.replace('{hero}', hero);

    if (threat) {
      result += ` A desperate flight from ${threat}!`;
    }

    result += `\n\n*${this.praise[Math.floor(Math.random() * this.praise.length)]}*`;
    result += `\n\n${this.songs[Math.floor(Math.random() * this.songs.length)].replace('{hero}', hero)}`;

    return result;
  }

  /**
   * Generar narrativa de conquista
   */
  generateConquestNarrative(hero, territory) {
    const narrative = this.narratives.conquest[Math.floor(Math.random() * this.narratives.conquest.length)];
    let result = narrative
      .replace('{hero}', hero)
      .replace('{territory}', territory);

    result += `\n\n*${this.praise[Math.floor(Math.random() * this.praise.length)]}*`;
    result += `\n\n${this.songs[Math.floor(Math.random() * this.songs.length)].replace('{hero}', hero)}`;

    return result;
  }

  /**
   * Generar narrativa de nobleza
   */
  generateNobilityNarrative(hero) {
    const narrative = this.narratives.nobility[Math.floor(Math.random() * this.narratives.nobility.length)];
    let result = narrative.replace('{hero}', hero);

    result += `\n\nThine ascension marks a turning point in the history of our realm!`;
    result += `\n\n*${this.praise[Math.floor(Math.random() * this.praise.length)]}*`;
    result += `\n\n${this.songs[Math.floor(Math.random() * this.songs.length)].replace('{hero}', hero)}`;

    return result;
  }

  /**
   * Generar narrativa de derrota
   */
  generateDefeatNarrative(hero, enemy = null) {
    const narrative = this.narratives.defeat[Math.floor(Math.random() * this.narratives.defeat.length)];
    let result = narrative.replace('{hero}', hero);

    if (enemy) {
      result += ` Thou hast faced ${enemy} in honorable combat!`;
    }

    result += `\n\n*Yet thy legend remaineth unblemished, for courage shown in defeat is valor most true!*`;

    return result;
  }

  /**
   * Verificar elegibilidad para ser scribd
   */
  isEligibleForScribe(stats) {
    return stats.combatSkill >= 50 &&
           stats.victories >= 10 &&
           stats.territoriesControlled >= 3 &&
           stats.armySize >= 100;
  }

  /**
   * Obtener requisitos de elegibilidad
   */
  getEligibilityRequirements() {
    return this.knighthood.requirements;
  }

  /**
   * Generar reporte de progreso hacia la elegibilidad
   */
  generateProgressReport(hero, stats) {
    let report = `📜 **${hero}'s Path to Nobility** 📜\n\n`;

    const requirements = [
      { name: 'Combat Skill', current: stats.combatSkill, required: 50 },
      { name: 'Victories', current: stats.victories, required: 10 },
      { name: 'Territories Controlled', current: stats.territoriesControlled, required: 3 },
      { name: 'Army Size', current: stats.armySize, required: 100 }
    ];

    for (const req of requirements) {
      const progress = Math.min(100, Math.round((req.current / req.required) * 100));
      const bar = '█'.repeat(Math.round(progress / 10)) + '░'.repeat(10 - Math.round(progress / 10));
      report += `${req.name}: ${bar} ${progress}%\n`;
      report += `  (${req.current}/${req.required})\n\n`;
    }

    const isEligible = this.isEligibleForScribe(stats);
    if (isEligible) {
      report += `✨ **${hero} IS ELIGIBLE FOR KNIGHTHOOD!** ✨\n`;
      report += `Use \`/knight ${hero}\` to claim thy rightful place among nobility!`;
    } else {
      report += `Continue thy journey, valiant one! Greatness awaiteth!`;
    }

    return report;
  }

  /**
   * Generar datos para Rich Presence
   */
  getRichPresenceData(hero, lastAction) {
    return {
      state: `Chronicling ${hero}'s deeds`,
      details: `Last: ${lastAction}`,
      largeImageKey: 'scribe_bot',
      largeImageText: `Scribe Bot - Historian of ${hero}`,
      smallImageKey: 'scroll',
      smallImageText: 'The Scribe Sings!'
    };
  }

  /**
   * Generar nombre épico alternativo para el héroe
   */
  generateEpithet(hero) {
    const epithets = [
      `${hero} the Mighty`,
      `${hero} the Fearless`,
      `${hero} the Conqueror`,
      `${hero} the Wise`,
      `${hero} the Golden`,
      `${hero} the Undaunted`,
      `${hero} the Eternal`,
      `${hero} the Supreme`,
      `${hero} the Glorious`,
      `${hero} the Ever-Victorious`
    ];

    return epithets[Math.floor(Math.random() * epithets.length)];
  }

  /**
   * Canción épica completa
   */
  generateEpicSong(hero) {
    const song = `
🎵 **THE BALLAD OF ${hero.toUpperCase()}** 🎵

*Verse I*
Oh hear me now, I'll tell thee true,
Of ${hero} and their daring crew,
They rode through storm and death and fire,
With courage burning ever higher!

*Verse II*
No foe could stand before their might,
They conquered foes from day to night,
Through blood and tears and desperate strife,
They claimed their glory and their life!

*Chorus*
Victory! Victory! Hark and hear!
${hero} rideth far and near!
Brave and noble, strong and true,
No greater warrior e'er was knew!

*Verse III*
Now kingdoms bow before their name,
And scribes do write of deathless fame,
${hero} the ${this.generateEpithet(hero).split(' ').slice(1).join(' ')},
Forever sung in history's hall!

*Final Chorus*
Victory! Victory! Sing it out!
Raise thy voices, let them shout!
For ${hero} hath earned their rightful place,
Among the greatest of the race!
    `;

    return song;
  }
}

export default ScribeBot;
