// GPU rain: thousands of streaks that catch fire inside the beam.
import * as THREE from 'three';
import { env } from './env.js';
import { COLORS } from '../config.js';

const vertexShader = /* glsl */ `
attribute float aEnd;
uniform vec3 uOrigin;
uniform vec3 uBox;
uniform vec3 uVel;
uniform vec3 uOffset;
uniform mat4 uBeamInv[2];
uniform vec2 uBeamPower;
varying float vAlpha;
varying float vLit;
void main() {
  vec3 head = uOrigin + mod(position * uBox + uOffset, uBox);
  vec3 p = head - uVel * 0.03 * aEnd;
  float lit = 0.0;
  for (int i = 0; i < 2; i++) {
    vec4 b = uBeamInv[i] * vec4(head, 1.0);
    float inside = step(0.02, b.z) * step(b.z, 1.0) * (1.0 - smoothstep(0.7 * b.z, b.z, length(b.xy)));
    lit += inside * uBeamPower[i] * (1.0 - b.z * 0.55);
  }
  vec4 mv = modelViewMatrix * vec4(p, 1.0);
  float d = -mv.z;
  vLit = lit;
  vAlpha = (1.0 - aEnd) * smoothstep(4.0, 12.0, d) * (1.0 - smoothstep(70.0, 130.0, d));
  gl_Position = projectionMatrix * mv;
}`;

const fragmentShader = /* glsl */ `
uniform float uFlash;
uniform float uDawn;
uniform vec3 uBeamColor;
varying float vAlpha;
varying float vLit;
void main() {
  vec3 col = vec3(0.05, 0.06, 0.08) * (1.0 + uFlash * 6.0 + uDawn * 5.0) + uBeamColor * vLit * 1.6;
  gl_FragColor = vec4(col, vAlpha * (0.35 + vLit));
}`;

const ORIGIN = new THREE.Vector3(-60, -1, -75);
const BOX = new THREE.Vector3(120, 48, 125);

/** @param {number} count maximum number of drops */
export function createRain(count) {
  const geo = new THREE.BufferGeometry();
  const pos = new Float32Array(count * 6);
  const end = new Float32Array(count * 2);
  for (let i = 0; i < count; i++) {
    const x = Math.random();
    const y = Math.random();
    const z = Math.random();
    pos.set([x, y, z, x, y, z], i * 6);
    end[i * 2 + 1] = 1;
  }
  geo.setAttribute('position', new THREE.BufferAttribute(pos, 3));
  geo.setAttribute('aEnd', new THREE.BufferAttribute(end, 1));

  const uniforms = {
    uFlash: env.uFlash,
    uDawn: env.uDawn,
    uOrigin: { value: ORIGIN },
    uBox: { value: BOX },
    uVel: { value: new THREE.Vector3(6, -34, 2.5) },
    uOffset: { value: new THREE.Vector3() },
    uBeamInv: { value: [new THREE.Matrix4(), new THREE.Matrix4()] },
    uBeamPower: { value: new THREE.Vector2() },
    uBeamColor: { value: new THREE.Color(COLORS.beam) },
  };
  const mesh = new THREE.LineSegments(
    geo,
    new THREE.ShaderMaterial({ uniforms, vertexShader, fragmentShader, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending }),
  );
  mesh.frustumCulled = false;

  const offset = uniforms.uOffset.value;
  const vel = uniforms.uVel.value;
  return {
    mesh,
    uniforms,
    /** Show only the first n drops (quality / dawn). */
    setCount(n) {
      geo.setDrawRange(0, Math.min(n, count) * 2);
    },
    update(dt) {
      // keep the offset wrapped on the CPU so float precision never degrades
      offset.set(
        THREE.MathUtils.euclideanModulo(offset.x + vel.x * dt, BOX.x),
        THREE.MathUtils.euclideanModulo(offset.y + vel.y * dt, BOX.y),
        THREE.MathUtils.euclideanModulo(offset.z + vel.z * dt, BOX.z),
      );
    },
  };
}
