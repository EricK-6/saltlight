// DOM layer: screens, HUD, ship markers, reticle, toasts and the keeper's log.
import { UPGRADES, costOf, repairCost, REPAIR_AMOUNT } from './logic/upgrades.js';

const $ = (id) => document.getElementById(id);
const SCREENS = ['title', 'howto', 'settings', 'pause', 'dawn', 'over'];
const MARKER_LEN = 69.1; // 2 * PI * 11
const HEAT_LEN = 125.66; // 2 * PI * 20
const HORN_LEN = 94.25; // 2 * PI * 15
const SVG = 'http://www.w3.org/2000/svg';

const WORDS = ['no', 'one', 'two', 'three', 'four', 'five', 'six', 'seven', 'eight', 'nine', 'ten', 'eleven', 'twelve'];
const word = (n) => WORDS[n] ?? String(n);
const cap = (s) => s.charAt(0).toUpperCase() + s.slice(1);
const fmt = (n) => Math.round(n).toLocaleString('en-US');

export const formatTime = (sec) => {
  const s = Math.max(0, Math.ceil(sec));
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
};

const WEATHER = [
  'Wind from the north-east, rain in sheets.',
  'A black squall all night, the glass still falling.',
  'Heavy seas, and hail before the turn of the tide.',
  'Fog came in after midnight, then the rain.',
  'Lightning out on the banks until the small hours.',
  'The swell ran high and the wind backed west.',
];

/** The keeper's entry for one night, in plain prose. */
export function logEntry(r) {
  const lines = [WEATHER[(r.night - 1) % WEATHER.length]];
  if (r.total > 0 && r.saved === r.total) lines.push('Every ship made harbour.');
  else if (r.saved === 0) lines.push('No ship found the harbour.');
  else lines.push(`${cap(word(r.saved))} of ${word(r.total)} ships made harbour.`);
  if (r.lost > 0) lines.push(`${cap(word(r.lost))} ${r.lost === 1 ? 'was' : 'were'} lost to the rocks or the Gloam.`);
  if (r.bossSlain) lines.push('The Maw went down with its lure burnt out.');
  lines.push(`The lamp burned ${r.burned ? fmt(r.burned) : 'none'} of the Gloam.`);
  const hurt = r.flameStart - r.flameEnd;
  lines.push(hurt <= 0 ? 'The tower stands untouched.' : hurt < 20 ? 'The tower took a few blows.' : 'The tower is badly hurt.');
  return lines.join(' ');
}

export function createUI() {
  const el = {
    hud: $('hud'),
    nightNo: $('night-no'),
    dawnFill: $('dawn-fill'),
    dawnSun: $('dawn-sun'),
    dawnTime: $('dawn-time'),
    boss: $('boss'),
    bossFill: $('boss-fill'),
    flame: $('hud-flame'),
    flameFill: $('flame-fill'),
    flameNo: $('flame-no'),
    shipsNo: $('ships-no'),
    saltNo: $('salt-no'),
    scoreNo: $('score-no'),
    flarePips: $('flare-pips'),
    toolHorn: $('tool-horn'),
    hornRing: $('horn-ring'),
    markers: $('markers'),
    reticle: $('reticle'),
    heatArc: $('heat-arc'),
    toast: $('toast'),
    best: $('best'),
    shop: $('shop'),
    shopSalt: $('shop-salt'),
    dawnHeading: $('dawn-heading'),
    dawnEntry: $('dawn-entry'),
    dawnFigures: $('dawn-figures'),
    overHeading: $('over-heading'),
    overEntry: $('over-entry'),
    overBest: $('over-best'),
    touch: $('touch'),
    fatal: $('fatal'),
  };
  const screens = Object.fromEntries(SCREENS.map((s) => [s, $(`${s}-screen`)]));
  // A new screen takes focus itself (not its first button) and only for keyboard users, so a
  // Space still held from firing flares can never press "buy" on the page that appears.
  for (const node of Object.values(screens)) node.tabIndex = -1;
  let keyboardUser = false;
  const NAV_KEYS = new Set(['Tab', 'Enter', 'Escape', 'ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight']);
  window.addEventListener('keydown', (e) => NAV_KEYS.has(e.key) && (keyboardUser = true), true);
  window.addEventListener('pointerdown', () => (keyboardUser = false), true);
  const cache = new Map();
  const changed = (k, v) => {
    if (cache.get(k) === v) return false;
    cache.set(k, v);
    return true;
  };
  const markerPool = [];
  let toastTimer = null;

  const bump = (node) => {
    node.parentElement.classList.remove('bump');
    void node.parentElement.offsetWidth; // restart the animation
    node.parentElement.classList.add('bump');
  };

  const ui = {
    el,
    current: null,

    show(name) {
      ui.current = name;
      for (const [key, node] of Object.entries(screens)) node.hidden = key !== name;
      if (name && keyboardUser) screens[name].focus({ preventScroll: true });
    },

    setHud(visible) {
      el.hud.hidden = !visible;
    },

    hud(s) {
      if (changed('night', s.night)) el.nightNo.textContent = s.night;
      const dawn = Math.round(s.dawn * 400) / 400;
      if (changed('dawn', dawn)) {
        el.dawnFill.style.transform = `scaleX(${dawn})`;
        el.dawnSun.style.left = `${dawn * 100}%`;
      }
      const dawnText = s.held ? 'The Maw holds back the dawn' : `Dawn in ${formatTime(s.dawnLeft)}`;
      if (changed('dawnText', dawnText)) el.dawnTime.textContent = dawnText;
      const flame = Math.max(0, Math.ceil(s.flame));
      if (changed('flame', flame)) {
        el.flameNo.textContent = flame;
        el.flameFill.style.transform = `scaleX(${flame / 100})`;
        el.flame.classList.toggle('low', flame <= 30);
      }
      if (changed('ships', s.ships)) {
        el.shipsNo.textContent = s.ships;
        if (s.ships) bump(el.shipsNo);
      }
      if (changed('salt', s.salt)) el.saltNo.textContent = fmt(s.salt);
      if (changed('score', s.score)) el.scoreNo.textContent = fmt(s.score);
      if (changed('flareMax', s.flares.max)) {
        el.flarePips.replaceChildren(
          ...Array.from({ length: s.flares.max }, () => {
            const pip = document.createElement('span');
            pip.className = 'pip';
            pip.append(document.createElement('i'));
            return pip;
          }),
        );
      }
      [...el.flarePips.children].forEach((pip, i) => {
        const fill = i < s.flares.ready ? 1 : i === s.flares.ready ? s.flares.charge : 0;
        const k = `pip${i}`;
        const v = Math.round(fill * 50) / 50;
        if (!changed(k, v)) return;
        pip.firstChild.style.transform = `scaleY(${v})`;
        pip.classList.toggle('ready', v >= 1);
      });
      if (changed('horn', s.horn.unlocked)) el.toolHorn.hidden = !s.horn.unlocked;
      if (s.horn.unlocked) {
        const v = Math.round(s.horn.frac * 60) / 60;
        if (changed('hornFrac', v)) {
          el.hornRing.style.strokeDashoffset = `${HORN_LEN * (1 - v)}`;
          el.toolHorn.classList.toggle('ready', v >= 1);
        }
      }
      if (changed('boss', s.boss.active)) el.boss.hidden = !s.boss.active;
      if (s.boss.active) {
        const v = Math.round(s.boss.frac * 200) / 200;
        if (changed('bossFrac', v)) el.bossFill.style.transform = `scaleX(${v})`;
      }
    },

    hurt() {
      el.flame.classList.add('hurt');
      setTimeout(() => el.flame.classList.remove('hurt'), 450);
    },

    reticle(x, y, heat, locked) {
      el.reticle.style.transform = `translate(${x}px, ${y}px)`;
      const v = Math.round(heat * 80) / 80;
      if (changed('heat', v)) {
        el.heatArc.style.strokeDashoffset = `${HEAT_LEN * (1 - v)}`;
        el.reticle.classList.toggle('hot', v > 0.7);
      }
      if (changed('locked', locked)) el.reticle.classList.toggle('locked', locked);
    },

    /** @param {{x:number, y:number, sight:number, lost:boolean, seized:boolean}[]} list screen-space ships */
    markers(list) {
      while (markerPool.length < list.length) {
        const m = document.createElement('div');
        m.className = 'marker';
        const svg = document.createElementNS(SVG, 'svg');
        svg.setAttribute('viewBox', '0 0 26 26');
        for (const cls of ['bg', 'sight']) {
          const c = document.createElementNS(SVG, 'circle');
          c.setAttribute('cx', '13');
          c.setAttribute('cy', '13');
          c.setAttribute('r', '11');
          c.setAttribute('class', cls);
          svg.append(c);
        }
        m.append(svg);
        el.markers.append(m);
        markerPool.push({ node: m, sight: m.querySelector('.sight'), last: '' });
      }
      markerPool.forEach((m, i) => {
        const s = list[i];
        m.node.hidden = !s;
        if (!s) return;
        m.node.style.transform = `translate(${s.x.toFixed(1)}px, ${s.y.toFixed(1)}px)`;
        const state = `${Math.round(s.sight * 40)}|${s.lost}|${s.seized}`;
        if (state === m.last) return;
        m.last = state;
        m.sight.style.strokeDashoffset = `${MARKER_LEN * (1 - s.sight)}`;
        m.node.classList.toggle('lost', s.lost);
        m.node.classList.toggle('seized', s.seized);
      });
    },

    toast(text, seconds = 3.6, kind = '') {
      el.toast.textContent = text;
      el.toast.className = `show ${kind}`;
      clearTimeout(toastTimer);
      toastTimer = setTimeout(() => (el.toast.className = kind), seconds * 1000);
    },

    clearToast() {
      clearTimeout(toastTimer);
      el.toast.className = '';
    },

    best(record) {
      el.best.textContent = record.night ? `Longest watch: night ${record.night}. Best score: ${fmt(record.score)}.` : 'No watch kept yet.';
    },

    /**
     * @param {object} report the night's figures
     * @param {{levels: Record<string, number>, salt: number, flame: number, night: number}} state
     * @param {(id: string) => void} onBuy
     */
    dawn(report, state, onBuy) {
      el.dawnHeading.textContent = `Dawn, after night ${report.night}`;
      el.dawnEntry.textContent = logEntry(report);
      const figures = [
        ['Ships home', `${report.saved} of ${report.total}`, report.saved === report.total ? 'good' : ''],
        ['Ships lost', String(report.lost), report.lost ? 'bad' : ''],
        ['Gloam burned', fmt(report.burned), ''],
        ['Flame', `${Math.ceil(report.flameEnd)} of 100`, report.flameEnd < 40 ? 'bad' : ''],
        ['Salt earned', `+${fmt(report.saltEarned)}`, 'good'],
      ];
      el.dawnFigures.replaceChildren(
        ...figures.flatMap(([k, v, cls]) => {
          const dt = document.createElement('dt');
          dt.textContent = k;
          const dd = document.createElement('dd');
          dd.textContent = v;
          if (cls) dd.className = cls;
          return [dt, dd];
        }),
      );
      ui.shop(state, onBuy);
    },

    shop(state, onBuy) {
      // re-rendering drops focus; give a keyboard user back the row they were on
      const focusedId = keyboardUser && el.shop.contains(document.activeElement) ? document.activeElement.dataset.id : null;
      el.shopSalt.textContent = fmt(state.salt);
      const rows = UPGRADES.map((u) => {
        const level = state.levels[u.id] ?? 0;
        return { id: u.id, name: u.name, blurb: u.blurb, level, max: u.max, cost: costOf(u.id, level) };
      });
      const mendCost = repairCost(state.night);
      rows.push({
        id: 'mend',
        name: 'Mend the tower',
        blurb: `Restore ${REPAIR_AMOUNT} flame.`,
        level: 0,
        max: 0,
        cost: state.flame >= 100 ? Infinity : mendCost,
        maxedText: 'Flame full',
      });
      el.shop.replaceChildren(
        ...rows.map((r) => {
          const li = document.createElement('li');
          const text = document.createElement('div');
          const name = document.createElement('b');
          name.className = 'name';
          name.textContent = r.name;
          const blurb = document.createElement('span');
          blurb.className = 'blurb';
          blurb.textContent = r.blurb;
          text.append(name, blurb);
          const ticks = document.createElement('span');
          ticks.className = 'ticks';
          ticks.setAttribute('aria-label', r.max ? `level ${r.level} of ${r.max}` : '');
          for (let i = 0; i < r.max; i++) {
            const t = document.createElement('i');
            if (i < r.level) t.className = 'on';
            ticks.append(t);
          }
          const btn = document.createElement('button');
          const maxed = r.cost === Infinity;
          btn.className = `buy${maxed ? ' maxed' : ''}`;
          btn.textContent = maxed ? (r.maxedText ?? 'Complete') : `${fmt(r.cost)} salt`;
          btn.disabled = maxed || r.cost > state.salt;
          btn.setAttribute('aria-label', maxed ? `${r.name}: ${btn.textContent}` : `Buy ${r.name} for ${fmt(r.cost)} salt`);
          btn.dataset.id = r.id;
          btn.addEventListener('click', () => onBuy(r.id));
          li.append(text, ticks, btn);
          return li;
        }),
      );
      if (focusedId) {
        const same = el.shop.querySelector(`button[data-id="${focusedId}"]:not(:disabled)`);
        (same ?? el.shop.querySelector('button:not(:disabled)') ?? $('btn-next')).focus({ preventScroll: true });
      }
    },

    over(report, record) {
      el.overHeading.textContent = `The light went out on night ${report.night}.`;
      el.overEntry.textContent = `${cap(word(report.ships))} ${report.ships === 1 ? 'ship' : 'ships'} came home under your lamp, and ${report.burned ? fmt(report.burned) : 'none'} of the Gloam burned. Final score ${fmt(report.score)}.`;
      el.overBest.textContent = report.newBest ? 'A new best watch.' : `Longest watch: night ${record.night}. Best score: ${fmt(record.score)}.`;
    },

    fatal(message) {
      el.fatal.textContent = message;
      el.fatal.hidden = false;
    },
  };
  return ui;
}
