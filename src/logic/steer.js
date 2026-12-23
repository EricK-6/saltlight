// Ship steering: head for the harbour, dodge rocks only when they can see.
import { clamp, wrapAngle } from './beam.js';

const LOOKAHEAD = 13;

export const smoothstep = (a, b, x) => {
  const t = clamp((x - a) / (b - a), 0, 1);
  return t * t * (3 - 2 * t);
};

/**
 * Heading a ship wants, in the beam's convention (0 = north / -z).
 * @param {{x:number, z:number, heading:number, sight:number}} s
 * @param {{x:number, z:number}} harbor
 * @param {{x:number, z:number, r:number}[]} obstacles
 * @param {number} drift storm push in radians, felt only when the ship is lost
 */
export function desiredHeading(s, harbor, obstacles, drift) {
  let dx = harbor.x - s.x;
  let dz = harbor.z - s.z;
  const len = Math.hypot(dx, dz) || 1;
  dx /= len;
  dz /= len;

  const fx = Math.sin(s.heading);
  const fz = -Math.cos(s.heading);
  const rx = Math.cos(s.heading); // starboard
  const rz = Math.sin(s.heading);
  const care = smoothstep(0.2, 0.6, s.sight);

  let ax = 0;
  let az = 0;
  for (const o of obstacles) {
    const ox = o.x - s.x;
    const oz = o.z - s.z;
    const d = Math.hypot(ox, oz);
    const reach = o.r + LOOKAHEAD;
    if (d > reach || d < 1e-6) continue;
    const ahead = (ox * fx + oz * fz) / d;
    if (ahead < -0.1) continue;
    const side = (ox * rx + oz * rz) / d || 0.01; // > 0: rock to starboard
    const w = (1 - d / reach) * (0.6 + ahead) * 2.4;
    ax -= Math.sign(side) * rx * w;
    az -= Math.sign(side) * rz * w;
  }
  return wrapAngle(Math.atan2(dx + ax * care, -(dz + az * care)) + drift * (1 - care));
}

/** Rotate `current` toward `desired` by at most `maxStep` radians. */
export function turnToward(current, desired, maxStep) {
  return wrapAngle(current + clamp(wrapAngle(desired - current), -maxStep, maxStep));
}
