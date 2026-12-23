// Ships making for harbour. In the dark they lose their bearing and drift onto the rocks.
import * as THREE from 'three';
import { mergeGeometries } from 'three/addons/utils/BufferGeometryUtils.js';
import { SHIP, HARBOR } from '../config.js';
import { ISLAND_RADII } from '../world/ocean.js';
import { waveHeight } from '../logic/waves.js';
import { desiredHeading, turnToward } from '../logic/steer.js';
import { clamp, yawTo } from '../logic/beam.js';
import { glowSprite, tint } from '../world/island.js';

function hullGeometry() {
  const g = new THREE.BoxGeometry(1.5, 0.75, 4.2, 2, 2, 8);
  const p = g.attributes.position;
  for (let i = 0; i < p.count; i++) {
    let x = p.getX(i);
    let y = p.getY(i);
    const z = p.getZ(i);
    const bow = clamp((-0.6 - z) / 1.5, 0, 1);
    x *= 1 - bow * bow * 0.92;
    if (z > 1.6) x *= 0.9;
    if (y < 0) x *= 0.55;
    if (y > 0) y += bow * 0.38 + Math.max(0, z - 1.2) * 0.12;
    p.setXYZ(i, x, y + 0.2, z);
  }
  const parts = [tint(g, '#4a3324')];
  const cabin = new THREE.BoxGeometry(0.95, 0.55, 1.1);
  cabin.translate(0, 0.85, 1.25);
  parts.push(tint(cabin, '#6b4d36'));
  const mast = new THREE.CylinderGeometry(0.05, 0.07, 3.8, 6);
  mast.translate(0, 2.4, -0.25);
  parts.push(tint(mast, '#2a1f17'));
  const yard = new THREE.CylinderGeometry(0.035, 0.035, 2.2, 5);
  yard.rotateZ(Math.PI / 2);
  yard.translate(0, 3.5, -0.25);
  parts.push(tint(yard, '#2a1f17'));
  const sprit = new THREE.CylinderGeometry(0.03, 0.045, 1.4, 5);
  sprit.rotateX(Math.PI / 2 - 0.35);
  sprit.translate(0, 0.95, -2.55);
  parts.push(tint(sprit, '#2a1f17'));
  const g2 = mergeGeometries(parts);
  g2.computeVertexNormals();
  return g2;
}

function sailGeometry() {
  const g = new THREE.PlaneGeometry(1.9, 2.3, 6, 6);
  const p = g.attributes.position;
  for (let i = 0; i < p.count; i++) {
    const x = p.getX(i);
    const y = p.getY(i);
    p.setZ(i, -(1 - (x / 0.95) ** 2) * 0.42 * (0.6 + 0.4 * (1 - Math.abs(y) / 1.15)));
  }
  g.computeVertexNormals();
  g.translate(0, 2.3, -0.2);
  return g;
}

const GEO = {};
const LANTERN = new THREE.Color('#ffa54d').multiplyScalar(3.2);

export class Fleet {
  constructor(scene, fx) {
    this.scene = scene;
    this.fx = fx;
    this.list = [];
    GEO.hull ??= hullGeometry();
    GEO.sail ??= sailGeometry();
    GEO.bulb ??= new THREE.SphereGeometry(0.11, 8, 6);
  }

  spawn(x, z, ambient = false) {
    const group = new THREE.Group();
    const hullMat = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.85, transparent: true });
    const sailMat = new THREE.MeshStandardMaterial({ color: '#d8cfb6', roughness: 0.9, side: THREE.DoubleSide, transparent: true });
    group.add(new THREE.Mesh(GEO.hull, hullMat), new THREE.Mesh(GEO.sail, sailMat));
    const bulbMat = new THREE.MeshBasicMaterial({ color: LANTERN.clone(), transparent: true });
    const bulb = new THREE.Mesh(GEO.bulb, bulbMat);
    bulb.position.set(0, 1.35, -1.9);
    const glow = glowSprite(new THREE.Color('#ffa54d').multiplyScalar(1.6), 2.6, 0.9);
    glow.position.copy(bulb.position);
    group.add(bulb, glow);
    group.rotation.order = 'YXZ';
    this.scene.add(group);
    const s = {
      group,
      hullMat,
      sailMat,
      bulbMat,
      glow,
      x,
      z,
      heading: yawTo(x, z, HARBOR.x, HARBOR.z),
      sight: 0.9,
      hull: 1,
      state: 'sail',
      fade: 1,
      t: 0,
      sinkT: 0,
      latched: 0,
      seed: Math.random(),
      wake: 0,
      ambient,
      lantern: 1,
      get alive() {
        return this.state === 'sail';
      },
    };
    this.list.push(s);
    return s;
  }

  nearestShip(x, z, maxDist) {
    let best = null;
    let bd = maxDist * maxDist;
    for (const s of this.list) {
      if (!s.alive || s.ambient) continue;
      const d = (s.x - x) ** 2 + (s.z - z) ** 2;
      if (d < bd) {
        bd = d;
        best = s;
      }
    }
    return best;
  }

  /** Every ship still at sea makes harbour (dawn). Returns how many. */
  bringHome() {
    let n = 0;
    for (const s of this.list) {
      if (!s.alive) continue;
      s.state = 'saved';
      s.sight = 1;
      n += s.ambient ? 0 : 1;
    }
    return n;
  }

  /** Foghorn: every ship in range regains its bearing. */
  call(amount) {
    for (const s of this.list) if (s.alive) s.sight = Math.min(1, s.sight + amount);
  }

  clear() {
    for (const s of this.list) this.#dispose(s);
    this.list.length = 0;
  }

  update(dt, game) {
    for (const s of this.list) {
      s.t += dt;
      if (s.state === 'sail') this.#sail(s, dt, game);
      else if (s.state === 'saved') this.#dock(s, dt);
      else this.#sink(s, dt, game);
      this.#pose(s, game);
    }
    const gone = this.list.filter((s) => s.fade <= 0);
    for (const s of gone) this.#dispose(s);
    if (gone.length) this.list = this.list.filter((s) => s.fade > 0);
  }

  #sail(s, dt, game) {
    const light = game.lightAt(s.x, s.z, 1.6) + game.flares.lightAt(s.x, s.z);
    if (s.ambient) s.sight = 1;
    else s.sight = clamp(s.sight + (light > 0 ? SHIP.sightGain * Math.min(1, light) : -SHIP.sightDecay * game.sightDecay) * dt, 0, 1);
    const drift = Math.sin(game.time * 0.23 + s.seed * 10) * 1.2 + Math.sin(game.time * 0.61 + s.seed * 3) * 0.6;
    const want = desiredHeading(s, HARBOR, game.obstacles, drift);
    s.heading = turnToward(s.heading, want, dt * 0.75);
    const speed = SHIP.speed * game.shipSpeed * (0.45 + 0.55 * s.sight) * (s.latched ? 0.6 : 1);
    s.x += Math.sin(s.heading) * speed * dt;
    s.z -= Math.cos(s.heading) * speed * dt;

    // the island itself never wrecks a ship; slide along its shore
    const ex = s.x / (ISLAND_RADII.x + 1.4);
    const ez = s.z / (ISLAND_RADII.z + 1.4);
    const e = ex * ex + ez * ez;
    if (e < 1) {
      const k = 1 / Math.sqrt(e);
      s.x *= k;
      s.z *= k;
    }

    if (Math.hypot(s.x - HARBOR.x, s.z - HARBOR.z) < 2.8) {
      s.state = 'saved';
      if (!s.ambient) game.onShipSaved(s);
      return;
    }
    for (const r of game.reefs) {
      if (Math.hypot(s.x - r.x, s.z - r.z) < r.r + 0.8) {
        this.#wreck(s, game, 'reef');
        return;
      }
    }
    if (s.hull <= 0) this.#wreck(s, game, 'gloam');

    s.wake -= dt;
    if (s.wake <= 0) {
      s.wake = 0.08;
      const bx = s.x - Math.sin(s.heading) * 2.1;
      const bz = s.z + Math.cos(s.heading) * 2.1;
      const y = waveHeight(bx, bz, game.time, game.storm) + 0.15;
      for (const side of [-1, 1]) {
        const px = Math.cos(s.heading) * side * 0.5;
        const pz = Math.sin(s.heading) * side * 0.5;
        this.fx.spray.emit(bx + px, y, bz + pz, px * 0.6, 0.05, pz * 0.6, 0.07, 0.08, 0.09, { life: 2.6, size: 0.8, grow: 0.7, alpha: 0.8 });
      }
    }
  }

  #wreck(s, game, cause) {
    s.state = 'sunk';
    s.sinkT = 0;
    const y = waveHeight(s.x, s.z, game.time, game.storm);
    this.fx.sparks.burst(s.x, y + 0.8, s.z, 26, 6, { r: 0.35, g: 0.22, b: 0.12 }, { life: 1.6, size: 0.35, gravity: 9, drag: 0.6, up: 1.4 });
    this.fx.spray.burst(s.x, y + 0.3, s.z, 30, 5, { r: 0.4, g: 0.45, b: 0.5 }, { life: 1.4, size: 0.8, gravity: 6, drag: 1, up: 1.6, grow: 0.6 });
    if (!s.ambient) game.onShipLost(s, cause);
  }

  #dock(s, dt) {
    s.fade -= dt * 0.55;
    const k = Math.max(0, s.fade);
    s.hullMat.opacity = s.sailMat.opacity = k;
    s.lantern = k;
    s.x += Math.sin(s.heading) * dt * 0.8 * k;
    s.z -= Math.cos(s.heading) * dt * 0.8 * k;
  }

  #sink(s, dt, game) {
    s.sinkT += dt;
    s.lantern = Math.max(0, 1 - s.sinkT * 0.8);
    if (Math.random() < dt * 14) {
      this.fx.spray.emit(s.x + (Math.random() - 0.5) * 2, waveHeight(s.x, s.z, game.time, game.storm), s.z + (Math.random() - 0.5) * 2, 0, 1.2, 0, 0.12, 0.14, 0.16, { life: 0.9, size: 0.35 });
    }
    if (s.sinkT > 3.6) s.fade = 0;
  }

  #pose(s, game) {
    const { storm, time } = game;
    const fx = Math.sin(s.heading);
    const fz = -Math.cos(s.heading);
    const h = waveHeight(s.x, s.z, time, storm);
    const bow = waveHeight(s.x + fx * 1.8, s.z + fz * 1.8, time, storm);
    const stern = waveHeight(s.x - fx * 1.8, s.z - fz * 1.8, time, storm);
    const port = waveHeight(s.x + fz * 0.8, s.z - fx * 0.8, time, storm);
    const star = waveHeight(s.x - fz * 0.8, s.z + fx * 0.8, time, storm);
    const g = s.group;
    g.position.set(s.x, h - 0.1 - (s.state === 'sunk' ? s.sinkT * s.sinkT * 0.35 : 0), s.z);
    g.rotation.y = -s.heading;
    g.rotation.x = Math.atan2(bow - stern, 3.6) + (s.state === 'sunk' ? s.sinkT * 0.22 : 0);
    g.rotation.z = Math.atan2(star - port, 1.6) * 0.8 + (s.state === 'sunk' ? s.sinkT * 0.12 : 0);
    const lost = s.state === 'sail' && s.sight < SHIP.lostAt;
    const flicker = lost ? 0.35 + 0.65 * Math.max(0, Math.sin(s.t * 13 + s.seed * 40)) * Math.max(0, Math.sin(s.t * 3.1)) : 1;
    const lamp = s.lantern * (0.3 + 0.7 * s.sight) * flicker;
    s.lanternPower = lamp;
    s.bulbMat.color.copy(LANTERN).multiplyScalar(0.25 + lamp);
    s.glow.material.opacity = 0.9 * lamp;
  }

  #dispose(s) {
    this.scene.remove(s.group);
    s.hullMat.dispose();
    s.sailMat.dispose();
    s.bulbMat.dispose();
    s.glow.material.dispose();
  }
}
