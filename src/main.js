// Boot: renderer, world, wiring and the frame loop.
import * as THREE from 'three';
import './style.css';
import { COLORS } from './config.js';
import { env } from './world/env.js';
import { createOcean } from './world/ocean.js';
import { createSky } from './world/sky.js';
import { createRain } from './world/rain.js';
import { createIsland } from './world/island.js';
import { createBeam } from './fx/beam.js';
import { Particles } from './fx/particles.js';
import { Flares } from './fx/flares.js';
import { createPost } from './fx/post.js';
import { Fleet } from './actors/ships.js';
import { Shades } from './actors/shades.js';
import { Maw } from './actors/maw.js';
import { Sound } from './audio.js';
import { createUI } from './ui.js';
import { createInput } from './input.js';
import { createRig } from './rig.js';
import { Game } from './game.js';
import { loadSettings, saveSettings } from './storage.js';

const QUALITY = {
  high: { pixelRatio: 2, rain: 7000, grain: 0.045, bloom: 0.85 },
  low: { pixelRatio: 1, rain: 2600, grain: 0, bloom: 0.7 },
};
const MAX_DT = 1 / 20;
const ORBIT_STATES = new Set(['title', 'over', 'dawn']);

const webgl2 = () => {
  try {
    return !!document.createElement('canvas').getContext('webgl2');
  } catch {
    return false;
  }
};

const defaultQuality = () => (navigator.hardwareConcurrency <= 4 || /Mobi|Android/i.test(navigator.userAgent) ? 'low' : 'high');

function boot() {
  const ui = createUI();
  if (!webgl2()) {
    ui.fatal('Saltlight needs WebGL 2, which this browser could not start. Try a recent Chrome, Edge, Firefox or Safari.');
    return;
  }
  const reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  const settings = loadSettings({ volume: 0.8, quality: defaultQuality(), shake: !reduced, softFlash: reduced });

  const canvas = document.getElementById('scene');
  const renderer = new THREE.WebGLRenderer({ canvas, antialias: false, powerPreference: 'high-performance', stencil: false });
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = 1.05;

  const scene = new THREE.Scene();
  scene.fog = new THREE.FogExp2(env.uFogColor.value.clone(), env.uFogDensity.value);
  const camera = new THREE.PerspectiveCamera(42, window.innerWidth / window.innerHeight, 0.5, 1400);
  const layoutCamera = camera.clone();
  const rig = createRig(camera, layoutCamera);
  rig.layout(window.innerWidth / window.innerHeight);

  const hemi = new THREE.HemisphereLight(0x3a4a6a, 0x05070a, 0.22);
  const key = new THREE.DirectionalLight('#8ea4d8', 0.45);
  const boltLight = new THREE.DirectionalLight('#b9c9ff', 0);
  scene.add(hemi, key, boltLight, boltLight.target);

  const ocean = createOcean(settings.quality === 'high' ? 256 : 176);
  const sky = createSky();
  const rain = createRain(QUALITY.high.rain);
  const island = createIsland();
  scene.add(ocean.mesh, sky.dome, sky.bolt, rain.mesh, island.group);

  const fx = {
    sparks: new Particles(3000),
    glow: new Particles(240),
    spray: new Particles(3000),
    smoke: new Particles(1400, THREE.NormalBlending),
  };
  for (const p of Object.values(fx)) scene.add(p.points);

  const beam = createBeam(scene, { color: COLORS.beam, glare: true });
  const twin = createBeam(scene, { color: COLORS.twin });
  const flares = new Flares(scene, fx, ocean.uniforms);
  const fleet = new Fleet(scene, fx);
  const shades = new Shades(scene);
  const maw = new Maw(scene, fx);
  const sound = new Sound();
  const post = createPost(renderer, scene, camera);

  let game = null;
  const panelBack = { to: 'title' };
  const input = createInput(canvas, {
    onPause: () => {
      if (!game) return;
      if (game.state === 'playing') game.pause();
      else if (game.state === 'paused' && ui.current === 'pause') game.resume();
      else if (ui.current === 'howto' || ui.current === 'settings') ui.show(panelBack.to);
    },
    onMute: () => {
      const muted = sound.toggleMute();
      if (game?.state === 'playing') ui.toast(muted ? 'Sound off.' : 'Sound on.', 1.5);
    },
  });

  game = new Game({ scene, camera, layoutCamera, rig, ocean, sky, rain, island, beam, twin, flares, fleet, shades, maw, fx, sound, ui, input, post, hemi });
  sky.onStrike = (distance, peak) => sound.thunder(Math.min(3.5, distance / 160), peak);

  // ---- settings -----------------------------------------------------------
  let dynamicScale = 1;
  const resize = () => {
    const w = window.innerWidth;
    const h = window.innerHeight;
    const pr = Math.min(window.devicePixelRatio || 1, QUALITY[settings.quality].pixelRatio) * dynamicScale;
    renderer.setPixelRatio(pr);
    renderer.setSize(w, h, false);
    post.setSize(w, h, pr);
    rig.layout(w / h);
    const scale = (h * pr) / (2 * Math.tan(THREE.MathUtils.degToRad(camera.fov / 2)));
    for (const p of Object.values(fx)) p.uniforms.uScale.value = scale;
    shades.eyes.uniforms.uScale.value = scale;
  };
  const applySettings = () => {
    const q = QUALITY[settings.quality];
    sound.setVolume(settings.volume);
    sky.flashScale = settings.softFlash ? 0.3 : 1;
    post.grade.uGrain.value = q.grain;
    post.bloom.strength = q.bloom;
    resize();
    saveSettings(settings);
  };
  const form = {
    volume: document.getElementById('set-volume'),
    quality: document.getElementById('set-quality'),
    shake: document.getElementById('set-shake'),
    softFlash: document.getElementById('set-flash'),
  };
  form.volume.value = String(settings.volume);
  form.quality.value = settings.quality;
  form.shake.checked = settings.shake;
  form.softFlash.checked = settings.softFlash;
  document.getElementById('settings-form').addEventListener('input', () => {
    settings.volume = Number(form.volume.value);
    settings.quality = form.quality.value === 'low' ? 'low' : 'high';
    settings.shake = form.shake.checked;
    settings.softFlash = form.softFlash.checked;
    applySettings();
  });
  document.getElementById('settings-form').addEventListener('submit', (e) => e.preventDefault());

  // ---- buttons ------------------------------------------------------------
  const on = (id, fn) =>
    document.getElementById(id).addEventListener('click', () => {
      sound.click();
      fn();
    });
  const openPanel = (name) => {
    panelBack.to = ui.current ?? 'title';
    ui.show(name);
  };
  on('btn-start', () => {
    if (!sound.init()) ui.toast('Sound is unavailable in this browser.', 3);
    sound.setStorm(1);
    game.newRun();
  });
  on('btn-howto', () => openPanel('howto'));
  on('btn-settings', () => openPanel('settings'));
  on('btn-pause-settings', () => openPanel('settings'));
  on('btn-resume', () => game.resume());
  on('btn-quit', () => game.quitToTitle());
  on('btn-next', () => game.continueNight());
  on('btn-again', () => game.newRun());
  on('btn-menu', () => game.quitToTitle());
  for (const b of document.querySelectorAll('[data-back]')) {
    b.addEventListener('click', () => {
      sound.click();
      ui.show(panelBack.to);
    });
  }

  document.addEventListener('visibilitychange', () => {
    if (document.hidden) {
      if (!game.pause()) sound.suspend();
    } else if (game.state !== 'paused') {
      sound.resume();
    }
  });
  window.addEventListener('resize', resize);
  canvas.addEventListener('webglcontextlost', (e) => {
    e.preventDefault();
    running = false;
    ui.fatal('The graphics device was reset. Reload the page to keep watch.');
  });

  applySettings();
  ui.best(game.best);
  ui.show('title');

  // publishing a new version reloads the page: carry a run on from its last night boundary
  const hot = window.claude?.hot;
  hot?.snapshot?.(() => ({ run: game.snapshot() }));
  const resume = (data) => {
    if (!data?.run || !game.restore(data.run)) return;
    canvas.addEventListener('pointerdown', () => sound.init(), { once: true });
  };
  if (hot?.ready) hot.ready(resume);
  else resume(hot?.data ?? {});

  // compile every shader up front so the first boss or flare does not hitch
  maw.group.visible = true;
  renderer.compile(scene, camera);
  maw.group.visible = false;

  // ---- loop ---------------------------------------------------------------
  let running = true;
  let last = performance.now();
  let slow = 0;
  let fast = 0;
  let sinceScale = 0;
  const frame = (now) => {
    if (!running) return;
    requestAnimationFrame(frame);
    const raw = (now - last) / 1000;
    last = now;
    const dt = Math.min(MAX_DT, raw);
    if (game.state === 'paused') return;

    env.uTime.value += dt;
    game.time = env.uTime.value;
    sky.update(dt, camera);
    rain.update(dt);
    game.update(dt);
    sky.applyPalette(game.dawnK, scene, hemi, key, ocean);
    rain.setCount(Math.round(QUALITY[settings.quality].rain * (1 - game.dawnK * 0.85)));
    sound.setStorm(1 - game.dawnK * 0.7);
    boltLight.intensity = env.uFlash.value * 3.5;
    boltLight.position.copy(sky.flashDir).multiplyScalar(100);
    rig.update(dt, ORBIT_STATES.has(game.state) ? 'orbit' : 'game', input.state.ndc, settings.shake);
    for (const p of Object.values(fx)) p.update(dt);

    const playing = game.state === 'playing';
    if (playing) {
      ui.hud(game.hudState());
      ui.markers(game.markerList(camera, window.innerWidth, window.innerHeight));
      ui.reticle(input.state.px.x, input.state.px.y, game.heat.heat / game.stats.heatCap, game.heat.lock > 0);
    }
    ui.el.touch.hidden = !(playing && input.isTouch());
    document.getElementById('t-horn').hidden = !game.stats.horn;
    post.render(dt);

    // adaptive resolution: drop it under sustained load, win it back when there is headroom
    if (raw < 0.1) {
      sinceScale += raw;
      slow = raw > 0.026 ? slow + raw : Math.max(0, slow - raw * 0.5);
      fast = raw < 0.0175 ? fast + raw : 0;
      if (slow > 2.5 && dynamicScale > 0.6 && sinceScale > 3) {
        dynamicScale = Math.round((dynamicScale - 0.1) * 10) / 10;
        slow = fast = sinceScale = 0;
        resize();
      } else if (fast > 10 && dynamicScale < 1 && sinceScale > 20) {
        dynamicScale = Math.round((dynamicScale + 0.1) * 10) / 10;
        slow = fast = sinceScale = 0;
        resize();
      }
    }
  };
  requestAnimationFrame(frame);
  window.__saltlight = { game, renderer, settings };
}

try {
  boot();
} catch (err) {
  console.error('Saltlight failed to start.', err);
  const fatal = document.getElementById('fatal');
  fatal.textContent = 'Saltlight could not start on this device. Reload the page to try again.';
  fatal.hidden = false;
}
