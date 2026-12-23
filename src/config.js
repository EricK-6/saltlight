// World layout and tuning. North is -z, the camera sits to the south (+z).

export const LAMP = Object.freeze({ x: -2.5, y: 14.35, z: 0.5 });
export const ISLAND = Object.freeze({ x: 0, z: 0, r: 8.2 });
export const HARBOR = Object.freeze({ x: 9.6, z: -11.6 });
export const RANGE = Object.freeze({ min: 8, max: 135 });

export const FLAME_MAX = 100;

export const SHADES = Object.freeze({
  wisp: { hp: 1.2, speed: 3.7, radius: 0.9, dmg: 4, salt: 1, score: 10, hover: 0.7 },
  flicker: { hp: 2.0, speed: 5.4, radius: 0.8, dmg: 7, salt: 3, score: 30, hover: 1.2 },
  brute: { hp: 11, speed: 1.5, radius: 2.0, dmg: 18, salt: 6, score: 60, hover: -0.7 },
});

export const SHIP = Object.freeze({
  speed: 3.1,
  sightDecay: 0.05,
  sightGain: 0.95,
  lostAt: 0.35,
  hullDrain: 0.2,
  salt: 10,
  score: 100,
  lossFlame: 6,
  radius: 1.3,
});

export const FLARE = Object.freeze({ radius: 9, burst: 2.6, dps: 1.6, life: 3.8, stun: 2.0, flight: 0.75 });
export const HORN = Object.freeze({ push: 10, stun: 2.5, sight: 0.6 });

export const BOSS = Object.freeze({ hp: 60, hpPerBoss: 25, speed: 1.15, stopAt: 40, spitEvery: 6.5, dmg: 45, salt: 50, score: 1500 });

export const COLORS = Object.freeze({
  beam: '#ffe2a8',
  twin: '#cfe6ff',
  lantern: '#ffa54d',
  flare: '#ff3d5e',
  ember: '#ff7a2e',
});
