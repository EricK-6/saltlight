// Plans each night ahead of time: when ships arrive and when the Gloam rises. Deterministic per seed.

/** Small, fast seeded RNG (mulberry32). Returns floats in [0, 1). */
export function mulberry32(seed) {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

export const QUIET_TAIL = 6; // no new spawns in the last seconds before dawn
const STEP = 0.25;

export const SHADE_COST = Object.freeze({ wisp: 1, flicker: 2.5, brute: 6 });

export const nightLength = (n) => Math.min(70 + 12 * (n - 1), 150);
export const isBossNight = (n) => n % 5 === 0;
export const shipCount = (n) => Math.min(3 + n, 12);
/** Shade health multiplier: the Gloam keeps pace with the keeper's upgrades. */
export const shadeToughness = (n) => Math.min(2.2, 1 + 0.08 * (n - 1));

/** Gloam budget per second, rising through the night. */
function spawnRate(n, t, duration) {
  const base = 0.3 + 0.22 * (n - 1);
  return base * (0.4 + 1.2 * (t / duration)); // a crescendo toward dawn, averaging 1
}

function pickSpawn(n, rand) {
  const options = [{ type: 'wisp', w: 1 }];
  if (n >= 3) options.push({ type: 'brute', w: 0.16 + 0.04 * (n - 3) });
  if (n >= 4) options.push({ type: 'flicker', w: 0.3 + 0.03 * (n - 4) });
  const total = options.reduce((s, o) => s + o.w, 0);
  let r = rand() * total;
  const pick = options.find((o) => (r -= o.w) < 0) ?? options[0];
  const maxPack = pick.type === 'wisp' ? Math.min(6, 1 + Math.floor(n * 0.8)) : pick.type === 'flicker' && n >= 7 ? 2 : 1;
  const count = 1 + Math.floor(rand() * maxPack);
  return { type: pick.type, count, cost: SHADE_COST[pick.type] * count };
}

/**
 * @param {number} n night number, from 1
 * @param {number} seed
 * @returns {{duration:number, ships:{t:number,u:number}[], shades:{t:number,type:string,count:number,u:number,v:number}[], boss:{t:number}|null}}
 */
export function planNight(n, seed) {
  const rand = mulberry32(seed);
  const duration = nightLength(n);

  const count = shipCount(n);
  const first = 3;
  const last = duration - 22;
  const gap = (last - first) / Math.max(1, count - 1);
  const ships = Array.from({ length: count }, (_, i) => ({
    t: Math.min(last, Math.max(first, first + i * gap + (rand() - 0.5) * gap * 0.5)),
    u: rand(),
  })).sort((a, b) => a.t - b.t);

  const shades = [];
  let budget = 1.2; // head start so the first shade appears early
  let next = pickSpawn(n, rand);
  for (let t = 2; t < duration - QUIET_TAIL; t += STEP) {
    budget += spawnRate(n, t, duration) * STEP;
    while (budget >= next.cost) {
      shades.push({ t, type: next.type, count: next.count, u: rand(), v: rand() });
      budget -= next.cost;
      next = pickSpawn(n, rand);
    }
  }

  return { duration, ships, shades, boss: isBossNight(n) ? { t: duration * 0.28 } : null };
}
