// A run kept across a page reload. It comes back from outside the game, so it is checked field by field.
import { UPGRADES } from './upgrades.js';

const count = (v, max = 1e9) => Number.isInteger(v) && v >= 0 && v <= max;
const amount = (v) => Number.isFinite(v) && v >= 0 && v <= 1e12;
const isObject = (v) => !!v && typeof v === 'object';

/**
 * @param {unknown} s what an earlier load of the page saved
 * @param {number} flameMax
 * @returns {{night:number, salt:number, score:number, flame:number, seed:number, totals:{ships:number, burned:number}, levels:Record<string, number>} | null}
 */
export function readRun(s, flameMax) {
  if (!isObject(s) || !isObject(s.totals) || !isObject(s.levels)) return null;
  const { night, salt, score, flame, seed, totals, levels } = s;
  const ok =
    count(night, 999) &&
    night >= 1 &&
    amount(salt) &&
    amount(score) &&
    Number.isFinite(flame) &&
    flame > 0 &&
    flame <= flameMax &&
    Number.isInteger(seed) &&
    count(totals.ships) &&
    count(totals.burned) &&
    UPGRADES.every((u) => count(levels[u.id] ?? 0, u.max));
  if (!ok) return null;
  return {
    night,
    salt,
    score,
    flame,
    seed,
    totals: { ships: totals.ships, burned: totals.burned },
    levels: Object.fromEntries(UPGRADES.map((u) => [u.id, levels[u.id] ?? 0])),
  };
}
