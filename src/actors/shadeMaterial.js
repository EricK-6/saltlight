// Shader for the Gloam: void-black bodies with a cold rim, ember cracks when lit, noise dissolve.
import * as THREE from 'three';
import { env } from '../world/env.js';
import { NOISE, FOG } from '../world/glsl.js';

const vertexShader = /* glsl */ `
attribute float aBurn;
attribute float aLit;
attribute float aSeed;
attribute float aFade;
uniform float uTime;
uniform float uWobble;
uniform float uTail;
uniform float uFlap;
varying vec3 vN;
varying vec3 vView;
varying vec3 vObj;
varying float vBurn;
varying float vLit;
varying float vSeed;
varying float vFade;
void main() {
  vec3 p = position;
  float t = uTime + aSeed * 17.0;
  p += normal * (sin(p.y * 4.0 + t * 3.1) * 0.07 + sin(p.x * 5.0 - t * 2.3) * 0.05) * uWobble;
  p.x += sin(t * 4.0 + p.z * 2.2) * max(p.z, 0.0) * 0.28 * uTail;
  p.y += sin(t * 15.0) * abs(p.x) * 0.45 * uFlap;
  vec4 wp = modelMatrix * instanceMatrix * vec4(p, 1.0);
  vN = normalize(mat3(modelMatrix) * mat3(instanceMatrix) * normal);
  vView = cameraPosition - wp.xyz;
  vObj = position;
  vBurn = aBurn;
  vLit = aLit;
  vSeed = aSeed;
  vFade = aFade;
  gl_Position = projectionMatrix * viewMatrix * wp;
}`;

const fragmentShader = /* glsl */ `
uniform float uTime;
uniform float uFlash;
uniform vec3 uRim;
uniform vec3 uEmber;
varying vec3 vN;
varying vec3 vView;
varying vec3 vObj;
varying float vBurn;
varying float vLit;
varying float vSeed;
varying float vFade;
${NOISE}
${FOG}
void main() {
  float n = vnoise3(vObj * 3.2 + vec3(0.0, uTime * 0.9, vSeed * 10.0));
  float edge = vFade * 1.08;
  if (n > edge) discard;
  vec3 N = normalize(vN);
  float dist = length(vView);
  vec3 V = vView / dist;
  float fr = pow(1.0 - abs(dot(N, V)), 2.2);
  vec3 col = vec3(0.004, 0.004, 0.007);
  col += uRim * fr * (0.75 + 0.35 * sin(uTime * 2.0 + vSeed * 6.0));
  float cracks = smoothstep(0.55, 0.8, vnoise3(vObj * 5.0 + vec3(0.0, -uTime * 1.6, vSeed * 3.0)));
  vec3 burn = uEmber * (fr * 1.6 + cracks * (0.6 + 2.5 * vBurn));
  col = mix(col, burn, vLit);
  col += uEmber * smoothstep(edge - 0.12, edge, n) * 3.0 * step(vFade, 0.999);
  col += uFlash * vec3(0.04, 0.045, 0.06);
  gl_FragColor = vec4(applyFog(col, dist), 1.0);
}`;

/**
 * @param {{rim: string, ember?: string, rimBoost?: number, wobble?: number, tail?: number, flap?: number}} o
 */
export function createShadeMaterial(o) {
  return new THREE.ShaderMaterial({
    uniforms: {
      uTime: env.uTime,
      uFlash: env.uFlash,
      uFogColor: env.uFogColor,
      uFogDensity: env.uFogDensity,
      uRim: { value: new THREE.Color(o.rim).multiplyScalar(o.rimBoost ?? 1) },
      uEmber: { value: new THREE.Color(o.ember ?? '#ff7a2e').multiplyScalar(1.4) },
      uWobble: { value: o.wobble ?? 1 },
      uTail: { value: o.tail ?? 0 },
      uFlap: { value: o.flap ?? 0 },
    },
    vertexShader,
    fragmentShader,
  });
}

/** Give an instanced geometry its per-shade attributes. */
export function addShadeAttributes(geo, max) {
  for (const name of ['aBurn', 'aLit', 'aSeed', 'aFade']) {
    geo.setAttribute(name, new THREE.InstancedBufferAttribute(new Float32Array(max), 1).setUsage(THREE.DynamicDrawUsage));
  }
  return geo;
}

const eyeVertex = /* glsl */ `
attribute float aSize;
attribute vec3 aColor;
uniform float uScale;
uniform float uFogDensity;
varying vec3 vColor;
void main() {
  vec4 mv = modelViewMatrix * vec4(position, 1.0);
  float d = -mv.z;
  vColor = aColor * exp(-uFogDensity * uFogDensity * d * d * 0.6);
  gl_PointSize = aSize * uScale / max(d, 0.1);
  gl_Position = projectionMatrix * mv;
}`;

const eyeFragment = /* glsl */ `
varying vec3 vColor;
void main() {
  float d = length(gl_PointCoord - 0.5);
  float halo = smoothstep(0.5, 0.05, d);
  float core = smoothstep(0.16, 0.0, d);
  gl_FragColor = vec4(vColor * (halo * 0.5 + core * 2.2), halo);
}`;

/** Glowing eyes for up to `max` points, rewritten every frame. */
export function createEyes(max) {
  const geo = new THREE.BufferGeometry();
  const pos = new THREE.BufferAttribute(new Float32Array(max * 3), 3).setUsage(THREE.DynamicDrawUsage);
  const col = new THREE.BufferAttribute(new Float32Array(max * 3), 3).setUsage(THREE.DynamicDrawUsage);
  const size = new THREE.BufferAttribute(new Float32Array(max), 1).setUsage(THREE.DynamicDrawUsage);
  geo.setAttribute('position', pos);
  geo.setAttribute('aColor', col);
  geo.setAttribute('aSize', size);
  geo.setDrawRange(0, 0);
  const uniforms = { uScale: { value: 400 }, uFogDensity: env.uFogDensity };
  const points = new THREE.Points(
    geo,
    new THREE.ShaderMaterial({ uniforms, vertexShader: eyeVertex, fragmentShader: eyeFragment, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending }),
  );
  points.frustumCulled = false;
  points.renderOrder = 4;
  let n = 0;
  return {
    points,
    uniforms,
    begin() {
      n = 0;
    },
    add(x, y, z, c, s) {
      if (n >= max) return;
      pos.setXYZ(n, x, y, z);
      col.setXYZ(n, c.r, c.g, c.b);
      size.setX(n, s);
      n++;
    },
    end() {
      geo.setDrawRange(0, n);
      pos.needsUpdate = col.needsUpdate = size.needsUpdate = true;
    },
  };
}
