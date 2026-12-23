// Uniforms shared by every custom shader, so one write updates the whole scene.
import * as THREE from 'three';

export const env = {
  uTime: { value: 0 },
  uFlash: { value: 0 },
  uDawn: { value: 0 },
  uStorm: { value: 1 },
  uFogColor: { value: new THREE.Color(0.008, 0.012, 0.02) },
  uFogDensity: { value: 0.0088 },
};

/** Night and dawn palettes in linear colour; sky.js blends between them. */
export const PALETTE = {
  night: {
    fog: new THREE.Color(0.016, 0.024, 0.036),
    zenith: new THREE.Color(0.004, 0.006, 0.011),
    cloudDark: new THREE.Color(0.01, 0.013, 0.02),
    cloudLit: new THREE.Color(0.045, 0.05, 0.066),
    deep: new THREE.Color(0.012, 0.026, 0.04),
    hemiSky: new THREE.Color(0.26, 0.33, 0.5),
    hemiGround: new THREE.Color(0.03, 0.035, 0.045),
    hemi: 1.0,
    key: new THREE.Color(0.5, 0.6, 0.85),
    keyIntensity: 0.45,
  },
  dawn: {
    fog: new THREE.Color(0.42, 0.26, 0.22),
    zenith: new THREE.Color(0.06, 0.1, 0.22),
    cloudDark: new THREE.Color(0.16, 0.1, 0.12),
    cloudLit: new THREE.Color(0.95, 0.5, 0.32),
    deep: new THREE.Color(0.03, 0.07, 0.1),
    hemiSky: new THREE.Color(1.0, 0.72, 0.58),
    hemiGround: new THREE.Color(0.18, 0.14, 0.16),
    hemi: 1.6,
    key: new THREE.Color(1.0, 0.66, 0.42),
    keyIntensity: 2.2,
  },
  sunDir: new THREE.Vector3(0.62, 0.06, -1).normalize(),
  // a moon behind the overcast, upper left of the view, so the tower has a lit side
  moonDir: new THREE.Vector3(-0.55, 0.75, 0.35).normalize(),
  sunColor: new THREE.Color(1.0, 0.62, 0.32),
};
