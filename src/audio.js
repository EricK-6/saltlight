// Every sound is synthesised in WebAudio: the storm bed, a generative score and all effects.
const BAR = 8; // seconds per chord

const NIGHT = [
  { root: 73.42, notes: [146.83, 220.0, 349.23] }, // Dm
  { root: 58.27, notes: [116.54, 174.61, 293.66] }, // Bb
  { root: 87.31, notes: [174.61, 220.0, 261.63] }, // F
  { root: 65.41, notes: [130.81, 196.0, 329.63] }, // C
];
const DAWN = [
  { root: 87.31, notes: [174.61, 220.0, 261.63, 392.0] }, // Fadd9
  { root: 65.41, notes: [130.81, 196.0, 329.63, 392.0] }, // C
  { root: 58.27, notes: [116.54, 174.61, 293.66, 440.0] }, // Bbmaj7
  { root: 87.31, notes: [174.61, 261.63, 349.23, 440.0] }, // F
];
const SCALE_NIGHT = [293.66, 349.23, 392.0, 440.0, 523.25, 587.33];
const SCALE_DAWN = [349.23, 392.0, 440.0, 523.25, 587.33, 698.46];

const pick = (a) => a[Math.floor(Math.random() * a.length)];

export class Sound {
  constructor() {
    this.ctx = null;
    this.volume = 0.8;
    this.muted = false;
    this.mood = 'night';
    this.intensity = 0.3;
    this.danger = 0;
  }

  /** Must be called from a user gesture. Returns false when audio is unavailable. */
  init() {
    if (this.ctx) {
      this.resume();
      return true;
    }
    const AC = window.AudioContext ?? window.webkitAudioContext;
    if (!AC) return false;
    try {
      this.ctx = new AC();
    } catch (err) {
      console.warn('Audio unavailable, continuing in silence.', err);
      return false;
    }
    const ctx = this.ctx;
    this.master = ctx.createGain();
    this.master.gain.value = this.muted ? 0 : this.volume;
    const comp = ctx.createDynamicsCompressor();
    comp.threshold.value = -16;
    comp.ratio.value = 4;
    comp.attack.value = 0.004;
    comp.release.value = 0.3;
    this.master.connect(comp).connect(ctx.destination);

    this.verb = ctx.createConvolver();
    this.verb.buffer = this.#impulse(3.6, 2.4);
    this.verbIn = ctx.createGain();
    this.verbIn.connect(this.verb).connect(this.master);

    this.music = this.#bus(0, 0.55);
    this.sfx = this.#bus(0.9, 0.2);
    this.amb = this.#bus(0, 0);
    this.delay = ctx.createDelay(1);
    this.delay.delayTime.value = 0.43;
    const fb = ctx.createGain();
    fb.gain.value = 0.38;
    const tone = this.#filter('lowpass', 2400);
    this.delay.connect(tone).connect(fb).connect(this.delay);
    this.delay.connect(this.music);

    this.noise = this.#noiseBuffer(4);
    this.#ambience();
    this.#hum();
    const t = ctx.currentTime;
    this.music.gain.setTargetAtTime(0.55, t, 2);
    this.amb.gain.setTargetAtTime(0.9, t, 1.5);
    this.chordAt = t + 0.4;
    this.chordIdx = 0;
    this.timer = setInterval(() => this.#schedule(), 200);
    return true;
  }

  resume() {
    this.ctx?.resume?.();
  }

  suspend() {
    this.ctx?.suspend?.();
  }

  setVolume(v) {
    this.volume = v;
    this.#applyMaster();
  }

  toggleMute() {
    this.muted = !this.muted;
    this.#applyMaster();
    return this.muted;
  }

  setMood(mood) {
    this.mood = mood;
  }

  setIntensity(x) {
    this.intensity = Math.max(0, Math.min(1, x));
  }

  setDanger(x) {
    this.danger = x;
  }

  setStorm(x) {
    if (!this.ctx) return;
    const t = this.ctx.currentTime;
    this.rainGain.gain.setTargetAtTime(0.16 * x, t, 1.5);
    this.windGain.gain.setTargetAtTime(0.07 * x, t, 1.5);
  }

  /** Continuous lamp hum and sizzle; call every frame. */
  setBeam(power, focus, burning) {
    if (!this.ctx) return;
    const t = this.ctx.currentTime;
    this.humGain.gain.setTargetAtTime((0.02 + (focus ? 0.06 : 0)) * power, t, 0.12);
    this.sizzleGain.gain.setTargetAtTime(Math.min(0.11, burning * 0.05), t, 0.05);
  }

  // ---- effects -------------------------------------------------------------

  kill(size = 1) {
    this.#fx((t) => {
      this.#noiseShot(t, 0.45 + size * 0.15, 'bandpass', 2600, 240, 1.1, 0.2 * size);
      this.#tone(t, 'sine', 150, 38, 0.4, 0.16 * Math.min(2, size));
    });
  }

  flareLaunch() {
    this.#fx((t) => {
      this.#noiseShot(t, 0.7, 'bandpass', 500, 3400, 2, 0.18, 0.06);
      this.#tone(t, 'sine', 320, 1150, 0.6, 0.035, 0.05);
    });
  }

  flareBurst() {
    this.#fx((t) => {
      this.#noiseShot(t, 1.3, 'lowpass', 2800, 260, 0.7, 0.34);
      for (let i = 0; i < 14; i++) this.#noiseShot(t + Math.random() * 1.4, 0.03, 'highpass', 3200, 0, 0.7, 0.1);
    });
  }

  horn() {
    this.#fx((t) => {
      const f = this.#filter('lowpass', 520, 2);
      const g = this.ctx.createGain();
      g.gain.setValueAtTime(0.0001, t);
      g.gain.exponentialRampToValueAtTime(0.3, t + 0.28);
      g.gain.setValueAtTime(0.3, t + 1.7);
      g.gain.exponentialRampToValueAtTime(0.0001, t + 2.7);
      for (const hz of [73.42, 110, 110.6]) {
        const o = this.ctx.createOscillator();
        o.type = 'sawtooth';
        o.frequency.value = hz;
        o.connect(f);
        o.start(t);
        o.stop(t + 2.8);
      }
      f.connect(g).connect(this.sfx);
      this.#tone(t, 'sine', 55, 55, 2.4, 0.25, 0.3);
    });
  }

  bell(pitch = 1) {
    this.#fx((t) => {
      this.#fm(t, 1046.5 * pitch, 0.1);
      this.#fm(t + 0.3, 1318.5 * pitch, 0.08);
    });
  }

  dawn() {
    this.#fx((t) => [698.46, 880, 1046.5, 1396.9].forEach((f, i) => this.#fm(t + i * 0.36, f, 0.07)));
  }

  wreck() {
    this.#fx((t) => {
      this.#noiseShot(t, 0.8, 'lowpass', 1000, 110, 1, 0.42);
      this.#tone(t + 0.05, 'sawtooth', 170, 52, 1.0, 0.05, 0.02);
    });
  }

  thunder(delay, power = 1) {
    this.#fx((t) => {
      this.#noiseShot(t, 0.3, 'lowpass', 3800, 700, 0.5, 0.3 * power);
      this.#noiseShot(t + 0.04, 4.8, 'lowpass', 750, 55, 0.6, 0.5 * power, 0.3);
    }, delay);
  }

  hit() {
    this.#fx((t) => {
      this.#tone(t, 'sine', 95, 28, 0.7, 0.42);
      this.#noiseShot(t, 0.3, 'highpass', 5200, 0, 0.6, 0.14);
    });
  }

  latch() {
    this.#fx((t) => {
      this.#tone(t, 'sine', 240, 168, 0.6, 0.05, 0.05);
      this.#tone(t, 'sine', 247, 173, 0.6, 0.05, 0.05);
    });
  }

  overheat() {
    this.#fx((t) => this.#noiseShot(t, 1.6, 'highpass', 2400, 6500, 0.5, 0.16, 0.02));
  }

  roar() {
    this.#fx((t) => {
      const f = this.#filter('lowpass', 380, 3);
      const g = this.ctx.createGain();
      g.gain.setValueAtTime(0.0001, t);
      g.gain.exponentialRampToValueAtTime(0.38, t + 0.4);
      g.gain.exponentialRampToValueAtTime(0.0001, t + 3);
      const trem = this.ctx.createGain();
      const lfo = this.ctx.createOscillator();
      lfo.frequency.value = 17;
      const depth = this.ctx.createGain();
      depth.gain.value = 0.5;
      lfo.connect(depth).connect(trem.gain);
      lfo.start(t);
      lfo.stop(t + 3.1);
      for (const hz of [46, 47.3, 69]) {
        const o = this.ctx.createOscillator();
        o.type = 'sawtooth';
        o.frequency.setValueAtTime(hz, t);
        o.frequency.linearRampToValueAtTime(hz * 0.8, t + 3);
        o.connect(f);
        o.start(t);
        o.stop(t + 3.1);
      }
      f.connect(trem).connect(g).connect(this.sfx);
      this.#noiseShot(t, 2.6, 'lowpass', 520, 120, 0.8, 0.25, 0.3);
    });
  }

  click() {
    this.#fx((t) => this.#tone(t, 'sine', 1400, 900, 0.06, 0.04));
  }

  buy() {
    this.#fx((t) => {
      this.#tone(t, 'sine', 880, 880, 0.3, 0.07);
      this.#tone(t + 0.09, 'sine', 1320, 1320, 0.4, 0.06);
    });
  }

  lose() {
    this.#fx((t) => [220, 174.61, 146.83, 110].forEach((f, i) => this.#tone(t + i * 0.5, 'triangle', f, f * 0.98, 1.6, 0.07, 0.05)));
  }

  // ---- internals -----------------------------------------------------------

  #fx(play, delay = 0) {
    if (!this.ctx || this.ctx.state !== 'running') return;
    play(this.ctx.currentTime + delay + 0.005);
  }

  #applyMaster() {
    if (!this.ctx) return;
    this.master.gain.setTargetAtTime(this.muted ? 0 : this.volume, this.ctx.currentTime, 0.05);
  }

  #bus(gain, send) {
    const g = this.ctx.createGain();
    g.gain.value = gain;
    g.connect(this.master);
    if (send) {
      const s = this.ctx.createGain();
      s.gain.value = send;
      g.connect(s).connect(this.verbIn);
    }
    return g;
  }

  #filter(type, freq, q = 0.7) {
    const f = this.ctx.createBiquadFilter();
    f.type = type;
    f.frequency.value = freq;
    f.Q.value = q;
    return f;
  }

  #noiseBuffer(seconds) {
    const ctx = this.ctx;
    const buf = ctx.createBuffer(1, ctx.sampleRate * seconds, ctx.sampleRate);
    const d = buf.getChannelData(0);
    for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;
    return buf;
  }

  #impulse(seconds, decay) {
    const ctx = this.ctx;
    const len = ctx.sampleRate * seconds;
    const buf = ctx.createBuffer(2, len, ctx.sampleRate);
    for (let c = 0; c < 2; c++) {
      const d = buf.getChannelData(c);
      for (let i = 0; i < len; i++) d[i] = (Math.random() * 2 - 1) * (1 - i / len) ** decay;
    }
    return buf;
  }

  #loopNoise() {
    const src = this.ctx.createBufferSource();
    src.buffer = this.noise;
    src.loop = true;
    src.start(0, Math.random() * 3);
    return src;
  }

  #lfo(freq, depth, target) {
    const o = this.ctx.createOscillator();
    o.frequency.value = freq;
    const g = this.ctx.createGain();
    g.gain.value = depth;
    o.connect(g).connect(target);
    o.start();
  }

  #ambience() {
    const ctx = this.ctx;
    this.rainGain = ctx.createGain();
    this.rainGain.gain.value = 0.16;
    this.#loopNoise().connect(this.#filter('highpass', 1100)).connect(this.#filter('lowpass', 8000)).connect(this.rainGain).connect(this.amb);

    const sea = ctx.createGain();
    sea.gain.value = 0.3;
    this.#loopNoise().connect(this.#filter('lowpass', 420)).connect(sea).connect(this.amb);
    this.#lfo(0.085, 0.18, sea.gain);

    this.windGain = ctx.createGain();
    this.windGain.gain.value = 0.07;
    const wind = this.#filter('bandpass', 520, 5);
    this.#lfo(0.05, 300, wind.frequency);
    this.#loopNoise().connect(wind).connect(this.windGain).connect(this.amb);
  }

  #hum() {
    const ctx = this.ctx;
    this.humGain = ctx.createGain();
    this.humGain.gain.value = 0;
    const f = this.#filter('lowpass', 480);
    for (const [type, hz] of [['sine', 55], ['triangle', 110.4]]) {
      const o = ctx.createOscillator();
      o.type = type;
      o.frequency.value = hz;
      o.connect(f);
      o.start();
    }
    f.connect(this.humGain).connect(this.sfx);
    this.sizzleGain = ctx.createGain();
    this.sizzleGain.gain.value = 0;
    this.#loopNoise().connect(this.#filter('bandpass', 4800, 1.2)).connect(this.sizzleGain).connect(this.sfx);
  }

  #schedule() {
    const ctx = this.ctx;
    if (!ctx || ctx.state !== 'running') return;
    if (this.chordAt < ctx.currentTime) this.chordAt = ctx.currentTime + 0.1;
    while (this.chordAt < ctx.currentTime + 1) {
      this.#chord(this.chordAt);
      this.chordAt += BAR;
    }
  }

  #chord(t) {
    const dawn = this.mood === 'dawn';
    const prog = dawn ? DAWN : NIGHT;
    const ch = prog[this.chordIdx++ % prog.length];
    const cutoff = 360 + this.intensity * 1500 + (dawn ? 700 : 0);
    for (const f of ch.notes) this.#pad(t, f, cutoff);
    this.#pad(t, ch.root, 260, 'sine', 0.07);
    const scale = dawn ? SCALE_DAWN : SCALE_NIGHT;
    const plucks = 2 + Math.floor(Math.random() * (2 + this.intensity * 4));
    for (let i = 0; i < plucks; i++) {
      const when = t + (Math.floor(Math.random() * 16) / 16) * BAR;
      this.#pluck(when, pick(scale) * (Math.random() < 0.2 ? 2 : 1));
    }
    if (this.danger > 0.5 && !dawn) {
      for (let b = 0; b < 8; b++) {
        this.#tone(t + b, 'sine', 62, 34, 0.25, 0.14 * this.danger);
        this.#tone(t + b + 0.28, 'sine', 58, 32, 0.22, 0.1 * this.danger);
      }
    }
  }

  #pad(t, f, cutoff, type = 'sawtooth', level = 0.032) {
    const ctx = this.ctx;
    const g = ctx.createGain();
    g.gain.setValueAtTime(0, t);
    g.gain.linearRampToValueAtTime(level, t + 2.5);
    g.gain.setValueAtTime(level, t + BAR - 0.5);
    g.gain.linearRampToValueAtTime(0, t + BAR + 2.5);
    const filt = this.#filter('lowpass', cutoff);
    for (const d of type === 'sine' ? [0] : [-7, 7]) {
      const o = ctx.createOscillator();
      o.type = type;
      o.frequency.value = f;
      o.detune.value = d;
      o.connect(filt);
      o.start(t);
      o.stop(t + BAR + 2.6);
    }
    filt.connect(g).connect(this.music);
  }

  #pluck(t, f) {
    const o = this.ctx.createOscillator();
    o.type = 'triangle';
    o.frequency.value = f;
    const g = this.ctx.createGain();
    g.gain.setValueAtTime(0.0001, t);
    g.gain.exponentialRampToValueAtTime(0.045, t + 0.01);
    g.gain.exponentialRampToValueAtTime(0.0001, t + 1.8);
    o.connect(g);
    g.connect(this.music);
    g.connect(this.delay);
    o.start(t);
    o.stop(t + 1.9);
  }

  #fm(t, f, peak) {
    const ctx = this.ctx;
    const car = ctx.createOscillator();
    car.frequency.value = f;
    const mod = ctx.createOscillator();
    mod.frequency.value = f * 3.5;
    const idx = ctx.createGain();
    idx.gain.setValueAtTime(f * 2.2, t);
    idx.gain.exponentialRampToValueAtTime(1, t + 2.2);
    mod.connect(idx).connect(car.frequency);
    const g = ctx.createGain();
    g.gain.setValueAtTime(0.0001, t);
    g.gain.exponentialRampToValueAtTime(peak, t + 0.005);
    g.gain.exponentialRampToValueAtTime(0.0001, t + 2.6);
    car.connect(g).connect(this.sfx);
    car.start(t);
    mod.start(t);
    car.stop(t + 2.7);
    mod.stop(t + 2.7);
  }

  #tone(t, type, f0, f1, dur, peak, attack = 0.005) {
    const o = this.ctx.createOscillator();
    o.type = type;
    o.frequency.setValueAtTime(f0, t);
    if (f1 && f1 !== f0) o.frequency.exponentialRampToValueAtTime(f1, t + dur);
    const g = this.ctx.createGain();
    g.gain.setValueAtTime(0.0001, t);
    g.gain.exponentialRampToValueAtTime(peak, t + attack);
    g.gain.exponentialRampToValueAtTime(0.0001, t + attack + dur);
    o.connect(g).connect(this.sfx);
    o.start(t);
    o.stop(t + attack + dur + 0.05);
  }

  #noiseShot(t, dur, type, f0, f1, q, peak, attack = 0.005) {
    const src = this.ctx.createBufferSource();
    src.buffer = this.noise;
    const f = this.#filter(type, f0, q);
    f.frequency.setValueAtTime(f0, t);
    if (f1) f.frequency.exponentialRampToValueAtTime(f1, t + dur);
    const g = this.ctx.createGain();
    g.gain.setValueAtTime(0.0001, t);
    g.gain.exponentialRampToValueAtTime(peak, t + attack);
    g.gain.exponentialRampToValueAtTime(0.0001, t + attack + dur);
    src.connect(f).connect(g).connect(this.sfx);
    src.start(t, Math.random() * 2.5);
    src.stop(t + attack + dur + 0.05);
  }
}
