// The Gloam: wisps hunt ships, flickers dodge the beam, brutes wade for the tower.
import * as THREE from 'three';
import { mergeGeometries, mergeVertices } from 'three/addons/utils/BufferGeometryUtils.js';
import { SHADES, ISLAND, SHIP } from '../config.js';
import { ISLAND_RADII } from '../world/ocean.js';
import { waveHeight } from '../logic/waves.js';
import { turnToward } from '../logic/steer.js';
import { createShadeMaterial, addShadeAttributes, createEyes } from './shadeMaterial.js';

const MAX = { wisp: 90, flicker: 40, brute: 18 };

const smooth = (g) => {
  g.deleteAttribute('uv');
  g.deleteAttribute('normal');
  const m = mergeVertices(g);
  m.computeVertexNormals();
  return m;
};

function wispGeometry() {
  const g = new THREE.IcosahedronGeometry(0.62, 3);
  const p = g.attributes.position;
  for (let i = 0; i < p.count; i++) {
    let z = p.getZ(i);
    if (z > 0) z *= 2.5;
    const k = 1 - THREE.MathUtils.smoothstep(z, 0, 1.55) * 0.85;
    p.setXYZ(i, p.getX(i) * k, p.getY(i) * k * 0.9, z);
  }
  return smooth(g);
}

function flickerGeometry() {
  const wings = new THREE.OctahedronGeometry(0.7, 1);
  wings.scale(1.9, 0.22, 0.85);
  const body = new THREE.SphereGeometry(0.26, 10, 8).toNonIndexed();
  body.scale(1, 0.85, 1.7);
  return smooth(mergeGeometries([wings, body]));
}

function bruteGeometry() {
  const parts = [];
  const add = (g, x, y, z) => {
    g.translate(x, y, z);
    g.deleteAttribute('uv');
    parts.push(g);
  };
  const body = new THREE.SphereGeometry(1.3, 18, 12);
  body.scale(1.15, 1.35, 1.0);
  add(body, 0, 1.3, 0);
  add(new THREE.SphereGeometry(0.72, 14, 10), 0, 2.9, -0.45);
  for (const s of [-1, 1]) {
    add(new THREE.SphereGeometry(0.75, 12, 10), s * 1.15, 2.15, -0.15);
    const arm = new THREE.CapsuleGeometry(0.32, 1.7, 4, 10);
    arm.rotateZ(s * 0.25);
    add(arm, s * 1.6, 1.1, -0.45);
  }
  const g = mergeGeometries(parts);
  g.computeVertexNormals();
  return g;
}

const KINDS = {
  wisp: { geo: wispGeometry, mat: { rim: '#7fe8ff', rimBoost: 1.1, wobble: 1, tail: 1 }, eye: '#bff9ff', eyes: [0.2, 0.13, -0.5], eyeSize: 0.34 },
  flicker: { geo: flickerGeometry, mat: { rim: '#d8ff6a', rimBoost: 0.9, wobble: 0.4, flap: 1 }, eye: '#f2ff9a', eyes: [0.12, 0.1, -0.4], eyeSize: 0.3 },
  brute: { geo: bruteGeometry, mat: { rim: '#ff5a3c', rimBoost: 0.55, wobble: 0.6 }, eye: '#ff6a3a', eyes: [0.26, 2.98, -1.1], eyeSize: 0.55 },
};

const EYE_COLORS = Object.fromEntries(Object.entries(KINDS).map(([k, v]) => [k, new THREE.Color(v.eye).multiplyScalar(2.2)]));
const DIM = new THREE.Color();

export class Shades {
  constructor(scene) {
    this.list = [];
    this.toughness = 1; // set per night by the game
    this.meshes = {};
    for (const [type, kind] of Object.entries(KINDS)) {
      const geo = addShadeAttributes(kind.geo(), MAX[type]);
      const mesh = new THREE.InstancedMesh(geo, createShadeMaterial(kind.mat), MAX[type]);
      mesh.instanceMatrix.setUsage(THREE.DynamicDrawUsage);
      mesh.count = 0;
      mesh.frustumCulled = false;
      scene.add(mesh);
      this.meshes[type] = mesh;
    }
    this.eyes = createEyes(2 * (MAX.wisp + MAX.flicker + MAX.brute) + 8);
    scene.add(this.eyes.points);
    this._m = new THREE.Matrix4();
    this._q = new THREE.Quaternion();
    this._s = new THREE.Vector3();
    this._p = new THREE.Vector3();
    this._up = new THREE.Vector3(0, 1, 0);
  }

  get alive() {
    return this.list.filter((s) => s.state !== 'dying').length;
  }

  spawn(type, x, z, heading = 0) {
    const def = SHADES[type];
    const counts = this.list.reduce((n, s) => n + (s.type === type), 0);
    if (counts >= MAX[type]) return null;
    const s = {
      type,
      def,
      x,
      z,
      y: -2.5,
      hp: def.hp * this.toughness,
      maxHp: def.hp * this.toughness,
      lit: 0,
      sinceLit: 9,
      stun: 0,
      age: 0,
      seed: Math.random(),
      state: 'rise',
      fade: 0,
      target: null,
      retarget: 0,
      heading,
      dodge: 0,
      dodgeCd: 1,
      dodgeX: 0,
      dodgeZ: 0,
      latch: null,
      latchAngle: 0,
    };
    this.list.push(s);
    return s;
  }

  /** Push every shade within `radius` of (x, z) outward and stun it (the foghorn). */
  repel(x, z, radius, push, stun) {
    for (const s of this.list) {
      const dx = s.x - x;
      const dz = s.z - z;
      const d = Math.hypot(dx, dz);
      if (d > radius || s.state === 'dying') continue;
      const k = (push * (1 - d / radius) + 2) / (d || 1);
      s.x += dx * k;
      s.z += dz * k;
      s.stun = Math.max(s.stun, stun);
      if (s.state === 'latched') this.#unlatch(s);
    }
  }

  #unlatch(s) {
    if (s.latch) s.latch.latched = Math.max(0, s.latch.latched - 1);
    s.latch = null;
    s.state = 'seek';
  }

  /** Dissolve everything (dawn, new run). */
  banish(rewarded, game) {
    for (const s of this.list) if (s.state !== 'dying') this.#kill(s, game, rewarded);
  }

  clear() {
    this.list.length = 0;
  }

  update(dt, game) {
    const speedScale = game.shadeSpeed;
    for (const s of this.list) {
      s.age += dt;
      if (s.state === 'dying') {
        s.fade -= dt * 2.4;
        s.y += dt * 0.6;
        continue;
      }
      this.#takeDamage(s, dt, game);
      if (s.state === 'dying') continue;
      if (s.state === 'rise') {
        s.fade = Math.min(1, s.fade + dt * 1.1);
        if (s.fade >= 1) s.state = 'seek';
      } else if (s.state === 'latched') {
        this.#holdShip(s, dt, game);
      } else {
        this.#seek(s, dt, game, speedScale);
      }
      const sea = waveHeight(s.x, s.z, game.time, game.storm);
      const bob = s.type === 'flicker' ? Math.sin(s.age * 5 + s.seed * 9) * 0.3 : Math.sin(s.age * 3 + s.seed * 9) * 0.14;
      const hover = sea + s.def.hover + bob;
      s.y = s.state === 'rise' ? THREE.MathUtils.lerp(-2.6, hover, 1 - (1 - s.fade) ** 3) : hover;
    }
    this.list = this.list.filter((s) => s.state !== 'dying' || s.fade > 0);
    this.#draw();
  }

  #takeDamage(s, dt, game) {
    const beam = game.lightAt(s.x, s.z, s.def.radius);
    const flare = game.flares.damageAt(s.x, s.z);
    const lit = beam > 0 || flare.dps > 0;
    s.lit += ((lit ? 1 : 0) - s.lit) * Math.min(1, dt * 9);
    if (flare.stun > 0) s.stun = Math.max(s.stun, flare.stun);
    const dmg = (beam * game.stats.dps + flare.dps) * dt;
    if (dmg > 0) {
      s.hp -= dmg;
      s.sinceLit = 0;
      game.burning += beam;
    } else {
      s.sinceLit += dt;
      if (s.type === 'brute' && s.sinceLit > 1.2) s.hp = Math.min(s.maxHp, s.hp + s.maxHp * 0.06 * dt);
    }
    if (s.hp <= 0) this.#kill(s, game, true);
  }

  #seek(s, dt, game, speedScale) {
    let tx = ISLAND.x;
    let tz = ISLAND.z;
    if (s.type === 'wisp') {
      s.retarget -= dt;
      if (s.retarget <= 0) {
        s.target = game.fleet.nearestShip(s.x, s.z, 70);
        s.retarget = 0.6;
      }
      if (s.target && !s.target.alive) s.target = null;
      if (s.target) {
        tx = s.target.x;
        tz = s.target.z;
      }
    }
    const dx = tx - s.x;
    const dz = tz - s.z;
    const d = Math.hypot(dx, dz) || 1;
    const nx = dx / d;
    const nz = dz / d;
    const weave = Math.sin(s.age * 2.2 + s.seed * 20) * (s.type === 'flicker' ? 0.9 : 0.45);
    let vx = nx - nz * weave;
    let vz = nz + nx * weave;
    const vl = Math.hypot(vx, vz) || 1;
    let speed = s.def.speed * speedScale * (1 - (s.type === 'brute' ? 0.65 : 0.55) * s.lit);
    if (s.stun > 0) {
      s.stun -= dt;
      speed *= 0.06;
    }
    s.x += (vx / vl) * speed * dt;
    s.z += (vz / vl) * speed * dt;

    if (s.type === 'flicker') this.#dodge(s, dt, game, nx, nz);
    s.heading = turnToward(s.heading, Math.atan2(vx, -vz), dt * 5);

    if (s.target) {
      if (d < SHIP.radius + 0.7) {
        s.state = 'latched';
        s.latch = s.target;
        s.latchAngle = Math.atan2(s.z - s.target.z, s.x - s.target.x);
        s.target.latched++;
        game.onLatch(s.target);
      }
      return;
    }
    const ex = s.x / (ISLAND_RADII.x + s.def.radius);
    const ez = s.z / (ISLAND_RADII.z + s.def.radius);
    if (ex * ex + ez * ez < 1) {
      game.onIslandStruck(s);
      this.#kill(s, game, false);
    }
  }

  #dodge(s, dt, game, nx, nz) {
    s.dodgeCd -= dt;
    if (s.dodge > 0) {
      s.dodge -= dt;
      s.x += s.dodgeX * dt;
      s.z += s.dodgeZ * dt;
      return;
    }
    const pool = game.beam.pool;
    const px = s.x - pool.x;
    const pz = s.z - pool.z;
    const reach = pool.r * 1.6 + 2;
    if (s.dodgeCd > 0 || s.stun > 0 || px * px + pz * pz > reach * reach || game.beamPower < 0.05) return;
    // dash sideways, away from the light
    const side = px * -nz + pz * nx >= 0 ? 1 : -1;
    s.dodgeX = -nz * side * 13;
    s.dodgeZ = nx * side * 13;
    s.dodge = 0.32;
    s.dodgeCd = Math.max(0.9, 1.8 - game.night * 0.06);
  }

  #holdShip(s, dt, game) {
    const ship = s.latch;
    if (!ship || !ship.alive) {
      s.state = 'seek';
      s.latch = null;
      return;
    }
    s.latchAngle += dt * 0.9;
    s.x = ship.x + Math.cos(s.latchAngle) * 1.15;
    s.z = ship.z + Math.sin(s.latchAngle) * 1.15;
    s.heading = Math.atan2(ship.x - s.x, -(ship.z - s.z));
    ship.hull -= SHIP.hullDrain * dt;
  }

  #kill(s, game, rewarded) {
    if (s.state === 'latched') this.#unlatch(s);
    s.state = 'dying';
    s.hp = 0;
    s.lit = 1;
    game.onShadeGone(s, rewarded);
  }

  #draw() {
    const { _m: m, _q: q, _s: sc, _p: p, _up: up } = this;
    const idx = { wisp: 0, flicker: 0, brute: 0 };
    this.eyes.begin();
    for (const s of this.list) {
      const mesh = this.meshes[s.type];
      const i = idx[s.type]++;
      q.setFromAxisAngle(up, -s.heading);
      const grow = s.state === 'dying' ? 1 + (1 - s.fade) * 0.35 : 1;
      const breathe = 1 + Math.sin(s.age * 4 + s.seed * 7) * 0.04;
      sc.setScalar(grow * breathe);
      p.set(s.x, s.y, s.z);
      m.compose(p, q, sc);
      mesh.setMatrixAt(i, m);
      const geo = mesh.geometry.attributes;
      geo.aBurn.array[i] = 1 - Math.max(0, s.hp) / s.maxHp;
      geo.aLit.array[i] = s.lit;
      geo.aSeed.array[i] = s.seed;
      geo.aFade.array[i] = Math.max(0, s.fade);

      const kind = KINDS[s.type];
      const [ex, ey, ez] = kind.eyes;
      const c = Math.cos(s.heading);
      const sn = Math.sin(s.heading);
      const blink = s.type === 'flicker' && Math.sin(s.age * 9 + s.seed * 30) > 0.92 ? 0.1 : 1;
      DIM.copy(EYE_COLORS[s.type]).multiplyScalar(Math.max(0, s.fade) * blink * (1 + s.lit * 0.6));
      for (const side of [-1, 1]) {
        // local (x, z) -> world, forward is -z rotated by heading
        const lx = side * ex;
        const wx = s.x + lx * c - ez * sn;
        const wz = s.z + lx * sn + ez * c;
        this.eyes.add(wx, s.y + ey * grow, wz, DIM, kind.eyeSize);
      }
    }
    for (const [type, mesh] of Object.entries(this.meshes)) {
      mesh.count = idx[type];
      mesh.instanceMatrix.needsUpdate = true;
      const a = mesh.geometry.attributes;
      a.aBurn.needsUpdate = a.aLit.needsUpdate = a.aSeed.needsUpdate = a.aFade.needsUpdate = true;
    }
    this.eyes.end();
  }
}
