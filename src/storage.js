// localStorage is a trust boundary: everything read back is validated, failures are reported.
const KEY_BEST = 'saltlight.best.v1';
const KEY_SETTINGS = 'saltlight.settings.v1';

const num = (v, lo, hi, fallback) => (typeof v === 'number' && Number.isFinite(v) ? Math.min(hi, Math.max(lo, v)) : fallback);

function read(key) {
  try {
    const raw = localStorage.getItem(key);
    return raw ? JSON.parse(raw) : null;
  } catch (err) {
    console.warn(`Saltlight: ignoring unreadable saved data (${key}).`, err);
    return null;
  }
}

function write(key, value) {
  try {
    localStorage.setItem(key, JSON.stringify(value));
  } catch (err) {
    console.warn(`Saltlight: could not save ${key}; progress will not persist.`, err);
  }
}

/** @returns {{night:number, score:number}} */
export function loadBest() {
  const v = read(KEY_BEST);
  return { night: Math.round(num(v?.night, 0, 999, 0)), score: Math.round(num(v?.score, 0, 1e9, 0)) };
}

export const saveBest = (best) => write(KEY_BEST, best);

/**
 * @param {{volume:number, quality:'high'|'low', shake:boolean, softFlash:boolean}} defaults
 */
export function loadSettings(defaults) {
  const v = read(KEY_SETTINGS) ?? {};
  return {
    volume: num(v.volume, 0, 1, defaults.volume),
    quality: v.quality === 'low' || v.quality === 'high' ? v.quality : defaults.quality,
    shake: typeof v.shake === 'boolean' ? v.shake : defaults.shake,
    softFlash: typeof v.softFlash === 'boolean' ? v.softFlash : defaults.softFlash,
  };
}

export const saveSettings = (settings) => write(KEY_SETTINGS, settings);
