// Parachute flares: arc out from the gallery, burst, then drift down burning crimson.
import * as THREE from 'three';
import { LAMP, FLARE, COLORS } from '../config.js';
import { glowSprite } from '../world/island.js';

const COLOR = new THREE.Color(COLORS.flare);
const NONE = Object.freeze({ dps: 0, stun: 0 });

export class Flares {
  constructor(scene, fx, oceanUniforms, maxFlares = 4) {
    this.fx = fx;
    this.ocean = oceanUniforms;
    this.lights = [0, 1].map(() => {
      const l = new THREE.PointLight(COLOR, 0, 0, 1.4);
      scene.add(l);
      return l;
    });
    this.pool = Array.from({ length: maxFlares }, () => {
      const sprite = glowSprite(COLOR.clone().multiplyScalar(3), 5, 0);
      sprite.renderOrder = 6;
      scene.add(sprite);
      return { state: 'idle', sprite, x: 0, y: 0, z: 0, sx: 0, sz: 0, tx: 0, tz: 0, t: 0, power: 0 };
    });
    this._dmg = { dps: 0, stun: 0 };
    this.onBurst = null;
  }

  get active() {
    return this.pool.some((f) => f.state !== 'idle');
  }

  /** Fire toward (x, z). Returns false if every flare is already in the air. */
  launch(x, z) {
    const f = this.pool.find((p) => p.state === 'idle');
    if (!f) return false;
    Object.assign(f, { state: 'flying', t: 0, sx: LAMP.x, sz: LAMP.z, tx: x, tz: z, x: LAMP.x, y: LAMP.y - 1.6, z: LAMP.z, power: 0 });
    return true;
  }

  /** Damage per second and stun for a shade at (x, z). */
  damageAt(x, z) {
    let dps = 0;
    let stun = 0;
    for (const f of this.pool) {
      if (f.state !== 'burning') continue;
      const d = Math.hypot(x - f.x, z - f.z);
      if (d > FLARE.radius) continue;
      dps += FLARE.dps * f.power * (1 - (d / FLARE.radius) * 0.5);
      stun = Math.max(stun, f.t < 0.4 ? FLARE.stun : 0);
    }
    if (!dps) return NONE;
    this._dmg.dps = dps;
    this._dmg.stun = stun;
    return this._dmg;
  }

  /** Light reaching (x, z), so ships can see by flarelight too. */
  lightAt(x, z) {
    let l = 0;
    for (const f of this.pool) {
      if (f.state !== 'burning') continue;
      if (Math.hypot(x - f.x, z - f.z) < FLARE.radius * 1.3) l += f.power;
    }
    return l;
  }

  clear() {
    for (const f of this.pool) {
      f.state = 'idle';
      f.sprite.material.opacity = 0;
    }
  }

  update(dt) {
    const uf = this.ocean.uFlares.value;
    const burning = [];
    this.pool.forEach((f, i) => {
      f.t += dt;
      if (f.state === 'flying') this.#fly(f);
      else if (f.state === 'burning') this.#burn(f, dt);
      const on = f.state !== 'idle';
      f.sprite.position.set(f.x, f.y, f.z);
      f.sprite.material.opacity = on ? Math.min(1, f.power + 0.4) : 0;
      f.sprite.scale.setScalar(f.state === 'burning' ? 4 + f.power * 5 : 2.2);
      uf[i].set(f.x, f.y, f.z, f.state === 'burning' ? f.power * 1.6 : f.state === 'flying' ? 0.3 : 0);
      if (f.state === 'burning') burning.push(f);
    });
    burning.sort((a, b) => b.power - a.power);
    this.lights.forEach((l, i) => {
      const f = burning[i];
      l.intensity = f ? 140 * f.power : 0;
      if (f) l.position.set(f.x, f.y + 0.5, f.z);
    });
  }

  #fly(f) {
    const k = Math.min(1, f.t / FLARE.flight);
    const dist = Math.hypot(f.tx - f.sx, f.tz - f.sz);
    f.x = THREE.MathUtils.lerp(f.sx, f.tx, k);
    f.z = THREE.MathUtils.lerp(f.sz, f.tz, k);
    f.y = THREE.MathUtils.lerp(LAMP.y - 1.6, 6.5, k) + Math.sin(k * Math.PI) * (4 + dist * 0.12);
    this.fx.sparks.emit(f.x, f.y, f.z, (Math.random() - 0.5) * 1.5, -0.5, (Math.random() - 0.5) * 1.5, 2.4, 0.5, 0.6, { life: 0.5, size: 0.3, gravity: 3 });
    if (k >= 1) {
      f.state = 'burning';
      f.t = 0;
      f.power = 1;
      this.fx.sparks.burst(f.x, f.y, f.z, 60, 14, { r: 3, g: 0.7, b: 0.8 }, { life: 1.1, size: 0.4, gravity: 6, drag: 1.8 });
      this.fx.glow.burst(f.x, f.y, f.z, 6, 2, { r: 1.2, g: 0.25, b: 0.3 }, { life: 0.7, size: 6, grow: 6 });
      this.onBurst?.(f.x, f.z);
    }
  }

  #burn(f, dt) {
    const life = FLARE.life;
    f.y = Math.max(1.2, f.y - dt * 1.3);
    f.x += Math.sin(f.t * 1.3) * dt * 0.4;
    const fade = 1 - THREE.MathUtils.smoothstep(f.t, life * 0.6, life);
    f.power = fade * (0.85 + 0.15 * Math.sin(f.t * 31) * Math.sin(f.t * 17));
    if (Math.random() < dt * 30) {
      this.fx.sparks.emit(f.x, f.y - 0.2, f.z, (Math.random() - 0.5) * 2, -1.5, (Math.random() - 0.5) * 2, 2.6, 0.6, 0.7, { life: 0.8, size: 0.25, gravity: 5 });
      this.fx.smoke.emit(f.x, f.y + 0.3, f.z, (Math.random() - 0.5) * 0.4, 0.8, (Math.random() - 0.5) * 0.4, 0.09, 0.05, 0.06, { life: 2.8, size: 1.2, grow: 1.4, alpha: 0.35 });
    }
    if (f.t >= life) {
      f.state = 'idle';
      f.power = 0;
    }
  }
}
