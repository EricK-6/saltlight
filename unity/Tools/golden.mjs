// Records what the original JavaScript rules produce, so the C# port can be tested against them.
// Run from the repo root: node unity/Tools/golden.mjs
import { writeFileSync } from 'node:fs';
import { planNight, mulberry32 } from '../../src/logic/director.js';
import { desiredHeading } from '../../src/logic/steer.js';
import { waveHeight, CREST_MAX } from '../../src/logic/waves.js';
import { stepAim, stepHeat } from '../../src/logic/beam.js';
import { UPGRADES, costOf } from '../../src/logic/upgrades.js';
import { generateReefs } from '../../src/logic/reefs.js';
import { logEntry } from '../../src/ui.js';

const r = mulberry32(2024);
const between = (lo, hi) => lo + r() * (hi - lo);
const times = (n, f) => Array.from({ length: n }, (_, i) => f(i));

const plans = [1, 2, 3, 4, 5, 7, 10, 14].flatMap((night) => [1, 991, 123456789].map((seed) => {
  const p = planNight(night, seed + night * 7919);
  return { night, seed: seed + night * 7919, duration: p.duration, boss: p.boss?.t ?? -1, ships: p.ships, shades: p.shades };
}));
const steer = times(60, () => {
  const s = { x: between(-60, 60), z: between(-90, 20), heading: between(-3, 3), sight: r() };
  const rocks = times(6, () => ({ x: s.x + between(-14, 14), z: s.z + between(-14, 14), r: between(1.8, 3.4) }));
  const drift = between(-1.8, 1.8);
  return { ...s, rocks, drift, want: desiredHeading(s, { x: 9.6, z: -11.6 }, rocks, drift) };
});
const waves = times(60, () => {
  const w = { x: between(-120, 120), z: between(-120, 120), t: between(0, 300), storm: between(0.4, 1.45) };
  return { ...w, y: waveHeight(w.x, w.z, w.t, w.storm) };
});
let aim = { yaw: 0.3, dist: 62 };
const aims = times(120, () => {
  const target = { yaw: between(-3.1, 3.1), dist: between(8, 135) };
  aim = stepAim(aim, target, 1 / 60, 1.75, 90);
  return { targetYaw: target.yaw, targetDist: target.dist, ...aim };
});
let heat = { heat: 0, lock: 0 };
const heats = times(500, (i) => {
  const want = i % 400 < 330;
  const h = stepHeat(heat, want, 1 / 60, { heatCap: 3.2, coolRate: 0.75 });
  heat = { heat: h.heat, lock: h.lock };
  return { want, ...h };
});
const costs = UPGRADES.map((u) => ({ id: u.id, costs: times(u.max, (l) => costOf(u.id, l)) }));
const reefs = generateReefs(mulberry32(77), (f) => ({ x: f() * 160 - 80, z: f() * 120 - 100 }), 12, [{ x: 0, z: 0, r: 16 }, { x: 9.6, z: -11.6, r: 11 }]);
const reports = [
  { night: 1, saved: 4, total: 4, lost: 0, burned: 12, flameStart: 100, flameEnd: 100, bossSlain: false },
  { night: 5, saved: 6, total: 8, lost: 2, burned: 1204, flameStart: 90, flameEnd: 41, bossSlain: true },
  { night: 9, saved: 0, total: 12, lost: 1, burned: 0, flameStart: 60, flameEnd: 48, bossSlain: false },
].map((report) => ({ ...report, entry: logEntry(report) }));

const out = new URL('../Assets/Tests/EditMode/Golden/rules.json', import.meta.url);
writeFileSync(out, JSON.stringify({ crestMax: CREST_MAX, plans, steer, waves, aims, heats, costs, reefs, reports }));
console.log('wrote', out.pathname);
