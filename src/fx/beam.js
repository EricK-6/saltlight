// The lamp's beam: an oblique light cone from the lens to a pool on the water.
// One affine matrix maps a unit cone (apex at origin, base circle at z = 1) exactly onto
// the lit pool, so the cone, the pool, the rain sparkle and the hit test all agree.
import * as THREE from 'three';
import { LAMP } from '../config.js';
import { env } from '../world/env.js';
import { NOISE } from '../world/glsl.js';
import { glowSprite } from '../world/island.js';

const vertexShader = /* glsl */ `
varying vec3 vObj;
varying vec3 vN;
varying vec3 vV;
void main() {
  vObj = position;
  vec4 mv = modelViewMatrix * vec4(position, 1.0);
  vN = normalize(normalMatrix * normal);
  vV = normalize(-mv.xyz);
  gl_Position = projectionMatrix * mv;
}`;

const fragmentShader = /* glsl */ `
uniform float uTime;
uniform float uPower;
uniform vec3 uColor;
varying vec3 vObj;
varying vec3 vN;
varying vec3 vV;
${NOISE}
void main() {
  float z = vObj.z;
  float facing = abs(dot(normalize(vN), normalize(vV)));
  float body = pow(facing, 1.6);
  float along = smoothstep(0.0, 0.05, z) * mix(1.0, 0.4, z);
  float dust = 0.6 + 0.8 * vnoise3(vec3(vObj.xy / max(z, 0.05) * 3.0, z * 9.0 - uTime * 1.3));
  gl_FragColor = vec4(uColor, clamp(body * along * dust * uPower, 0.0, 1.0));
}`;

function unitCone() {
  const g = new THREE.CylinderGeometry(1, 0, 1, 48, 10, true);
  g.translate(0, 0.5, 0);
  g.rotateX(Math.PI / 2); // apex at origin, base circle of radius 1 at z = 1
  return g;
}

const GEO = { cone: null };
const lamp = new THREE.Vector3(LAMP.x, LAMP.y, LAMP.z);

/**
 * @param {THREE.Scene} scene
 * @param {{color: string, glare?: boolean}} opts
 */
export function createBeam(scene, { color, glare = false }) {
  GEO.cone ??= unitCone();
  const base = new THREE.Color(color);
  const layer = (power) => {
    const mat = new THREE.ShaderMaterial({
      uniforms: { uTime: env.uTime, uPower: { value: power }, uColor: { value: base.clone().multiplyScalar(1.6) } },
      vertexShader,
      fragmentShader,
      transparent: true,
      depthWrite: false,
      blending: THREE.AdditiveBlending,
    });
    const mesh = new THREE.Mesh(GEO.cone, mat);
    mesh.matrixAutoUpdate = false;
    mesh.frustumCulled = false;
    mesh.renderOrder = 3;
    scene.add(mesh);
    return mesh;
  };
  const outer = layer(0.2);
  const core = layer(0.32);

  const spot = new THREE.SpotLight(base, 0, 0, 0.2, 0.55, 0);
  spot.position.copy(lamp);
  scene.add(spot, spot.target);

  let flare = null;
  let streak = null;
  if (glare) {
    flare = glowSprite(base.clone().multiplyScalar(2.2), 8, 1);
    streak = glowSprite(base.clone().multiplyScalar(1.4), 8, 0.7);
    flare.position.copy(lamp);
    streak.position.copy(lamp);
    flare.renderOrder = streak.renderOrder = 6;
    scene.add(flare, streak);
  }

  const matrix = new THREE.Matrix4();
  const inverse = new THREE.Matrix4();
  const tmp = new THREE.Vector3();

  const setCone = (mesh, yaw, px, pz, r) => {
    const c = Math.cos(yaw);
    const s = Math.sin(yaw);
    const dx = px - lamp.x;
    const dy = -lamp.y;
    const dz = pz - lamp.z;
    mesh.matrix.set(c * r, s * r, dx, lamp.x, 0, 0, dy, lamp.y, s * r, -c * r, dz, lamp.z, 0, 0, 0, 1);
    mesh.matrixWorldNeedsUpdate = true;
  };

  return {
    pool: { x: 0, z: -30, r: 4 },
    power: 1,
    inverse,
    /**
     * @param {number} yaw bearing of the beam @param {number} dist distance of the pool from the lamp
     * @param {number} r pool radius @param {number} power 0 = off
     * @param {THREE.Camera} camera for the glare toward the viewer
     */
    set(yaw, dist, r, power, camera) {
      const px = lamp.x + Math.sin(yaw) * dist;
      const pz = lamp.z - Math.cos(yaw) * dist;
      this.pool.x = px;
      this.pool.z = pz;
      this.pool.r = r;
      this.power = power;
      setCone(outer, yaw, px, pz, r);
      setCone(core, yaw, px, pz, r * 0.42);
      outer.material.uniforms.uPower.value = 0.2 * power;
      core.material.uniforms.uPower.value = 0.3 * power;
      outer.visible = core.visible = power > 0.01;
      matrix.copy(outer.matrix);
      inverse.copy(matrix).invert();

      const slant = Math.hypot(dist, lamp.y);
      spot.target.position.set(px, 0, pz);
      spot.angle = Math.min(1.2, Math.atan((r * 1.25) / slant));
      spot.intensity = 9 * power;

      if (flare) {
        tmp.set(camera.position.x - lamp.x, 0, camera.position.z - lamp.z).normalize();
        const facing = Math.max(0, Math.sin(yaw) * tmp.x - Math.cos(yaw) * tmp.z) ** 6;
        const p = Math.min(1.4, power);
        flare.scale.setScalar((6 + 22 * facing) * (0.4 + 0.6 * p));
        flare.material.opacity = (0.55 + 0.45 * facing) * p;
        streak.scale.set((10 + 60 * facing) * p, 0.9 + 1.6 * facing, 1);
        streak.material.opacity = (0.25 + 0.6 * facing) * p;
      }
    },
  };
}
