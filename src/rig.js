// Camera: a slow orbit for the title, a high three-quarter watch for play, eased between them.
import * as THREE from 'three';
import { LAMP } from './config.js';
import { clamp } from './logic/beam.js';

const ease = (t) => (t < 0.5 ? 4 * t * t * t : 1 - (-2 * t + 2) ** 3 / 2);

export function createRig(camera, layoutCamera) {
  const gamePos = new THREE.Vector3();
  const gameLook = new THREE.Vector3(2, 0, -24);
  const titlePos = new THREE.Vector3();
  const titleLook = new THREE.Vector3();
  const look = new THREE.Vector3();
  const side = new THREE.Vector3();
  const parallax = new THREE.Vector2();
  let titleSide = -10;
  let titleY = 8.5;
  let orbit = 2.4;
  let blend = 0;
  let trauma = 0;
  let t = 0;

  return {
    /** Fit the play view to the screen shape; narrow screens pull back. */
    layout(aspect) {
      const k = clamp(1.6 / aspect, 1, 2.2);
      gamePos.set(0, 36 * k, 50 * k);
      gameLook.set(2, 0, -24 - (k - 1) * 10);
      for (const cam of [camera, layoutCamera]) {
        cam.aspect = aspect;
        cam.fov = aspect < 1 ? 50 : 42;
        cam.updateProjectionMatrix();
      }
      // landscape: tower right of centre beside the title block; portrait: tower up top, title below
      titleSide = aspect < 1 ? 0 : -10;
      titleY = aspect < 1 ? 1.5 : 8.5;
      layoutCamera.position.copy(gamePos);
      layoutCamera.lookAt(gameLook);
      layoutCamera.updateMatrixWorld();
    },

    shake(amount) {
      trauma = Math.min(1, trauma + amount);
    },

    /** Jump straight to a mode without easing. */
    snap(mode) {
      blend = mode === 'game' ? 1 : 0;
    },

    get blend() {
      return blend;
    },

    /**
     * @param {'orbit'|'game'} mode
     * @param {THREE.Vector2} ndc pointer, for a touch of parallax
     */
    update(dt, mode, ndc, shakeOn) {
      t += dt;
      orbit += dt * 0.045;
      blend = clamp(blend + (mode === 'game' ? dt : -dt) / 2.4, 0, 1);
      const b = ease(blend);

      titlePos.set(LAMP.x + Math.sin(orbit) * 42, 9.5 + Math.sin(t * 0.21) * 1.2, LAMP.z + Math.cos(orbit) * 42);
      side.set(Math.cos(orbit), 0, -Math.sin(orbit)); // the camera's right
      titleLook.set(LAMP.x, titleY, LAMP.z).addScaledVector(side, titleSide);

      parallax.x += ((mode === 'game' ? ndc.x : 0) - parallax.x) * Math.min(1, dt * 2);
      parallax.y += ((mode === 'game' ? ndc.y : 0) - parallax.y) * Math.min(1, dt * 2);

      camera.position.lerpVectors(titlePos, gamePos, b);
      camera.position.x += parallax.x * 1.4 * b;
      camera.position.y += parallax.y * 0.7 * b;
      look.lerpVectors(titleLook, gameLook, b);

      trauma = Math.max(0, trauma - dt * 1.5);
      if (shakeOn && trauma > 0) {
        const s = trauma * trauma * 0.9;
        camera.position.x += Math.sin(t * 47.3) * Math.sin(t * 13.1) * s;
        camera.position.y += Math.sin(t * 39.7 + 1.3) * s * 0.7;
        look.x += Math.sin(t * 31.9 + 2.1) * s * 0.6;
      }
      camera.lookAt(look);
    },
  };
}
