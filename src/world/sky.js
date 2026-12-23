// Storm sky dome, lightning and the night-to-dawn palette.
import * as THREE from 'three';
import { env, PALETTE } from './env.js';
import { NOISE } from './glsl.js';

const vertexShader = /* glsl */ `
varying vec3 vDir;
void main() {
  vDir = position;
  vec4 p = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
  gl_Position = p.xyww;
}`;

const fragmentShader = /* glsl */ `
uniform float uTime;
uniform float uFlash;
uniform float uDawn;
uniform vec3 uFlashDir;
uniform vec3 uZenith;
uniform vec3 uFogColor;
uniform vec3 uSunDir;
uniform vec3 uSunColor;
uniform vec3 uCloudDark;
uniform vec3 uCloudLit;
varying vec3 vDir;
${NOISE}
void main() {
  vec3 d = normalize(vDir);
  float h = d.y;
  vec3 col = mix(uFogColor, uZenith, smoothstep(0.0, 0.5, h));
  vec2 cp = d.xz / (max(h, 0.0) + 0.09) * 0.75 + vec2(uTime * 0.012, -uTime * 0.03);
  float c = fbm(cp);
  float c2 = fbm(cp * 2.1 + vec2(13.0, 7.0) - uTime * 0.02);
  float cover = smoothstep(0.32, 0.72, c * 0.75 + c2 * 0.35) * (1.0 - 0.45 * uDawn);
  vec3 cloud = mix(uCloudDark, uCloudLit, smoothstep(0.35, 0.85, c2) * 0.8 + 0.2 * c);
  float fl = uFlash * (0.2 + 3.0 * pow(max(dot(d, uFlashDir), 0.0), 10.0));
  cloud += vec3(0.55, 0.6, 0.8) * fl * (0.35 + cover * 0.65) * (0.6 + c2);
  float sd = max(dot(d, uSunDir), 0.0);
  col += uSunColor * (pow(sd, 900.0) * 40.0 + pow(sd, 24.0) * 1.2 + pow(sd, 4.0) * 0.35) * uDawn;
  cloud += uSunColor * pow(sd, 6.0) * uDawn * 1.4;
  col = mix(col, cloud, cover * smoothstep(-0.02, 0.15, h) * 0.97);
  col += vec3(0.35, 0.4, 0.55) * uFlash * 0.08;
  col = mix(col, uFogColor, 1.0 - smoothstep(-0.01, 0.09, h));
  gl_FragColor = vec4(col, 1.0);
}`;

const MAX_BOLT_VERTS = 720;

function boltPath(rand, top, bottom) {
  let pts = [top, bottom];
  for (let depth = 0; depth < 6; depth++) {
    const next = [pts[0]];
    for (let i = 1; i < pts.length; i++) {
      const a = pts[i - 1];
      const b = pts[i];
      const len = a.distanceTo(b);
      const mid = a.clone().lerp(b, 0.5);
      mid.x += (rand() - 0.5) * len * 0.45;
      mid.z += (rand() - 0.5) * len * 0.15;
      next.push(mid, b);
    }
    pts = next;
  }
  return pts;
}

function writeRibbon(pos, offset, pts, width) {
  let o = offset;
  for (let i = 1; i < pts.length && o + 6 * 3 <= pos.length; i++) {
    const a = pts[i - 1];
    const b = pts[i];
    const wa = width * (1 - (i - 1) / pts.length * 0.6);
    const wb = width * (1 - i / pts.length * 0.6);
    const quad = [a.x - wa, a.y, a.z, a.x + wa, a.y, a.z, b.x + wb, b.y, b.z, a.x - wa, a.y, a.z, b.x + wb, b.y, b.z, b.x - wb, b.y, b.z];
    pos.set(quad, o);
    o += quad.length;
  }
  return o;
}

export function createSky() {
  const uniforms = {
    uTime: env.uTime,
    uFlash: env.uFlash,
    uDawn: env.uDawn,
    uFogColor: env.uFogColor,
    uFlashDir: { value: new THREE.Vector3(0, 0.3, -1).normalize() },
    uZenith: { value: new THREE.Color() },
    uSunDir: { value: PALETTE.sunDir },
    uSunColor: { value: PALETTE.sunColor },
    uCloudDark: { value: new THREE.Color() },
    uCloudLit: { value: new THREE.Color() },
  };
  const dome = new THREE.Mesh(
    new THREE.SphereGeometry(500, 48, 24),
    new THREE.ShaderMaterial({ uniforms, vertexShader, fragmentShader, side: THREE.BackSide, depthWrite: false }),
  );
  dome.frustumCulled = false;
  dome.renderOrder = -2;

  const boltGeo = new THREE.BufferGeometry();
  const boltPos = new Float32Array(MAX_BOLT_VERTS * 3);
  boltGeo.setAttribute('position', new THREE.BufferAttribute(boltPos, 3));
  const boltMat = new THREE.MeshBasicMaterial({
    color: new THREE.Color(4, 4.4, 6),
    transparent: true,
    opacity: 0,
    blending: THREE.AdditiveBlending,
    depthWrite: false,
    fog: false,
    side: THREE.DoubleSide,
  });
  const bolt = new THREE.Mesh(boltGeo, boltMat);
  bolt.frustumCulled = false;

  const pulses = [];
  let clock = 0;
  let nextStrike = 4;
  const rand = Math.random;

  const sky = {
    dome,
    bolt,
    uniforms,
    flashScale: 1,
    frequency: 1,
    /** Called with (distance) when a bolt lands, for thunder. */
    onStrike: null,
    flashDir: uniforms.uFlashDir.value,

    strike(withBolt = true) {
      const x = (rand() - 0.5) * 440;
      const z = -230 - rand() * 140;
      const peak = 0.75 + rand() * 0.5;
      pulses.length = 0;
      pulses.push({ t: clock, p: peak }, { t: clock + 0.07 + rand() * 0.05, p: peak * 0.45 });
      if (rand() < 0.6) pulses.push({ t: clock + 0.18 + rand() * 0.1, p: peak * 0.8 });
      uniforms.uFlashDir.value.set(x, 120, z).normalize();
      if (withBolt) {
        const pts = boltPath(rand, new THREE.Vector3(x, 170, z), new THREE.Vector3(x + (rand() - 0.5) * 60, -2, z + 10));
        let o = writeRibbon(boltPos, 0, pts, 0.9);
        const branchFrom = pts[Math.floor(pts.length * (0.25 + rand() * 0.3))];
        const branch = boltPath(rand, branchFrom, branchFrom.clone().add(new THREE.Vector3((rand() - 0.5) * 70, -50 - rand() * 40, 0)));
        o = writeRibbon(boltPos, o, branch.slice(0, 40), 0.5);
        boltGeo.setDrawRange(0, o / 3);
        boltGeo.attributes.position.needsUpdate = true;
      } else {
        boltGeo.setDrawRange(0, 0);
      }
      sky.onStrike?.(Math.hypot(x, z) * (withBolt ? 1 : 1.6), peak);
    },

    update(dt, camera) {
      clock += dt;
      nextStrike -= dt * sky.frequency;
      if (nextStrike <= 0) {
        sky.strike(rand() < 0.7);
        nextStrike = 6 + rand() * 11;
      }
      let f = 0;
      for (const p of pulses) if (clock >= p.t) f += p.p * Math.exp(-(clock - p.t) * 16);
      env.uFlash.value = f * sky.flashScale;
      boltMat.opacity = Math.min(1, f * 1.4) * Math.max(0.35, sky.flashScale);
      dome.position.copy(camera.position);
    },

    /** Blend the whole scene between night (0) and dawn (1). */
    applyPalette(dawn, scene, hemi, key, ocean) {
      const { night, dawn: day } = PALETTE;
      const k = THREE.MathUtils.smoothstep(dawn, 0, 1);
      env.uDawn.value = k;
      env.uFogColor.value.lerpColors(night.fog, day.fog, k);
      env.uFogDensity.value = THREE.MathUtils.lerp(0.0088, 0.0046, k);
      scene.fog.color.copy(env.uFogColor.value);
      scene.fog.density = env.uFogDensity.value;
      uniforms.uZenith.value.lerpColors(night.zenith, day.zenith, k);
      uniforms.uCloudDark.value.lerpColors(night.cloudDark, day.cloudDark, k);
      uniforms.uCloudLit.value.lerpColors(night.cloudLit, day.cloudLit, k);
      hemi.color.lerpColors(night.hemiSky, day.hemiSky, k);
      hemi.groundColor.lerpColors(night.hemiGround, day.hemiGround, k);
      hemi.intensity = THREE.MathUtils.lerp(night.hemi, day.hemi, k);
      key.color.lerpColors(night.key, day.key, k);
      key.intensity = THREE.MathUtils.lerp(night.keyIntensity, day.keyIntensity, k);
      key.position.lerpVectors(PALETTE.moonDir, PALETTE.sunDir, k).multiplyScalar(100);
      const u = ocean.uniforms;
      u.uDeep.value.lerpColors(night.deep, day.deep, k);
      u.uSkyLow.value.copy(env.uFogColor.value).multiplyScalar(1.25);
      u.uSkyHigh.value.copy(uniforms.uCloudLit.value).multiplyScalar(0.6).lerp(uniforms.uZenith.value, 0.4);
    },
  };
  return sky;
}
