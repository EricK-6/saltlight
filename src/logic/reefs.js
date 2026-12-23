// Scatter reefs over the visible sea, clear of the island, the harbour and each other.

/**
 * @param {() => number} rand seeded RNG
 * @param {(rand: () => number) => ({x:number, z:number} | null)} candidate a random point on the sea
 * @param {number} count reefs wanted
 * @param {{x:number, z:number, r:number}[]} keepOut circles reefs must stay out of
 * @returns {{x:number, z:number, r:number}[]}
 */
export function generateReefs(rand, candidate, count, keepOut) {
  const reefs = [];
  for (let tries = 0; tries < 600 && reefs.length < count; tries++) {
    const p = candidate(rand);
    if (!p) continue;
    const r = 1.8 + rand() * 1.6;
    const clear = (o, gap) => Math.hypot(o.x - p.x, o.z - p.z) >= o.r + r + gap;
    if (!keepOut.every((o) => clear(o, 0)) || !reefs.every((o) => clear(o, 7))) continue;
    reefs.push({ x: p.x, z: p.z, r });
  }
  return reefs;
}
