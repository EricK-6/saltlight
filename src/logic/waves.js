// Gerstner wave set shared by the ocean shader (GPU) and ship bobbing (CPU).
const G = 9.81;

// [direction in degrees (0 = toward -z), wavelength, amplitude, steepness]
const DEFS = [
  [-20, 34, 0.78, 0.55],
  [35, 19, 0.44, 0.6],
  [-70, 10.5, 0.2, 0.7],
  [12, 6.2, 0.1, 0.75],
];

export const WAVES = DEFS.map(([deg, len, amp, steep]) => {
  const a = (deg * Math.PI) / 180;
  const k = (2 * Math.PI) / len;
  return Object.freeze({ dx: Math.sin(a), dz: -Math.cos(a), k, amp, steep, omega: Math.sqrt(G * k) });
});

/** Largest possible crest sharpness at storm = 1; the shader divides by it to find whitecaps. */
export const CREST_MAX = WAVES.reduce((s, w) => s + w.steep * w.k * w.amp, 0);

/**
 * Sea height at (x, z). Ignores the small horizontal Gerstner shift, which is fine for bobbing.
 * @param {number} x @param {number} z @param {number} t seconds @param {number} storm amplitude scale
 * @returns {number}
 */
export function waveHeight(x, z, t, storm = 1) {
  let y = 0;
  for (const w of WAVES) y += w.amp * storm * Math.sin(w.k * (w.dx * x + w.dz * z) - w.omega * t);
  return y;
}
