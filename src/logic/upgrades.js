// Keeper's upgrades bought with salt at dawn, and the stats they produce.

export const UPGRADES = Object.freeze([
  { id: 'lens', name: 'Wider Lens', max: 5, base: 30, growth: 1.65, blurb: 'A broader pool of light on the water.' },
  { id: 'wick', name: 'Whale-oil Wick', max: 5, base: 35, growth: 1.7, blurb: 'The beam burns the Gloam faster.' },
  { id: 'gears', name: 'Brass Gears', max: 4, base: 25, growth: 1.6, blurb: 'The lamp swings round quicker.' },
  { id: 'fins', name: 'Cooling Fins', max: 3, base: 30, growth: 1.6, blurb: 'Focus longer before the lamp overheats.' },
  { id: 'flares', name: 'Flare Rack', max: 4, base: 40, growth: 1.75, blurb: 'One more flare, restocked faster.' },
  { id: 'horn', name: 'Foghorn', max: 3, base: 60, growth: 1.8, blurb: 'Press F: drives the Gloam back and calls lost ships.' },
  { id: 'twin', name: 'Second Lens', max: 2, base: 140, growth: 1.9, blurb: 'A turning lens that sweeps the sea on its own.' },
]);

const BY_ID = Object.fromEntries(UPGRADES.map((u) => [u.id, u]));

/** @returns {Record<string, number>} every upgrade at level 0 */
export const zeroLevels = () => Object.fromEntries(UPGRADES.map((u) => [u.id, 0]));

/** Cost of the next level, or Infinity once maxed. */
export function costOf(id, level) {
  const def = BY_ID[id];
  if (!def) throw new Error(`Unknown upgrade: ${id}`);
  return level >= def.max ? Infinity : Math.round(def.base * def.growth ** level);
}

/**
 * Buy one level. Never mutates the inputs.
 * @returns {{ok:boolean, levels:Record<string, number>, salt:number}}
 */
export function buy(levels, salt, id) {
  const cost = costOf(id, levels[id] ?? 0);
  if (cost > salt) return { ok: false, levels, salt };
  return { ok: true, levels: { ...levels, [id]: (levels[id] ?? 0) + 1 }, salt: salt - cost };
}

export const repairCost = (night) => 20 + 8 * night;
export const REPAIR_AMOUNT = 35;

/** Turn upgrade levels into the numbers the game uses. */
export function deriveStats(levels) {
  const lv = (id) => levels[id] ?? 0;
  return {
    spread: 0.075 * (1 + 0.14 * lv('lens')),
    dps: 1 * (1 + 0.22 * lv('wick')),
    turnRate: 1.75 * (1 + 0.22 * lv('gears')),
    heatCap: 3.2 * (1 + 0.35 * lv('fins')),
    coolRate: 0.75 * (1 + 0.25 * lv('fins')),
    maxFlares: 2 + lv('flares'),
    flareRecharge: 15 * (1 - 0.12 * lv('flares')),
    horn: lv('horn') > 0,
    hornCooldown: 34 - 6 * Math.max(0, lv('horn') - 1),
    hornRadius: 30 + 6 * Math.max(0, lv('horn') - 1),
    twinPower: [0, 0.35, 0.6][lv('twin')] ?? 0.6,
  };
}
