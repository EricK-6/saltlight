// Pure beam math: aiming with heavy gears, pool size, hit tests and lamp heat.
export const TAU = Math.PI * 2;
export const OVERHEAT_LOCK = 2.2; // seconds the lamp is forced unfocused after overheating

export const clamp = (v, lo, hi) => (v < lo ? lo : v > hi ? hi : v);

/** Wrap an angle into [-PI, PI). */
export function wrapAngle(a) {
  return a - TAU * Math.floor((a + Math.PI) / TAU);
}

/** Bearing from (fx, fz) to (tx, tz): 0 = north (-z), +PI/2 = east (+x). */
export function yawTo(fx, fz, tx, tz) {
  return Math.atan2(tx - fx, -(tz - fz));
}

/**
 * Move the aim toward the target, eased but never faster than the gears allow.
 * @param {{yaw:number, dist:number}} aim
 * @param {{yaw:number, dist:number}} target
 * @returns {{yaw:number, dist:number}}
 */
export function stepAim(aim, target, dt, turnRate, reachRate) {
  const dy = wrapAngle(target.yaw - aim.yaw);
  const turn = clamp(dy * Math.min(1, dt * 9), -turnRate * dt, turnRate * dt);
  const dd = target.dist - aim.dist;
  const reach = clamp(dd * Math.min(1, dt * 8), -reachRate * dt, reachRate * dt);
  return { yaw: wrapAngle(aim.yaw + turn), dist: aim.dist + reach };
}

/** Radius of the lit pool on the water; grows with distance so it stays a similar size on screen. */
export function poolRadius(dist, spread, scale = 1) {
  return (1.6 + dist * spread) * scale;
}

/** Centre of the pool for a lamp at (lx, lz). */
export function poolCenter(lx, lz, yaw, dist) {
  return { x: lx + Math.sin(yaw) * dist, z: lz - Math.cos(yaw) * dist };
}

/** True when (x, z) sits inside the pool, padded by `extra` (the target's own size). */
export function inPool(x, z, pool, extra = 0) {
  const dx = x - pool.x;
  const dz = z - pool.z;
  const r = pool.r + extra;
  return dx * dx + dz * dz < r * r;
}

/**
 * Lamp heat while focusing. Overheating locks focus for OVERHEAT_LOCK seconds.
 * @param {{heat:number, lock:number}} s
 * @param {boolean} wantFocus
 * @param {{heatCap:number, coolRate:number}} stats
 * @returns {{heat:number, lock:number, focus:boolean, tripped:boolean}}
 */
export function stepHeat(s, wantFocus, dt, stats) {
  if (s.lock > 0) {
    return { heat: Math.max(0, s.heat - stats.coolRate * 1.4 * dt), lock: Math.max(0, s.lock - dt), focus: false, tripped: false };
  }
  if (wantFocus) {
    const heat = s.heat + dt;
    if (heat >= stats.heatCap) return { heat: stats.heatCap, lock: OVERHEAT_LOCK, focus: false, tripped: true };
    return { heat, lock: 0, focus: true, tripped: false };
  }
  return { heat: Math.max(0, s.heat - stats.coolRate * dt), lock: 0, focus: false, tripped: false };
}
