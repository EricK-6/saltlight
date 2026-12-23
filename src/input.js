// Mouse, keyboard and touch, reduced to: where to aim, focus held, and one-shot commands.
import * as THREE from 'three';

/**
 * @param {HTMLCanvasElement} canvas
 * @param {{onPause: () => void, onMute: () => void}} handlers
 */
export function createInput(canvas, handlers) {
  const state = {
    ndc: new THREE.Vector2(0, 0.15),
    px: { x: window.innerWidth / 2, y: window.innerHeight * 0.42 },
    mouseFocus: false,
    touchFocus: false,
    flare: false,
    horn: false,
    touch: false,
  };

  const aimAt = (e) => {
    state.px.x = e.clientX;
    state.px.y = e.clientY;
    state.ndc.set((e.clientX / window.innerWidth) * 2 - 1, -(e.clientY / window.innerHeight) * 2 + 1);
  };

  canvas.addEventListener('pointermove', aimAt);
  canvas.addEventListener('pointerdown', (e) => {
    aimAt(e);
    if (e.pointerType === 'touch') {
      state.touch = true;
      return;
    }
    if (e.button === 0) state.mouseFocus = true;
    if (e.button === 2) state.flare = true;
    if (e.button === 1) state.horn = true;
  });
  window.addEventListener('pointerup', (e) => {
    if (e.pointerType !== 'touch' && e.button === 0) state.mouseFocus = false;
  });
  window.addEventListener('blur', () => {
    state.mouseFocus = false;
    state.touchFocus = false;
  });
  canvas.addEventListener('contextmenu', (e) => e.preventDefault());

  window.addEventListener('keydown', (e) => {
    if (e.repeat) return;
    if (e.code === 'Space') {
      state.flare = true;
      if (document.activeElement === document.body || document.activeElement === canvas) e.preventDefault();
    } else if (e.code === 'KeyF') state.horn = true;
    else if (e.code === 'Escape' || e.code === 'KeyP') handlers.onPause();
    else if (e.code === 'KeyM') handlers.onMute();
  });

  const hold = (id, on, off) => {
    const b = document.getElementById(id);
    b.addEventListener('pointerdown', (e) => {
      e.preventDefault();
      on();
      b.classList.add('held');
    });
    for (const ev of ['pointerup', 'pointercancel', 'pointerleave']) {
      b.addEventListener(ev, () => {
        off();
        b.classList.remove('held');
      });
    }
  };
  hold('t-focus', () => (state.touchFocus = true), () => (state.touchFocus = false));
  hold('t-flare', () => (state.flare = true), () => {});
  hold('t-horn', () => (state.horn = true), () => {});
  document.getElementById('t-pause').addEventListener('click', () => handlers.onPause());

  return {
    state,
    get focus() {
      return state.mouseFocus || state.touchFocus;
    },
    /** Read a one-shot command and clear it. */
    take(name) {
      const v = state[name];
      state[name] = false;
      return v;
    },
    clear() {
      state.flare = state.horn = false;
    },
    isTouch: () => state.touch || window.matchMedia('(pointer: coarse)').matches,
  };
}
