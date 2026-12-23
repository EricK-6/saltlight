// Pooled CPU particles drawn as one Points object: embers, sparks, smoke, spray.
import * as THREE from 'three';
import { env } from '../world/env.js';

const vertexShader = /* glsl */ `
attribute float aSize;
attribute float aAlpha;
attribute vec3 aColor;
uniform float uScale;
uniform float uFogDensity;
varying float vAlpha;
varying vec3 vColor;
void main() {
  vec4 mv = modelViewMatrix * vec4(position, 1.0);
  float d = -mv.z;
  vAlpha = aAlpha * exp(-uFogDensity * uFogDensity * d * d);
  vColor = aColor;
  gl_PointSize = aSize * uScale / max(d, 0.1);
  gl_Position = projectionMatrix * mv;
}`;

const fragmentShader = /* glsl */ `
varying float vAlpha;
varying vec3 vColor;
void main() {
  vec2 c = gl_PointCoord - 0.5;
  float a = smoothstep(0.5, 0.0, length(c)) * vAlpha;
  if (a < 0.003) discard;
  gl_FragColor = vec4(vColor, a);
}`;

export class Particles {
  /** @param {number} max @param {THREE.Blending} blending */
  constructor(max, blending = THREE.AdditiveBlending) {
    this.max = max;
    this.count = 0;
    this.pos = new Float32Array(max * 3);
    this.vel = new Float32Array(max * 3);
    this.col = new Float32Array(max * 3);
    this.size = new Float32Array(max);
    this.alpha = new Float32Array(max);
    // per particle: life, maxLife, baseAlpha, drag, gravity, grow
    this.meta = new Float32Array(max * 6);

    const geo = new THREE.BufferGeometry();
    this.attrPos = new THREE.BufferAttribute(this.pos, 3).setUsage(THREE.DynamicDrawUsage);
    this.attrCol = new THREE.BufferAttribute(this.col, 3).setUsage(THREE.DynamicDrawUsage);
    this.attrSize = new THREE.BufferAttribute(this.size, 1).setUsage(THREE.DynamicDrawUsage);
    this.attrAlpha = new THREE.BufferAttribute(this.alpha, 1).setUsage(THREE.DynamicDrawUsage);
    geo.setAttribute('position', this.attrPos);
    geo.setAttribute('aColor', this.attrCol);
    geo.setAttribute('aSize', this.attrSize);
    geo.setAttribute('aAlpha', this.attrAlpha);
    geo.setDrawRange(0, 0);
    this.uniforms = { uScale: { value: 400 }, uFogDensity: env.uFogDensity };
    this.points = new THREE.Points(
      geo,
      new THREE.ShaderMaterial({ uniforms: this.uniforms, vertexShader, fragmentShader, transparent: true, depthWrite: false, blending }),
    );
    this.points.frustumCulled = false;
    this.points.renderOrder = 4;
  }

  /**
   * Position, velocity and linear colour (may exceed 1 to bloom), then options.
   * @param {{life:number, size:number, alpha?:number, drag?:number, gravity?:number, grow?:number}} o
   */
  emit(px, py, pz, vx, vy, vz, r, g, b, o) {
    if (this.count >= this.max) return;
    const i = this.count++;
    const v = i * 3;
    const m = i * 6;
    const { pos, vel, col, meta } = this;
    pos[v] = px; pos[v + 1] = py; pos[v + 2] = pz;
    vel[v] = vx; vel[v + 1] = vy; vel[v + 2] = vz;
    col[v] = r; col[v + 1] = g; col[v + 2] = b;
    this.size[i] = o.size;
    this.alpha[i] = 0;
    meta[m] = o.life; meta[m + 1] = o.life; meta[m + 2] = o.alpha ?? 1;
    meta[m + 3] = o.drag ?? 0; meta[m + 4] = o.gravity ?? 0; meta[m + 5] = o.grow ?? 0;
  }

  /** A spherical burst of `n` particles. */
  burst(x, y, z, n, speed, color, o) {
    for (let k = 0; k < n; k++) {
      const u = Math.random() * 2 - 1;
      const a = Math.random() * Math.PI * 2;
      const s = Math.sqrt(1 - u * u);
      const sp = speed * (0.35 + Math.random() * 0.65);
      const j = 0.75 + Math.random() * 0.5;
      this.emit(x, y, z, Math.cos(a) * s * sp, Math.abs(u) * sp * (o.up ?? 1), Math.sin(a) * s * sp, color.r * j, color.g * j, color.b * j, {
        ...o,
        life: o.life * (0.6 + Math.random() * 0.6),
        size: o.size * (0.6 + Math.random() * 0.8),
      });
    }
  }

  update(dt) {
    const { pos, vel, size, alpha, meta } = this;
    let i = 0;
    while (i < this.count) {
      const m = i * 6;
      meta[m] -= dt;
      if (meta[m] <= 0) {
        this.#remove(i);
        continue;
      }
      const t = meta[m] / meta[m + 1]; // 1 -> 0 over the particle's life
      const drag = Math.max(0, 1 - meta[m + 3] * dt);
      const v = i * 3;
      vel[v] *= drag;
      vel[v + 1] = vel[v + 1] * drag - meta[m + 4] * dt;
      vel[v + 2] *= drag;
      pos[v] += vel[v] * dt;
      pos[v + 1] += vel[v + 1] * dt;
      pos[v + 2] += vel[v + 2] * dt;
      size[i] += meta[m + 5] * dt;
      alpha[i] = meta[m + 2] * Math.min(1, t * 2.5) * Math.min(1, (1 - t) * 12);
      i++;
    }
    const geo = this.points.geometry;
    geo.setDrawRange(0, this.count);
    for (const a of [this.attrPos, this.attrCol, this.attrSize, this.attrAlpha]) {
      a.clearUpdateRanges();
      a.addUpdateRange(0, this.count * a.itemSize);
      a.needsUpdate = true;
    }
  }

  #remove(i) {
    const last = --this.count;
    if (i === last) return;
    this.pos.copyWithin(i * 3, last * 3, last * 3 + 3);
    this.vel.copyWithin(i * 3, last * 3, last * 3 + 3);
    this.col.copyWithin(i * 3, last * 3, last * 3 + 3);
    this.size[i] = this.size[last];
    this.alpha[i] = this.alpha[last];
    this.meta.copyWithin(i * 6, last * 6, last * 6 + 6);
  }

  clear() {
    this.count = 0;
  }
}
