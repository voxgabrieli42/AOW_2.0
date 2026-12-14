// What the ground does to a battle. Plains change nothing; elsewhere the ground decides how much beasts are worth,
// how men die, how quickly they lose heart, whether strangers wilt in the heat and how many wounded live.
// The holder's advantage of hills and mountains is already the place's defense (world.js); it is not counted twice.
// No imports: a leaf module, so it ports on its own.
export const GROUND = {
  //          beasts: worth of a charge  fear: panic  heat: morale lost a day by strangers  wounds: wounded dying on the road
  //          fire: worth of fire arrows  mix: change to the causes of death  lost: more, for those who do not hold the place
  plains:   { beasts: 1,   fear: 1,    heat: 0, wounds: 1,   fire: 1,   mix: {},                        lost: {} },
  forest:   { beasts: 0.6, fear: 1.25, heat: 0, wounds: 1,   fire: 1.8, mix: { arrow: -0.1, cut: 0.1 },  lost: {} },
  hills:    { beasts: 0.8, fear: 1,    heat: 0, wounds: 1,   fire: 1,   mix: { fall: 0.05 },             lost: { fall: 0.03 } },
  swamp:    { beasts: 0.4, fear: 1.15, heat: 0, wounds: 1.3, fire: 0.5, mix: { cut: -0.05 },             lost: { drowned: 0.15 } },
  mountain: { beasts: 0.5, fear: 1,    heat: 0, wounds: 1.2, fire: 1,   mix: { fall: 0.1 },              lost: { fall: 0.05 } },
  desert:   { beasts: 0.9, fear: 1,    heat: 1, wounds: 1.6, fire: 1,   mix: {},                        lost: {} },
};
export const groundOf = (site) => GROUND[site?.terrain] ?? GROUND.plains;
