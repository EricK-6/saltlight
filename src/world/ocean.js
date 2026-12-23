// Storm sea: Gerstner swell on the GPU, lit by the beam, lanterns and flares by hand.
import * as THREE from 'three';
import { WAVES, CREST_MAX } from '../logic/waves.js';
import { LAMP, COLORS } from '../config.js';
import { env, PALETTE } from './env.js';
import { NOISE, FOG } from './glsl.js';

export const MAX_LANTERNS = 14;
export const MAX_FLARES = 4;
export const MAX_REEFS = 24;
export const ISLAND_RADII = Object.freeze({ x: 9.6, z: 7.9 });

const vertexShader = /* glsl */ `
uniform float uTime;
uniform float uStorm;
uniform vec4 uWaveA[4]; // dir.x, dir.z, k, amplitude
uniform vec4 uWaveB[4]; // steepness, omega
varying vec3 vWorld;
varying vec3 vNormal;
varying float vCrest;
void main() {
  vec3 p = position;
  float camDist = distance(cameraPosition.xz, p.xz);
  vec3 disp = vec3(0.0);
  vec3 n = vec3(0.0, 1.0, 0.0);
  float crest = 0.0;
  for (int i = 0; i < 4; i++) {
    vec4 a = uWaveA[i];
    vec4 b = uWaveB[i];
    float wl = 6.2831853 / a.z;
    float A = a.w * uStorm * (1.0 - smoothstep(wl * 14.0, wl * 26.0, camDist));
    float ph = a.z * dot(a.xy, p.xz) - b.y * uTime;
    float s = sin(ph);
    float c = cos(ph);
    disp.x += b.x * A * a.x * c;
    disp.z += b.x * A * a.y * c;
    disp.y += A * s;
    float WA = a.z * A;
    n.x -= a.x * WA * c;
    n.z -= a.y * WA * c;
    n.y -= b.x * WA * s;
    crest += b.x * WA * s;
  }
  vec3 wp = p + disp;
  vWorld = wp;
  vNormal = n;
  vCrest = crest / max(uStorm, 0.01);
  gl_Position = projectionMatrix * viewMatrix * vec4(wp, 1.0);
}`;

const fragmentShader = /* glsl */ `
uniform float uTime;
uniform float uFlash;
uniform float uDawn;
uniform float uCrestMax;
uniform float uRain;
uniform float uLampPower;
uniform vec3 uLamp;
uniform vec4 uBeams[2];      // x, z, radius, intensity
uniform vec3 uBeamColors[2];
uniform vec4 uLanterns[${MAX_LANTERNS}]; // x, z, intensity, radius
uniform vec4 uFlares[${MAX_FLARES}];     // x, y, z, intensity
uniform vec4 uReefs[${MAX_REEFS}];       // x, z, radius
uniform int uReefCount;
uniform vec2 uIsland;
uniform vec3 uSkyLow;
uniform vec3 uSkyHigh;
uniform vec3 uSunDir;
uniform vec3 uSunColor;
uniform vec3 uDeep;
uniform vec3 uLanternColor;
uniform vec3 uFlareColor;
varying vec3 vWorld;
varying vec3 vNormal;
varying float vCrest;
${NOISE}
${FOG}

vec2 rainRipple(vec2 p, float t) {
  vec2 cell = floor(p);
  vec2 f = fract(p) - 0.5;
  float h = hash12(cell);
  float ph = fract(t * 0.9 + h);
  vec2 c = (vec2(hash12(cell + 11.7), hash12(cell + 3.1)) - 0.5) * 0.5;
  vec2 d = f - c;
  float r = length(d);
  float ring = sin((r - ph * 0.45) * 55.0) * smoothstep(0.08, 0.0, abs(r - ph * 0.45)) * (1.0 - ph);
  return r > 0.0001 ? d / r * ring : vec2(0.0);
}

void main() {
  vec3 toCam = cameraPosition - vWorld;
  float dist = length(toCam);
  vec3 V = toCam / dist;
  vec3 N = normalize(vNormal);

  float near = 1.0 - smoothstep(25.0, 120.0, dist);
  vec2 q = vWorld.xz * 0.5;
  float n1 = vnoise(q + vec2(uTime * 0.31, uTime * 0.17));
  float n2 = vnoise(q * 2.3 - vec2(uTime * 0.52, -uTime * 0.37));
  vec2 rr = rainRipple(vWorld.xz * 2.2, uTime) * uRain * (1.0 - smoothstep(20.0, 70.0, dist));
  N = normalize(N + vec3((n1 - 0.5) * 0.45 + rr.x * 0.3, 0.0, (n2 - 0.5) * 0.45 + rr.y * 0.3) * near);

  float fres = 0.02 + 0.98 * pow(1.0 - clamp(dot(N, V), 0.0, 1.0), 5.0);
  vec3 R = reflect(-V, N);
  R.y = abs(R.y);
  vec3 sky = mix(uSkyLow, uSkyHigh, clamp(R.y * 1.8, 0.0, 1.0)) + uFlash * vec3(0.32, 0.36, 0.5);
  float sunR = max(dot(R, uSunDir), 0.0);
  sky += uSunColor * (pow(sunR, 220.0) * 8.0 + pow(sunR, 7.0) * 0.4) * uDawn;

  vec3 light = vec3(0.0);
  vec3 spec = vec3(0.0);
  vec3 Ll = normalize(uLamp - vWorld);
  float specLamp = pow(max(dot(N, normalize(Ll + V)), 0.0), 80.0);
  for (int i = 0; i < 2; i++) {
    vec4 b = uBeams[i];
    if (b.w < 0.001) continue;
    float bd = length(vWorld.xz - b.xy) / b.z;
    float pool = (1.0 - smoothstep(0.6, 1.0, bd)) * b.w;
    float spill = exp(-bd * bd * 0.6) * b.w * 0.22;
    light += uBeamColors[i] * (pool + spill);
    spec += uBeamColors[i] * specLamp * (pool * 3.5 + spill * 1.5);
  }
  // the lamp mirrored in the swell: a shimmering column of glints
  spec += uBeamColors[0] * pow(max(dot(R, Ll), 0.0), 900.0) * 0.7 * uLampPower;
  // the lamp room's own glow on the swell around the rock
  vec2 dl = vWorld.xz - uLamp.xz;
  float halo = exp(-dot(dl, dl) / 380.0) * uLampPower;
  light += uBeamColors[0] * halo * 0.22;
  spec += uBeamColors[0] * specLamp * halo * 0.3;

  for (int i = 0; i < ${MAX_LANTERNS}; i++) {
    vec4 l = uLanterns[i];
    if (l.z < 0.001) continue;
    vec2 d = vWorld.xz - l.xy;
    float k = exp(-dot(d, d) / (l.w * l.w));
    light += uLanternColor * l.z * k * 0.55;
    vec3 Lp = normalize(vec3(l.x, 1.2, l.y) - vWorld);
    spec += uLanternColor * l.z * pow(max(dot(N, normalize(Lp + V)), 0.0), 60.0) * k * 2.0;
  }
  for (int i = 0; i < ${MAX_FLARES}; i++) {
    vec4 f = uFlares[i];
    if (f.w < 0.001) continue;
    vec3 d = f.xyz - vWorld;
    float att = f.w / (1.0 + dot(d, d) * 0.018);
    light += uFlareColor * att * 0.35;
    spec += uFlareColor * att * pow(max(dot(N, normalize(normalize(d) + V)), 0.0), 50.0) * 2.5;
  }

  // crests catch more of the overcast, troughs fall into shadow: the swell reads at night
  float hgt = clamp(vCrest / uCrestMax, -1.0, 1.0);
  vec3 water = uDeep * (0.45 + 0.35 * hgt + 0.9 * max(hgt, 0.0)) + light * vec3(0.2, 0.16, 0.1) + uFlash * vec3(0.006, 0.012, 0.02);
  vec3 col = mix(water, sky, fres) + spec;

  // lacy foam: two octaves thresholded, dense against the rock and breaking into streaks further out
  vec2 fp = vWorld.xz + vec2(uTime * 0.35, -uTime * 0.15);
  float lace = vnoise(fp * 1.7) * 0.6 + vnoise(fp * 4.3 + 7.1) * 0.4;
  float foam = smoothstep(0.55, 0.95, vCrest / uCrestMax) * smoothstep(0.45, 0.62, lace);
  float shore = 1.0 - smoothstep(-1.0, 3.2, (length(vWorld.xz / uIsland) - 1.0) * 8.0);
  foam += shore * smoothstep(0.62 - 0.42 * shore, 0.78 - 0.42 * shore, lace);
  for (int i = 0; i < ${MAX_REEFS}; i++) {
    if (i >= uReefCount) break;
    vec4 r = uReefs[i];
    float ring = 1.0 - smoothstep(-0.4, 1.9, length(vWorld.xz - r.xy) - r.z * 0.8);
    foam += ring * smoothstep(0.62 - 0.42 * ring, 0.78 - 0.42 * ring, lace);
  }
  foam = clamp(foam, 0.0, 1.0);
  // foam keeps a little of the overcast even at night, so whitecaps and reef rings read
  vec3 foamCol = vec3(0.06, 0.07, 0.085) + light * 0.75 + uFlash * 0.35 + uDawn * vec3(0.45, 0.36, 0.33);
  col = mix(col, foamCol, foam * 0.8);

  gl_FragColor = vec4(applyFog(col, dist), 1.0);
}`;

function buildGeometry(segments) {
  const g = new THREE.PlaneGeometry(2, 2, segments, segments);
  g.rotateX(-Math.PI / 2);
  g.deleteAttribute('uv');
  g.deleteAttribute('normal');
  const p = g.attributes.position;
  // denser vertices near the island, sparse toward the fog
  const half = 330;
  const cz = -8;
  for (let i = 0; i < p.count; i++) {
    const u = p.getX(i);
    const v = p.getZ(i);
    p.setXYZ(i, Math.sign(u) * Math.abs(u) ** 1.6 * half, 0, cz + Math.sign(v) * Math.abs(v) ** 1.6 * half);
  }
  return g;
}

const vec4s = (n) => Array.from({ length: n }, () => new THREE.Vector4());

/** @returns {{mesh: THREE.Mesh, uniforms: Record<string, {value: any}>}} */
export function createOcean(segments = 256) {
  const uniforms = {
    uTime: env.uTime,
    uFlash: env.uFlash,
    uDawn: env.uDawn,
    uStorm: env.uStorm,
    uFogColor: env.uFogColor,
    uFogDensity: env.uFogDensity,
    uWaveA: { value: WAVES.map((w) => new THREE.Vector4(w.dx, w.dz, w.k, w.amp)) },
    uWaveB: { value: WAVES.map((w) => new THREE.Vector4(w.steep, w.omega, 0, 0)) },
    uCrestMax: { value: CREST_MAX },
    uRain: { value: 1 },
    uLamp: { value: new THREE.Vector3(LAMP.x, LAMP.y, LAMP.z) },
    uLampPower: { value: 1 },
    uBeams: { value: vec4s(2) },
    uBeamColors: { value: [new THREE.Color(COLORS.beam), new THREE.Color(COLORS.twin)] },
    uLanterns: { value: vec4s(MAX_LANTERNS) },
    uFlares: { value: vec4s(MAX_FLARES) },
    uReefs: { value: vec4s(MAX_REEFS) },
    uReefCount: { value: 0 },
    uIsland: { value: new THREE.Vector2(ISLAND_RADII.x, ISLAND_RADII.z) },
    uSkyLow: { value: new THREE.Color() },
    uSkyHigh: { value: new THREE.Color() },
    uSunDir: { value: PALETTE.sunDir },
    uSunColor: { value: PALETTE.sunColor },
    uDeep: { value: new THREE.Color() },
    uLanternColor: { value: new THREE.Color(COLORS.lantern) },
    uFlareColor: { value: new THREE.Color(COLORS.flare) },
  };
  const material = new THREE.ShaderMaterial({ uniforms, vertexShader, fragmentShader });
  const mesh = new THREE.Mesh(buildGeometry(segments), material);
  mesh.frustumCulled = false;
  mesh.renderOrder = -1;
  return { mesh, uniforms };
}
