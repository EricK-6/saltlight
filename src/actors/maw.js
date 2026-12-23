// The Maw: a vast angler-thing that rises on every fifth night. Burn its lure to sink it.
import * as THREE from 'three';
import { mergeGeometries } from 'three/addons/utils/BufferGeometryUtils.js';
import { BOSS, ISLAND } from '../config.js';
import { yawTo } from '../logic/beam.js';
import { waveHeight } from '../logic/waves.js';
import { createShadeMaterial, addShadeAttributes } from './shadeMaterial.js';
import { glowSprite } from '../world/island.js';

const HOLD_TIME = 32;

function skullGeometry() {
  const g = new THREE.SphereGeometry(1, 32, 20);
  const p = g.attributes.position;
  for (let i = 0; i < p.count; i++) {
    let x = p.getX(i);
    let y = p.getY(i);
    let z = p.getZ(i);
    if (y < 0) y *= 0.28;
    const ridge = Math.sin(x * 9) * 0.04 + Math.sin(z * 7 + x * 3) * 0.05;
    x *= 6.2;
    y = y * 3.3 + ridge * 3 + 1.25;
    z *= 7.6;
    if (z < -3) y += (z + 3) * -0.12;
    p.setXYZ(i, x, y, z);
  }
  g.deleteAttribute('uv');
  g.computeVertexNormals();
  return g;
}

function jawGeometry() {
  const g = new THREE.SphereGeometry(1, 32, 12, 0, Math.PI * 2, Math.PI / 2, Math.PI / 2);
  g.scale(5.7, 2.4, 7.1);
  g.translate(0, 0, -5.6);
  g.deleteAttribute('uv');
  return g;
}

function teethGeometry(rx, rz, y, down, count) {
  const parts = [];
  for (let i = 0; i < count; i++) {
    const a = Math.PI * (0.12 + (0.76 * i) / (count - 1));
    const len = 0.9 + Math.sin(i * 2.7) * 0.35 + (i % 3 === 0 ? 0.5 : 0);
    const c = new THREE.ConeGeometry(0.22, len, 5);
    if (down) c.rotateX(Math.PI);
    c.translate(-Math.cos(a) * rx, y + (down ? -len / 2 : len / 2), -Math.sin(a) * rz);
    parts.push(c.toNonIndexed());
  }
  const g = mergeGeometries(parts);
  g.deleteAttribute('uv');
  return g;
}

function humpGeometry() {
  const g = new THREE.TorusGeometry(2.6, 0.95, 10, 22, Math.PI);
  g.deleteAttribute('uv');
  return g;
}

const instanced = (geo, mat) => {
  const m = new THREE.InstancedMesh(addShadeAttributes(geo, 1), mat, 1);
  m.setMatrixAt(0, new THREE.Matrix4());
  m.geometry.attributes.aFade.array[0] = 1;
  m.geometry.attributes.aSeed.array[0] = Math.random();
  m.frustumCulled = false;
  return m;
};

export class Maw {
  constructor(scene, fx) {
    this.fx = fx;
    this.group = new THREE.Group();
    this.group.visible = false;
    scene.add(this.group);
    const mat = createShadeMaterial({ rim: '#5fe0ff', rimBoost: 0.7, wobble: 0.15 });
    this.parts = [];
    const add = (mesh, parent = this.group) => {
      parent.add(mesh);
      this.parts.push(mesh);
      return mesh;
    };
    add(instanced(skullGeometry(), mat));
    this.jaw = new THREE.Group();
    this.jaw.position.set(0, 1.3, 5.6);
    this.group.add(this.jaw);
    add(instanced(jawGeometry(), mat), this.jaw);
    for (const [z, s] of [[13, 1], [21, 0.75]]) {
      const hump = add(instanced(humpGeometry(), mat));
      hump.position.set(0, -0.6, z);
      hump.scale.setScalar(s);
      hump.rotation.y = Math.PI / 2;
    }

    const bone = new THREE.MeshStandardMaterial({ color: '#cbbf9f', roughness: 0.55 });
    this.group.add(new THREE.Mesh(teethGeometry(5.4, 6.9, 1.35, true, 15), bone));
    const lower = new THREE.Mesh(teethGeometry(5.0, 6.4, 0.1, false, 14), bone);
    lower.position.z = -5.6;
    this.jaw.add(lower);

    const gulletMat = new THREE.MeshBasicMaterial({ color: new THREE.Color('#38d6ff').multiplyScalar(2) });
    this.gullet = new THREE.Mesh(new THREE.SphereGeometry(1.8, 16, 12), gulletMat);
    this.gullet.position.set(0, 1.0, -3);
    this.group.add(this.gullet);

    const curve = new THREE.CatmullRomCurve3([
      new THREE.Vector3(0, 4.2, -2),
      new THREE.Vector3(0, 8.2, -4.5),
      new THREE.Vector3(0, 9.6, -8.5),
      new THREE.Vector3(0, 8.0, -11),
    ]);
    add(instanced(new THREE.TubeGeometry(curve, 24, 0.22, 6), mat));
    this.lureLocal = new THREE.Vector3(0, 7.6, -11.2);
    this.lureMat = new THREE.MeshBasicMaterial({ color: new THREE.Color('#a8f4ff').multiplyScalar(4) });
    this.lure = new THREE.Mesh(new THREE.SphereGeometry(0.85, 16, 12), this.lureMat);
    this.lure.position.copy(this.lureLocal);
    this.lureGlow = glowSprite(new THREE.Color('#7fe8ff').multiplyScalar(2.5), 9, 0.9);
    this.lureGlow.position.copy(this.lureLocal);
    this.group.add(this.lure, this.lureGlow);

    this.active = false;
    this.state = 'idle';
    this.lurePos = new THREE.Vector3();
    this._lit = new THREE.Color();
  }

  get alive() {
    return this.active && this.state !== 'dying';
  }

  spawn(x, z, index) {
    Object.assign(this, {
      active: true,
      state: 'rise',
      x,
      z,
      t: 0,
      hp: BOSS.hp + BOSS.hpPerBoss * index,
      maxHp: BOSS.hp + BOSS.hpPerBoss * index,
      lit: 0,
      spit: BOSS.spitEvery,
      hold: 0,
      open: 0,
    });
    this.heading = yawTo(x, z, ISLAND.x, ISLAND.z);
    this.group.visible = true;
  }

  hide() {
    this.active = false;
    this.state = 'idle';
    this.group.visible = false;
  }

  update(dt, game) {
    if (!this.active) return;
    this.t += dt;
    const toIsland = Math.hypot(this.x - ISLAND.x, this.z - ISLAND.z);
    const speedTo = (speed, sign = 1) => {
      const k = (sign * speed * dt) / (toIsland || 1);
      this.x += (ISLAND.x - this.x) * k;
      this.z += (ISLAND.z - this.z) * k;
    };
    let rise = 1;
    let wantOpen = 0;

    switch (this.state) {
      case 'rise':
        rise = Math.min(1, this.t / 4);
        if (Math.random() < dt * 40) this.#splash(7);
        if (rise >= 1) this.state = 'advance';
        break;
      case 'advance':
        speedTo(BOSS.speed);
        if (toIsland <= BOSS.stopAt) this.state = 'hold';
        break;
      case 'hold':
        this.hold += dt;
        this.spit -= dt;
        wantOpen = this.spit < 1.2 ? 1 : 0;
        if (this.spit <= 0) {
          this.spit = BOSS.spitEvery;
          game.onMawSpit(this.#mouthPoint(), 2 + Math.min(3, Math.floor(game.night / 5)));
        }
        if (this.hold > HOLD_TIME) {
          this.state = 'lunge';
          game.onMawRoar();
        }
        break;
      case 'lunge':
        wantOpen = 1;
        speedTo(2.6);
        if (toIsland < 15) {
          game.onMawBite();
          this.state = 'retreat';
        }
        break;
      case 'retreat':
        speedTo(3.2, -1);
        if (toIsland >= BOSS.stopAt + 8) {
          this.state = 'hold';
          this.hold = 0;
        }
        break;
      case 'dying':
        rise = Math.max(0, 1 - this.t / 4.5);
        if (Math.random() < dt * 50) this.#embers();
        if (this.t > 4.5) this.hide();
        break;
      default:
        break;
    }

    this.open += (wantOpen - this.open) * Math.min(1, dt * 3);
    this.#place(game, rise);
    if (this.state !== 'dying') this.#takeDamage(dt, game);
    this.#paint();
  }

  #place(game, rise) {
    const g = this.group;
    const sea = waveHeight(this.x, this.z, game.time, game.storm);
    g.position.set(this.x, sea * 0.5 - 9 * (1 - rise) + Math.sin(this.t * 0.7) * 0.4, this.z);
    g.rotation.set(Math.sin(this.t * 0.5) * 0.03, -this.heading + Math.sin(this.t * 0.3) * 0.05, Math.sin(this.t * 0.6) * 0.04);
    this.jaw.rotation.x = this.open * 0.55 + Math.sin(this.t * 1.3) * 0.03;
    g.updateMatrixWorld(true);
    this.lurePos.copy(this.lureLocal).applyMatrix4(g.matrixWorld);
    this.lure.position.y = this.lureLocal.y + Math.sin(this.t * 1.7) * 0.3;
  }

  #mouthPoint() {
    return new THREE.Vector3(0, 1.0, -9).applyMatrix4(this.group.matrixWorld);
  }

  #takeDamage(dt, game) {
    const beam = game.lightAt(this.lurePos.x, this.lurePos.z, 2.8);
    const flare = game.flares.damageAt(this.lurePos.x, this.lurePos.z).dps;
    const lit = beam > 0 || flare > 0;
    this.lit += ((lit ? 1 : 0) - this.lit) * Math.min(1, dt * 6);
    if (!lit) return;
    this.hp -= (beam * game.stats.dps + flare) * dt;
    game.burning += beam * 2;
    if (Math.random() < dt * 25) this.#embers(this.lurePos);
    if (this.hp <= 0) {
      this.state = 'dying';
      this.t = 0;
      game.onMawSlain(this);
    }
  }

  #paint() {
    const pulse = 0.75 + 0.25 * Math.sin(this.t * 3.1);
    this._lit.set('#a8f4ff').lerp(new THREE.Color('#ff8a3d'), this.lit).multiplyScalar(4 * pulse);
    this.lureMat.color.copy(this._lit);
    this.lureGlow.scale.setScalar(8 + this.lit * 6 + pulse * 2);
    this.gullet.material.color.setRGB(0.25, 1.2, 2.2).multiplyScalar(0.25 + this.open * 1.6 * pulse);
    const fade = this.state === 'dying' ? Math.max(0, 1 - this.t / 4.5) : 1;
    for (const m of this.parts) {
      const a = m.geometry.attributes;
      a.aLit.array[0] = this.state === 'dying' ? 1 : this.lit * 0.6;
      a.aBurn.array[0] = 1 - Math.max(0, this.hp) / this.maxHp;
      a.aFade.array[0] = fade;
      a.aLit.needsUpdate = a.aBurn.needsUpdate = a.aFade.needsUpdate = true;
    }
  }

  #splash(spread) {
    const a = Math.random() * Math.PI * 2;
    const r = Math.random() * spread;
    this.fx.spray.emit(this.x + Math.cos(a) * r, 0.5, this.z + Math.sin(a) * r, Math.cos(a) * 2, 6 + Math.random() * 5, Math.sin(a) * 2, 0.25, 0.3, 0.35, {
      life: 1.4,
      size: 1.4,
      gravity: 9,
      grow: 1,
    });
  }

  #embers(at) {
    const p = at ?? this.group.position;
    this.fx.sparks.emit(p.x + (Math.random() - 0.5) * 6, p.y + 2 + Math.random() * 4, p.z + (Math.random() - 0.5) * 6, (Math.random() - 0.5) * 3, 2 + Math.random() * 3, (Math.random() - 0.5) * 3, 3, 1.2, 0.35, {
      life: 1.5,
      size: 0.5,
      gravity: -0.5,
      drag: 0.5,
    });
  }
}
