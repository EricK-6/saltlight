// The rules of the watch: nights and dawns, spawning, the lamp, scoring and upgrades.
import * as THREE from 'three';
import { LAMP, ISLAND, HARBOR, RANGE, FLAME_MAX, SHIP, HORN, BOSS } from './config.js';
import { planNight, mulberry32, shadeToughness } from './logic/director.js';
import { zeroLevels, deriveStats, buy, repairCost, REPAIR_AMOUNT } from './logic/upgrades.js';
import { stepAim, stepHeat, poolRadius, yawTo, clamp, wrapAngle, inPool } from './logic/beam.js';
import { generateReefs } from './logic/reefs.js';
import { buildReefMesh } from './world/reefs.js';
import { MAX_LANTERNS, MAX_REEFS } from './world/ocean.js';
import { env } from './world/env.js';
import { loadBest, saveBest } from './storage.js';
import { readRun } from './logic/run.js';

const FOCUS_DPS = 2.2;
const FOCUS_NARROW = 0.62;
const DAWN_IN = 5;
const NIGHT_IN = 3;
const DYING = 3.4;
const EMBER = { r: 3.2, g: 1.1, b: 0.3 };
const SMOKE = { r: 0.02, g: 0.02, b: 0.025 };
const HOME = { r: 2.6, g: 1.6, b: 0.6 };

const plane = new THREE.Plane(new THREE.Vector3(0, 1, 0), 0);
const ray = new THREE.Raycaster();
const hit = new THREE.Vector3();
const v3 = new THREE.Vector3();
const ndc = new THREE.Vector2();

export class Game {
  /** @param {object} w the world: scene, cameras, rig, actors, effects, sound and ui */
  constructor(w) {
    this.w = w;
    this.fleet = w.fleet;
    this.shades = w.shades;
    this.flares = w.flares;
    this.beam = w.beam;
    this.state = 'title';
    this.time = 0;
    this.storm = 1;
    this.dawnK = 0;
    this.hurt = 0;
    this.levels = zeroLevels();
    this.stats = deriveStats(this.levels);
    this.night = 0;
    this.nightTime = 0;
    this.plan = null;
    this.flame = FLAME_MAX;
    this.salt = 0;
    this.score = 0;
    this.totals = { ships: 0, burned: 0 };
    this.aim = { yaw: 0.3, dist: 62 };
    this.cursor = { x: 0, z: -40 };
    this.heat = { heat: 0, lock: 0 };
    this.focusing = false;
    this.beamDps = 0;
    this.beamPower = 1;
    this.twinPower = 0;
    this.twinYaw = 0;
    this.burning = 0;
    this.held = false;
    this.flareCharges = 0;
    this.flareTimer = 0;
    this.hornCd = 0;
    this.shadeSpeed = 1;
    this.shipSpeed = 1;
    this.sightDecay = 1;
    this.reefs = [];
    this.obstacles = [];
    this.reefMesh = null;
    this.best = loadBest();
    this.seen = new Set();
    this.phase = 0;
    this.ambientTimer = 2;
    this.seed = (Math.random() * 1e9) | 0;
    this.flares.onBurst = () => {
      w.sound.flareBurst();
      w.rig.shake(0.12);
    };
    this.layoutReefs(this.seed);
  }

  // ---- layout ---------------------------------------------------------------

  /** Point on the sea under a layout-camera screen coordinate, or null above the horizon. */
  groundAt(nx, ny, cam = this.w.layoutCamera) {
    ndc.set(nx, ny);
    ray.setFromCamera(ndc, cam);
    return ray.ray.intersectPlane(plane, hit) ? { x: hit.x, z: hit.z } : null;
  }

  clampRange(p, max = RANGE.max - 12) {
    const dx = p.x - LAMP.x;
    const dz = p.z - LAMP.z;
    const d = Math.hypot(dx, dz);
    return d > max ? { x: LAMP.x + (dx / d) * max, z: LAMP.z + (dz / d) * max } : p;
  }

  layoutReefs(seed) {
    const rand = mulberry32(seed);
    const count = Math.round(8 + 4 * Math.min(1, this.w.layoutCamera.aspect / 1.6));
    const sea = (r) => {
      const p = this.groundAt(r() * 1.7 - 0.85, r() * 0.7 - 0.3);
      return p && this.clampRange(p, RANGE.max - 25);
    };
    this.reefs = generateReefs(rand, sea, count, [
      { x: ISLAND.x, z: ISLAND.z, r: 16 },
      { x: HARBOR.x, z: HARBOR.z, r: 11 },
    ]);
    this.obstacles = [...this.reefs, { x: ISLAND.x, z: ISLAND.z, r: 9.5 }];
    if (this.reefMesh) {
      this.w.scene.remove(this.reefMesh);
      this.reefMesh.geometry.dispose();
      this.reefMesh.material.dispose();
    }
    this.reefMesh = buildReefMesh(this.reefs, rand);
    this.w.scene.add(this.reefMesh);
    const u = this.w.ocean.uniforms;
    u.uReefs.value.forEach((v, i) => {
      const r = this.reefs[i];
      v.set(r ? r.x : 0, r ? r.z : 0, r ? r.r * 0.9 : 0, 0);
    });
    u.uReefCount.value = Math.min(this.reefs.length, MAX_REEFS);
  }

  #shipPoint(u) {
    for (let k = 0; k < 6; k++) {
      const p = this.groundAt(THREE.MathUtils.lerp(-0.8, 0.8, (u + k * 0.17) % 1), 0.5);
      if (!p) continue;
      const c = this.clampRange(p);
      if (this.reefs.every((r) => Math.hypot(r.x - c.x, r.z - c.z) > r.r + 5)) return c;
    }
    return this.clampRange(this.groundAt(0, 0.5) ?? { x: 0, z: -90 });
  }

  #shadePoint(u, v) {
    let p;
    if (v < 0.62) p = this.groundAt(THREE.MathUtils.lerp(-0.86, 0.86, u), 0.47 + v * 0.13);
    else if (v < 0.86) p = this.groundAt(u < 0.5 ? -0.95 : 0.95, THREE.MathUtils.lerp(0, 0.42, (u * 7.3) % 1));
    else p = this.groundAt(THREE.MathUtils.lerp(-0.7, 0.7, u), THREE.MathUtils.lerp(0.1, 0.36, (u * 13.7) % 1));
    p = this.clampRange(p ?? { x: 0, z: -80 });
    const d = Math.hypot(p.x - ISLAND.x, p.z - ISLAND.z);
    return d < 32 ? { x: ISLAND.x + ((p.x - ISLAND.x) / (d || 1)) * 32, z: ISLAND.z + ((p.z - ISLAND.z) / (d || 1)) * 32 } : p;
  }

  // ---- light ----------------------------------------------------------------

  /** Total burning power of the beams at (x, z), padded by the target's size. */
  lightAt(x, z, pad = 0) {
    let l = 0;
    if (this.beamDps > 0.05 && inPool(x, z, this.beam.pool, pad)) l += this.beamDps;
    if (this.twinPower > 0.05 && inPool(x, z, this.w.twin.pool, pad)) l += this.twinPower;
    return l;
  }

  #setBeams(power, twin, dt) {
    const r = poolRadius(this.aim.dist, this.stats.spread) * (this.focusing ? FOCUS_NARROW : 1);
    this.beamPower = power;
    this.beam.set(this.aim.yaw, this.aim.dist, r, power * (this.focusing ? 1.35 : 1), this.w.camera);
    this.twinPower = twin;
    if (twin > 0) {
      this.twinYaw = wrapAngle(this.twinYaw + dt * 0.5);
      const d = 55 + Math.sin(this.time * 0.17) * 22;
      this.w.twin.set(this.twinYaw, d, poolRadius(d, this.stats.spread) * 0.9, twin, this.w.camera);
    } else {
      this.w.twin.set(this.twinYaw, 40, 3, 0, this.w.camera);
    }
  }

  #aimTarget(pointer) {
    ray.setFromCamera(pointer, this.w.camera);
    let x;
    let z;
    if (ray.ray.intersectPlane(plane, hit) && hit.distanceTo(ray.ray.origin) < 900) {
      x = hit.x;
      z = hit.z;
    } else {
      x = LAMP.x + ray.ray.direction.x * 1000;
      z = LAMP.z + ray.ray.direction.z * 1000;
    }
    const dist = clamp(Math.hypot(x - LAMP.x, z - LAMP.z), RANGE.min, RANGE.max);
    const yaw = yawTo(LAMP.x, LAMP.z, x, z);
    this.cursor.x = LAMP.x + Math.sin(yaw) * dist;
    this.cursor.z = LAMP.z - Math.cos(yaw) * dist;
    return { yaw, dist };
  }

  // ---- flow -----------------------------------------------------------------

  newRun() {
    this.levels = zeroLevels();
    this.stats = deriveStats(this.levels);
    this.flame = FLAME_MAX;
    this.salt = 0;
    this.score = 0;
    this.totals = { ships: 0, burned: 0 };
    this.seed = (Math.random() * 1e9) | 0;
    this.#clearSea();
    this.layoutReefs(this.seed);
    this.heat = { heat: 0, lock: 0 };
    this.dawnK = 0;
    this.state = 'intro';
    this.phase = 0;
    this.w.ui.show(null);
    this.w.ui.setHud(false);
  }

  startNight(n) {
    this.night = n;
    this.checkpoint = { night: n, levels: this.levels, salt: this.salt, score: this.score, flame: this.flame, totals: { ...this.totals }, seed: this.seed };
    this.plan = planNight(n, this.seed + n * 7919);
    this.nightTime = 0;
    this.shipIdx = 0;
    this.shadeIdx = 0;
    this.bossSpawned = false;
    this.held = false;
    this.report = { night: n, saved: 0, total: this.plan.ships.length, lost: 0, burned: 0, flameStart: this.flame, flameEnd: this.flame, saltEarned: 0, bossSlain: false };
    this.flareCharges = this.stats.maxFlares;
    this.flareTimer = 0;
    this.hornCd = 0;
    this.shadeSpeed = Math.min(1.7, 1 + 0.05 * (n - 1));
    this.shades.toughness = shadeToughness(n);
    this.shipSpeed = Math.min(1.25, 1 + 0.02 * (n - 1));
    this.sightDecay = Math.min(1.8, 1 + 0.06 * (n - 1));
    this.w.sky.frequency = 0.8 + 0.1 * n;
    this.w.sound.setMood('night');
    this.fleet.clear();
    this.state = 'playing';
    this.w.input.clear();
    this.w.ui.setHud(true);
    document.body.classList.add('playing');
    const touch = this.w.input.isTouch();
    this.w.ui.toast(n === 1 ? (touch ? 'Night falls. Drag to turn the lamp.' : 'Night falls. Move the mouse to turn the lamp.') : `Night ${n}. The storm is building.`, 4);
  }

  continueNight() {
    if (this.state !== 'dawn') return;
    this.state = 'nightfall';
    this.phase = 0;
    this.w.ui.show(null);
    this.w.sound.setMood('night');
  }

  pause() {
    if (this.state !== 'playing') return false;
    this.state = 'paused';
    this.w.sound.suspend();
    this.w.ui.show('pause');
    document.body.classList.remove('playing');
    return true;
  }

  resume() {
    if (this.state !== 'paused') return;
    this.state = 'playing';
    this.w.sound.resume();
    this.w.ui.show(null);
    this.w.input.clear();
    document.body.classList.add('playing');
  }

  quitToTitle() {
    this.#clearSea();
    this.state = 'title';
    this.dawnK = 0;
    this.flame = FLAME_MAX;
    this.w.sound.resume();
    this.w.sound.setMood('night');
    this.w.ui.setHud(false);
    this.w.ui.markers([]);
    this.w.ui.clearToast();
    this.w.ui.best(this.best);
    this.w.ui.show('title');
    document.body.classList.remove('playing');
  }

  /** The run as plain JSON at its last night boundary, or null when none is under way. */
  snapshot() {
    if (['title', 'intro', 'dying', 'over'].includes(this.state)) return null;
    if (this.state === 'playing' || this.state === 'paused') return this.checkpoint;
    // the night is won: resume at the next one with what is in hand
    return { night: this.night + 1, levels: this.levels, salt: this.salt, score: this.score, flame: this.flame, totals: { ...this.totals }, seed: this.seed };
  }

  /** Pick a saved run back up at nightfall. Anything malformed is ignored. */
  restore(saved) {
    const run = readRun(saved, FLAME_MAX);
    if (!run) return false;
    this.levels = run.levels;
    this.stats = deriveStats(this.levels);
    this.salt = run.salt;
    this.score = run.score;
    this.flame = run.flame;
    this.totals = run.totals;
    this.seed = run.seed;
    this.#clearSea();
    this.layoutReefs(this.seed);
    this.heat = { heat: 0, lock: 0 };
    this.night = run.night - 1;
    this.dawnK = 1;
    this.phase = 0;
    this.state = 'nightfall';
    this.w.ui.show(null);
    this.w.ui.setHud(false);
    return true;
  }

  #clearSea() {
    this.fleet.clear();
    this.shades.clear();
    this.flares.clear();
    this.w.maw.hide();
  }

  buyUpgrade(id) {
    if (id === 'mend') {
      const cost = repairCost(this.night);
      if (this.flame >= FLAME_MAX || this.salt < cost) return;
      this.salt -= cost;
      this.flame = Math.min(FLAME_MAX, this.flame + REPAIR_AMOUNT);
    } else {
      const r = buy(this.levels, this.salt, id);
      if (!r.ok) return;
      this.levels = r.levels;
      this.salt = r.salt;
      this.stats = deriveStats(this.levels);
    }
    this.w.sound.buy();
    this.w.ui.shop(this.#shopState(), (x) => this.buyUpgrade(x));
  }

  #shopState() {
    return { levels: this.levels, salt: this.salt, flame: this.flame, night: this.night };
  }

  hint(key, text, kind = '') {
    if (this.seen.has(key)) return;
    this.seen.add(key);
    this.w.ui.toast(text, 4.8, kind);
  }

  // ---- per frame ------------------------------------------------------------

  update(dt) {
    this.burning = 0;
    let stormTarget = 1;
    switch (this.state) {
      case 'title':
      case 'dawn':
        this.#ambient(dt, this.state === 'dawn' ? 0.3 : 1);
        stormTarget = this.state === 'dawn' ? 0.45 : 1;
        break;
      case 'over':
        this.#ambient(dt, 0);
        break;
      case 'intro':
        this.phase += dt;
        this.#ambient(dt, 1, false);
        if (this.phase > 2.3) this.startNight(1);
        break;
      case 'playing':
        this.#play(dt);
        stormTarget = Math.min(1.45, 0.92 + 0.06 * this.night);
        break;
      case 'dawning':
        this.phase += dt;
        this.dawnK = Math.min(1, this.phase / DAWN_IN);
        this.#ambient(dt, 1 - this.dawnK * 0.7, false);
        stormTarget = 0.45;
        if (this.phase >= DAWN_IN + 0.6) this.#showDawn();
        break;
      case 'nightfall':
        this.phase += dt;
        this.dawnK = Math.max(0, 1 - this.phase / NIGHT_IN);
        this.#ambient(dt, 1 - this.dawnK * 0.7, false);
        stormTarget = Math.min(1.45, 0.92 + 0.06 * (this.night + 1));
        if (this.phase >= NIGHT_IN) this.startNight(this.night + 1);
        break;
      case 'dying':
        this.#dying(dt);
        break;
      default:
        return;
    }
    this.storm += (stormTarget - this.storm) * Math.min(1, dt * 0.4);
    env.uStorm.value = this.storm;
    this.flares.update(dt);
    this.fleet.update(dt, this);
    this.shades.update(dt, this);
    this.w.maw.update(dt, this);
    this.hurt = Math.max(0, this.hurt - dt * 1.4);
    this.#syncWorld();
    this.w.sound.setBeam(this.beamPower, this.focusing, this.burning);
    this.w.sound.setIntensity(this.state === 'playing' ? Math.min(1, this.shades.list.length / 30 + this.night * 0.05) : 0.25);
    this.w.sound.setDanger(this.state === 'playing' && this.flame < 35 ? 1 : 0);
  }

  #ambient(dt, power, ships = true) {
    this.aim = { yaw: wrapAngle(this.aim.yaw + dt * 0.45), dist: 62 };
    this.focusing = false;
    this.#setBeams(power, 0, dt);
    this.beamDps = 0;
    if (!ships) return;
    this.ambientTimer -= dt;
    if (this.ambientTimer <= 0 && this.fleet.list.length < 3) {
      const p = this.#shipPoint(Math.random());
      this.fleet.spawn(p.x, p.z, true);
      this.ambientTimer = 15;
    }
  }

  #play(dt) {
    const { input, sound } = this.w;
    this.nightTime += dt;
    this.aim = stepAim(this.aim, this.#aimTarget(input.state.ndc), dt, this.stats.turnRate, 90);
    const h = stepHeat(this.heat, input.focus, dt, this.stats);
    this.heat = { heat: h.heat, lock: h.lock };
    this.focusing = h.focus;
    if (h.tripped) {
      sound.overheat();
      this.hint('overheat', 'The lamp overheated. It needs a moment before it can focus again.');
    }
    let power = 1;
    if (this.heat.lock > 0) power = 0.42 + 0.08 * Math.sin(this.time * 40);
    if (this.flame < 30 && Math.sin(this.time * 17.3) * Math.sin(this.time * 5.1) > 0.82) power *= 0.35;
    this.#setBeams(power, this.stats.twinPower, dt);
    this.beamDps = power * (this.focusing ? FOCUS_DPS : 1);
    if (this.heat.lock > 0 && Math.random() < dt * 20) {
      this.w.fx.smoke.emit(LAMP.x, LAMP.y + 1, LAMP.z, (Math.random() - 0.5) * 0.8, 1.6, (Math.random() - 0.5) * 0.8, 0.5, 0.5, 0.52, { life: 2, size: 1.4, grow: 1.6, alpha: 0.25 });
    }
    this.#tools(dt);
    this.#spawns();
    this.#hints();
    if (this.nightTime >= this.plan.duration) {
      if (this.w.maw.alive) {
        this.nightTime = this.plan.duration;
        this.held = true;
      } else {
        this.#dawnBreak();
      }
    }
  }

  #tools(dt) {
    const { input, sound } = this.w;
    if (this.flareCharges < this.stats.maxFlares) {
      this.flareTimer += dt;
      if (this.flareTimer >= this.stats.flareRecharge) {
        this.flareTimer = 0;
        this.flareCharges++;
      }
    } else {
      this.flareTimer = 0;
    }
    if (input.take('flare')) {
      if (this.flareCharges > 0 && this.flares.launch(this.cursor.x, this.cursor.z)) {
        this.flareCharges--;
        sound.flareLaunch();
      } else {
        this.hint('noflare', 'No flares left. The rack restocks over time.');
      }
    }
    this.hornCd = Math.max(0, this.hornCd - dt);
    if (input.take('horn')) {
      if (!this.stats.horn) this.hint('nohorn', 'The foghorn can be bought at dawn.');
      else if (this.hornCd <= 0) this.#blowHorn();
    }
  }

  #blowHorn() {
    const { sound, rig, fx } = this.w;
    this.hornCd = this.stats.hornCooldown;
    this.shades.repel(ISLAND.x, ISLAND.z, this.stats.hornRadius, HORN.push, HORN.stun);
    this.fleet.call(HORN.sight);
    sound.horn();
    rig.shake(0.35);
    for (let i = 0; i < 90; i++) {
      const a = (i / 90) * Math.PI * 2;
      fx.spray.emit(Math.cos(a) * 10, 0.6, Math.sin(a) * 9, Math.cos(a) * 20, 0.4, Math.sin(a) * 20, 0.55, 0.65, 0.75, { life: 1.4, size: 1.2, drag: 1.1, grow: 1.5 });
    }
  }

  #spawns() {
    const { plan } = this;
    while (this.shipIdx < plan.ships.length && plan.ships[this.shipIdx].t <= this.nightTime) {
      const p = this.#shipPoint(plan.ships[this.shipIdx++].u);
      this.fleet.spawn(p.x, p.z);
      this.hint('ship', 'A ship is coming in. Keep it in the light so it can find the harbour.');
    }
    while (this.shadeIdx < plan.shades.length && plan.shades[this.shadeIdx].t <= this.nightTime) {
      this.#spawnPack(plan.shades[this.shadeIdx++]);
    }
    if (plan.boss && !this.bossSpawned && this.nightTime >= plan.boss.t) {
      this.bossSpawned = true;
      const p = this.clampRange(this.groundAt(0.15, 0.5) ?? { x: 10, z: -95 }, RANGE.max - 20);
      this.w.maw.spawn(p.x, p.z, Math.floor(this.night / 5) - 1);
      this.w.sound.roar();
      this.w.rig.shake(0.4);
      this.w.ui.toast('Something vast is rising beyond the fog. Burn its lure.', 5, 'threat');
    }
  }

  #spawnPack(ev) {
    const base = this.#shadePoint(ev.u, ev.v);
    for (let i = 0; i < ev.count; i++) {
      const a = (i / ev.count) * Math.PI * 2 + ev.u * 6;
      const r = ev.count > 1 ? 2.5 + i * 0.6 : 0;
      const x = base.x + Math.cos(a) * r;
      const z = base.z + Math.sin(a) * r;
      this.shades.spawn(ev.type, x, z, yawTo(x, z, ISLAND.x, ISLAND.z));
      this.w.fx.spray.burst(x, 0.2, z, 8, 3, { r: 0.05, g: 0.08, b: 0.1 }, { life: 1, size: 0.9, gravity: 5, up: 1.5 });
    }
    if (ev.type === 'wisp') this.hint('wisp', 'The Gloam is rising. Hold the light on a shadow until it burns.', 'threat');
    if (ev.type === 'brute') this.hint('brute', 'A brute is wading for the tower. Light slows it, but it takes a long burn.', 'threat');
    if (ev.type === 'flicker') this.hint('flicker', 'Flickers dart out of the beam. Catch them with a flare.', 'threat');
  }

  #hints() {
    if (this.night !== 1) return;
    const touch = this.w.input.isTouch();
    if (this.nightTime > 24) this.hint('focus', touch ? 'Hold Focus for a narrow beam that burns hotter. Watch the heat.' : 'Hold the mouse button to focus the beam. It burns hotter, but watch the heat.');
    if (this.nightTime > 42) this.hint('flare', touch ? 'Tap Flare to fire a flare where you aim.' : 'Press Space or right-click to fire a flare where you aim.');
  }

  #dawnBreak() {
    this.state = 'dawning';
    this.phase = 0;
    this.held = false;
    const home = this.fleet.bringHome();
    for (let i = 0; i < home; i++) this.#shipHome();
    this.shades.banish(false, this);
    this.#earn(15 + 5 * this.night + Math.floor(this.flame / 5), 50 * this.night + Math.round(this.flame) * 2);
    this.report.flameEnd = this.flame;
    this.w.sound.dawn();
    this.w.sound.setMood('dawn');
    this.w.ui.setHud(false);
    this.w.ui.markers([]);
    this.w.ui.toast('Dawn.', 3);
    document.body.classList.remove('playing');
  }

  #showDawn() {
    this.state = 'dawn';
    this.w.ui.dawn(this.report, this.#shopState(), (id) => this.buyUpgrade(id));
    this.w.ui.show('dawn');
  }

  #die() {
    this.state = 'dying';
    this.phase = 0;
    const { sound, ui } = this.w;
    sound.lose();
    ui.setHud(false);
    ui.markers([]);
    ui.clearToast();
    document.body.classList.remove('playing');
    const newBest = this.score > this.best.score || this.night > this.best.night;
    this.final = { night: this.night, ships: this.totals.ships, burned: this.totals.burned, score: this.score, newBest };
    if (newBest) {
      this.best = { night: Math.max(this.night, this.best.night), score: Math.max(this.score, this.best.score) };
      saveBest(this.best);
    }
  }

  #dying(dt) {
    this.phase += dt;
    const k = Math.max(0, 1 - this.phase / 2.2);
    this.focusing = false;
    this.#setBeams(k * (Math.sin(this.time * 31) > -0.3 ? 1 : 0.3), 0, dt);
    this.beamDps = 0;
    if (this.phase > DYING) {
      this.state = 'over';
      this.shades.banish(false, this);
      this.w.maw.hide();
      this.w.ui.over(this.final, this.best);
      this.w.ui.show('over');
    }
  }

  // ---- events from the actors -------------------------------------------------

  #earn(salt, score) {
    this.salt += salt;
    this.score += score;
    if (this.report) this.report.saltEarned += salt;
  }

  #shipHome() {
    this.report.saved++;
    this.totals.ships++;
    this.#earn(SHIP.salt + 2 * this.night, SHIP.score * this.night);
  }

  #hurtFlame(dmg, big) {
    if (this.state !== 'playing') return;
    this.flame = Math.max(0, this.flame - dmg);
    this.report.flameEnd = this.flame;
    this.hurt = Math.min(1, this.hurt + (big ? 0.8 : 0.45));
    this.w.ui.hurt();
    this.w.rig.shake(big ? 0.5 : 0.25);
    if (this.flame <= 0) this.#die();
  }

  onShipSaved(s) {
    this.#shipHome();
    this.w.sound.bell(0.94 + Math.random() * 0.12);
    this.w.fx.sparks.burst(s.x, 2, s.z, 30, 4, HOME, { life: 2, size: 0.3, gravity: -1.5, drag: 1.4, up: 2 });
    this.hint('saved', 'A ship made harbour. Each one pays salt for the tower at dawn.');
  }

  onShipLost(s, cause) {
    this.report.lost++;
    this.w.sound.wreck();
    this.#hurtFlame(SHIP.lossFlame, false);
    if (cause === 'reef') this.hint('wreck', 'A ship drifted onto the rocks. Ships in the dark cannot steer.', 'threat');
    else this.hint('dragged', 'The Gloam dragged a ship under. Light seized ships to burn the shadows off.', 'threat');
  }

  onShadeGone(s, rewarded) {
    const { fx, sound } = this.w;
    const size = s.type === 'brute' ? 2.2 : s.type === 'flicker' ? 1.1 : 1;
    if (rewarded) {
      this.report.burned++;
      this.totals.burned++;
      this.#earn(s.def.salt, s.def.score);
      fx.sparks.burst(s.x, s.y + 0.5 * size, s.z, Math.round(18 * size), 5 * size, EMBER, { life: 1.3, size: 0.32, gravity: -1.2, drag: 1.2, up: 1.2 });
      fx.glow.emit(s.x, s.y + 0.5, s.z, 0, 0, 0, 1.6, 0.55, 0.15, { life: 0.35, size: 4 * size, grow: 10 });
      sound.kill(size);
    }
    fx.smoke.burst(s.x, s.y + 0.4, s.z, Math.round(6 * size), 1.2, SMOKE, { life: 2.4, size: 1.6 * size, grow: 1.2, alpha: 0.55, drag: 0.8, gravity: -0.6 });
  }

  onIslandStruck(s) {
    this.w.sound.hit();
    this.#hurtFlame(s.def.dmg, s.type === 'brute');
    this.hint('struck', 'The Gloam reached the tower. Burn it before it lands.', 'threat');
  }

  onLatch() {
    this.w.sound.latch();
    this.hint('latch', 'A wisp has seized a ship. Light the ship to burn it off.', 'threat');
  }

  onMawSpit(p, count) {
    for (let i = 0; i < count; i++) {
      const a = Math.random() * Math.PI * 2;
      const x = p.x + Math.cos(a) * 2.5;
      const z = p.z + Math.sin(a) * 2.5;
      this.shades.spawn('wisp', x, z, yawTo(x, z, ISLAND.x, ISLAND.z));
    }
    this.w.sound.kill(0.7);
  }

  onMawRoar() {
    this.w.sound.roar();
    this.w.rig.shake(0.6);
    this.w.ui.toast('The Maw is coming for the tower.', 3, 'threat');
  }

  onMawBite() {
    this.w.sound.roar();
    this.w.sound.hit();
    this.#hurtFlame(BOSS.dmg, true);
    this.w.rig.shake(1);
  }

  onMawSlain(m) {
    this.report.bossSlain = true;
    this.#earn(BOSS.salt, BOSS.score);
    this.w.sound.kill(4);
    this.w.rig.shake(0.8);
    this.w.fx.sparks.burst(m.lurePos.x, m.lurePos.y, m.lurePos.z, 120, 12, EMBER, { life: 2.2, size: 0.5, gravity: 2, drag: 0.8 });
    this.w.fx.glow.emit(m.lurePos.x, m.lurePos.y, m.lurePos.z, 0, 0, 0, 2, 1.2, 0.5, { life: 0.8, size: 12, grow: 30 });
    this.w.ui.toast('The Maw sinks. Dawn can come.', 4);
  }

  // ---- presentation -------------------------------------------------------------

  #syncWorld() {
    const { ocean, rain, twin, island, post } = this.w;
    const u = ocean.uniforms;
    u.uBeams.value[0].set(this.beam.pool.x, this.beam.pool.z, this.beam.pool.r, this.beam.power);
    u.uBeams.value[1].set(twin.pool.x, twin.pool.z, twin.pool.r, twin.power);
    const lamp = Math.min(1.2, this.beamPower);
    u.uLampPower.value = lamp;
    let i = 0;
    for (const s of this.fleet.list) {
      if (i >= MAX_LANTERNS - 1) break;
      u.uLanterns.value[i++].set(s.x + Math.sin(s.heading) * 1.9, s.z - Math.cos(s.heading) * 1.9, s.lanternPower ?? 0, 3.0);
    }
    const dock = island.dockLanterns[0];
    u.uLanterns.value[i++].set(dock.x, dock.z, 1 - this.dawnK * 0.8, 3.6);
    for (; i < MAX_LANTERNS; i++) u.uLanterns.value[i].set(0, 0, 0, 0);
    u.uRain.value = 1 - this.dawnK * 0.8;
    rain.uniforms.uBeamInv.value[0].copy(this.beam.inverse);
    rain.uniforms.uBeamInv.value[1].copy(twin.inverse);
    rain.uniforms.uBeamPower.value.set(this.beam.power, twin.power);
    island.glassMat.emissiveIntensity = 0.4 + 2.6 * lamp;
    island.lampLight.intensity = 60 * lamp;
    post.grade.uHurt.value = this.hurt;
  }

  hudState() {
    const plan = this.plan;
    const maw = this.w.maw;
    return {
      night: this.night,
      dawn: plan ? Math.min(1, this.nightTime / plan.duration) : 0,
      dawnLeft: plan ? plan.duration - this.nightTime : 0,
      held: this.held,
      flame: this.flame,
      ships: this.totals.ships,
      salt: this.salt,
      score: this.score,
      flares: { max: this.stats.maxFlares, ready: this.flareCharges, charge: this.flareTimer / this.stats.flareRecharge },
      horn: { unlocked: this.stats.horn, frac: this.stats.horn ? 1 - this.hornCd / this.stats.hornCooldown : 0 },
      boss: { active: maw.alive, frac: maw.alive ? Math.max(0, maw.hp) / maw.maxHp : 0 },
    };
  }

  /** Screen positions of ships at sea, for their bearing markers. */
  markerList(camera, width, height) {
    const out = [];
    for (const s of this.fleet.list) {
      if (!s.alive || s.ambient) continue;
      v3.set(s.x, s.group.position.y + 4.2, s.z).project(camera);
      if (v3.z > 1) continue;
      out.push({ x: (v3.x * 0.5 + 0.5) * width, y: (-v3.y * 0.5 + 0.5) * height, sight: s.sight, lost: s.sight < SHIP.lostAt, seized: s.latched > 0 });
    }
    return out;
  }
}
