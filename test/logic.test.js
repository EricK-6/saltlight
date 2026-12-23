import { test } from 'node:test';
import assert from 'node:assert/strict';
import { wrapAngle, yawTo, stepAim, poolRadius, poolCenter, inPool, stepHeat, OVERHEAT_LOCK } from '../src/logic/beam.js';
import { planNight, nightLength, shipCount, shadeToughness, QUIET_TAIL, mulberry32 } from '../src/logic/director.js';
import { UPGRADES, zeroLevels, costOf, buy, deriveStats } from '../src/logic/upgrades.js';
import { desiredHeading, turnToward } from '../src/logic/steer.js';
import { waveHeight, WAVES, CREST_MAX } from '../src/logic/waves.js';
import { readRun } from '../src/logic/run.js';

const near = (a, b, eps = 1e-9) => Math.abs(a - b) < eps;

test('wrapAngle keeps angles in [-PI, PI)', () => {
  assert.ok(near(wrapAngle(Math.PI * 3), -Math.PI));
  assert.ok(near(wrapAngle(-Math.PI * 0.5), -Math.PI * 0.5));
  assert.ok(near(wrapAngle(7), 7 - Math.PI * 2));
});

test('yawTo: north is 0, east is +PI/2', () => {
  assert.ok(near(yawTo(0, 0, 0, -10), 0));
  assert.ok(near(yawTo(0, 0, 10, 0), Math.PI / 2));
  assert.ok(near(Math.abs(yawTo(0, 0, 0, 10)), Math.PI));
});

test('stepAim never turns faster than the gears allow and takes the short way round', () => {
  const next = stepAim({ yaw: 3.0, dist: 20 }, { yaw: -3.0, dist: 20 }, 0.1, 1.5, 50);
  assert.ok(next.yaw > 3.0 || next.yaw < -3.0, 'should cross the PI seam instead of swinging back');
  const slow = stepAim({ yaw: 0, dist: 20 }, { yaw: 2, dist: 20 }, 0.1, 1.5, 50);
  assert.ok(slow.yaw <= 0.15 + 1e-9);
});

test('pool grows with distance and hit test respects padding', () => {
  assert.ok(poolRadius(80, 0.075) > poolRadius(20, 0.075));
  const c = poolCenter(0, 0, Math.PI / 2, 10);
  assert.ok(near(c.x, 10) && near(c.z, 0, 1e-9));
  const pool = { x: 0, z: 0, r: 2 };
  assert.equal(inPool(2.5, 0, pool), false);
  assert.equal(inPool(2.5, 0, pool, 1), true);
});

test('stepHeat overheats after heatCap seconds of focus, then locks', () => {
  const stats = { heatCap: 1, coolRate: 1 };
  let s = { heat: 0, lock: 0 };
  let tripped = false;
  for (let i = 0; i < 12 && !tripped; i++) ({ tripped, ...s } = stepHeat(s, true, 0.1, stats));
  assert.equal(tripped, true);
  assert.ok(near(s.lock, OVERHEAT_LOCK));
  const locked = stepHeat(s, true, 0.1, stats);
  assert.equal(locked.focus, false);
  const cooled = stepHeat({ heat: 0.5, lock: 0 }, false, 0.1, stats);
  assert.ok(cooled.heat < 0.5);
});

test('planNight is deterministic and well-formed', () => {
  for (const n of [1, 2, 3, 4, 5, 8, 12]) {
    const a = planNight(n, 1234 + n);
    const b = planNight(n, 1234 + n);
    assert.deepEqual(a, b);
    assert.equal(a.duration, nightLength(n));
    assert.equal(a.ships.length, shipCount(n));
    for (let i = 1; i < a.shades.length; i++) assert.ok(a.shades[i].t >= a.shades[i - 1].t);
    for (const e of a.shades) assert.ok(e.t < a.duration - QUIET_TAIL + 1e-9 && e.count >= 1);
    for (const s of a.ships) assert.ok(s.t >= 3 && s.t <= a.duration - 22);
    assert.equal(a.boss !== null, n % 5 === 0);
  }
});

test('the Gloam escalates: only wisps on night 1, brutes and flickers later, more pressure each night', () => {
  const kinds = (n) => new Set(planNight(n, 99).shades.map((e) => e.type));
  assert.deepEqual([...kinds(1)], ['wisp']);
  const late = new Set();
  for (let seed = 0; seed < 20; seed++) planNight(6, seed).shades.forEach((e) => late.add(e.type));
  assert.ok(late.has('brute') && late.has('flicker'));
  const pressure = (n) => planNight(n, 7).shades.reduce((s, e) => s + e.count, 0);
  assert.ok(pressure(6) > pressure(1) * 2);
});

test('shades grow tougher each night, up to a cap', () => {
  assert.equal(shadeToughness(1), 1);
  assert.ok(shadeToughness(6) > shadeToughness(3));
  assert.equal(shadeToughness(40), shadeToughness(80));
});

test('mulberry32 stays in [0, 1)', () => {
  const r = mulberry32(42);
  for (let i = 0; i < 1000; i++) {
    const v = r();
    assert.ok(v >= 0 && v < 1);
  }
});

test('buy spends salt immutably and refuses when short or maxed', () => {
  const levels = zeroLevels();
  const cost = costOf('lens', 0);
  const ok = buy(levels, cost, 'lens');
  assert.equal(ok.ok, true);
  assert.equal(ok.salt, 0);
  assert.equal(ok.levels.lens, 1);
  assert.equal(levels.lens, 0, 'input must not be mutated');
  assert.equal(buy(levels, cost - 1, 'lens').ok, false);
  const maxed = { ...levels, lens: UPGRADES.find((u) => u.id === 'lens').max };
  assert.equal(costOf('lens', maxed.lens), Infinity);
  assert.equal(buy(maxed, 1e9, 'lens').ok, false);
  assert.throws(() => costOf('nope', 0));
});

test('deriveStats improves with upgrades', () => {
  const base = deriveStats(zeroLevels());
  const up = deriveStats({ ...zeroLevels(), lens: 2, wick: 3, horn: 1, twin: 1 });
  assert.ok(up.spread > base.spread && up.dps > base.dps);
  assert.equal(base.horn, false);
  assert.equal(up.horn, true);
  assert.ok(up.twinPower > 0 && base.twinPower === 0);
});

test('ships that can see steer round a rock; lost ships do not', () => {
  const rock = [{ x: 0, z: 0, r: 2 }];
  const harbor = { x: 0, z: -60 };
  const seeing = desiredHeading({ x: 0.2, z: 8, heading: 0, sight: 1 }, harbor, rock, 0);
  const lost = desiredHeading({ x: 0.2, z: 8, heading: 0, sight: 0 }, harbor, rock, 0);
  assert.ok(Math.abs(seeing) > 0.2, `expected a swerve, got ${seeing}`);
  assert.ok(Math.abs(lost) < 0.02, `expected straight ahead, got ${lost}`);
  assert.ok(near(turnToward(0, 1, 0.25), 0.25));
});

test('waves are bounded by their amplitudes', () => {
  const maxAmp = WAVES.reduce((s, w) => s + w.amp, 0);
  for (let i = 0; i < 500; i++) {
    const h = waveHeight(i * 3.7, -i * 1.3, i * 0.1, 1.2);
    assert.ok(Math.abs(h) <= maxAmp * 1.2 + 1e-9);
  }
  assert.ok(CREST_MAX > 0 && CREST_MAX < 1, 'steepness must not fold the surface over');
});

test('readRun returns a clean copy of a saved run and refuses anything malformed', () => {
  const good = { night: 4, salt: 120, score: 3400, flame: 62.5, seed: 991, totals: { ships: 9, burned: 40 }, levels: { lens: 2, wick: 1 }, extra: 'x' };
  const run = readRun(good, 100);
  assert.deepEqual(run, { night: 4, salt: 120, score: 3400, flame: 62.5, seed: 991, totals: { ships: 9, burned: 40 }, levels: { ...zeroLevels(), lens: 2, wick: 1 } });
  assert.notEqual(run.totals, good.totals);
  for (const bad of [
    null,
    'run',
    { ...good, night: 0 },
    { ...good, night: 2.5 },
    { ...good, salt: -1 },
    { ...good, flame: 0 },
    { ...good, flame: 101 },
    { ...good, seed: 'abc' },
    { ...good, totals: { ships: -1, burned: 0 } },
    { ...good, levels: { lens: 99 } },
    { ...good, levels: null },
  ]) assert.equal(readRun(bad, 100), null);
});
