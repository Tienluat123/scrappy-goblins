import { RATE, addOsc, decay, drive, filter, glide, metal, noise, osc, pluck, random, tone, voice } from './synth.mjs';

// A junkyard band: banjo, kazoo, tuba and struck scrap. Every battle theme has a second file of the same length,
// the "intense" layer, which the game fades in over the first one late in a match.
const SCALES = { minor: [0, 2, 3, 5, 7, 8, 10], dorian: [0, 2, 3, 5, 7, 9, 10], phrygian: [0, 1, 4, 5, 7, 8, 10], mixolydian: [0, 2, 4, 5, 7, 9, 10], major: [0, 2, 4, 5, 7, 9, 11] };

class Band {
  constructor({ bpm, root, scale, bars, swing = 0, loop = true, seed = 1 }) {
    Object.assign(this, { root, swing, loop, scale: SCALES[scale], rnd: random(seed) });
    this.eighth = 30 / bpm;
    this.length = Math.round(bars * 8 * this.eighth * RATE) + (loop ? 0 : RATE);
    this.left = new Float32Array(this.length); this.right = new Float32Array(this.length);
    this.cache = new Map();
  }
  hz(degree, octave = 0) { const d = degree - 1, o = Math.floor(d / 7); return 440 * 2 ** ((this.root + this.scale[d - o * 7] + 12 * (o + octave) - 69) / 12); }
  time(step) { const odd = Math.floor(step) % 2 === 1 ? this.swing : 0; return (step + odd) * this.eighth; }
  /** Adds a sound; in a loop its tail wraps to the start, so the loop point has no gap. */
  put(samples, step, gain, pan = 0) {
    const start = Math.round(this.time(step) * RATE), l = gain * Math.sqrt((1 - pan) / 2), r = gain * Math.sqrt((1 + pan) / 2);
    for (let i = 0; i < samples.length; i++) {
      let k = start + i; if (k >= this.length) { if (!this.loop) break; k %= this.length; }
      this.left[k] += samples[i] * l; this.right[k] += samples[i] * r;
    }
  }
  sound(key, make) { if (!this.cache.has(key)) this.cache.set(key, make()); return this.cache.get(key); }

  banjo(freq, step, gain, pan) { this.put(this.sound(`b${freq}`, () => pluck(freq, 0.7, 0.75, Math.round(freq))), step, gain, pan); }
  tuba(freq, step, steps, gain) {
    const s = steps * this.eighth;
    this.put(this.sound(`t${freq}/${steps}`, () => { const o = tone(s + 0.05), level = t => Math.min(1, t / 0.02) * Math.exp(-1.6 * t / s) * Math.min(1, Math.max(0, (s + 0.05 - t) / 0.05)); addOsc(o, { kind: 'saw', freq: () => freq, level }); addOsc(o, { freq: () => freq, level: t => level(t) * 0.9 }); return filter(o, 'low', t => 260 + 700 * Math.exp(-t * 14), 1); }), step, gain, 0);
  }
  kazoo(freq, step, steps, gain, pan = 0) {
    const s = steps * this.eighth * 0.94;
    this.put(this.sound(`k${freq}/${steps}`, () => {
      const o = tone(s + 0.06); let phase = 0;
      for (let i = 0; i < o.length; i++) { const t = i / RATE, vib = 1 + 0.011 * Math.min(1, t / 0.25) * Math.sin(t * 36); phase += freq * (t < 0.03 ? 0.96 + t * 1.33 : 1) * vib / RATE; o[i] = (osc('saw', phase) * 0.6 + osc('square', phase) * 0.4) * Math.min(1, t / 0.018) * (0.72 + 0.28 * Math.exp(-t * 6)) * Math.min(1, Math.max(0, (s + 0.06 - t) / 0.06)); }
      return filter(filter(o, 'low', 2900, 1.1), 'high', 260, 0.7);
    }), step, gain, pan);
  }
  brass(freqs, step, steps, gain) {
    const s = steps * this.eighth * 0.8;
    this.put(this.sound(`h${freqs}/${steps}`, () => { const o = tone(s + 0.08); for (const f of freqs) for (const d of [0.996, 1.004]) addOsc(o, { kind: 'saw', freq: () => f * d, level: t => Math.min(1, t / 0.025) * Math.min(1, Math.max(0, (s + 0.08 - t) / 0.08)) / freqs.length }); return drive(filter(o, 'low', t => 700 + 2600 * Math.exp(-t * 7), 1.2), 1.6); }), step, gain, 0.15);
  }
  kick(step, gain = 1) { this.put(this.sound('kick', () => addOsc(tone(0.3), { freq: t => 48 + 130 * Math.exp(-t * 34), level: t => decay(t, 0.28, 0.002, 5) })), step, gain); }
  can(step, gain = 1) { this.put(this.sound('can', () => { const o = filter(noise(0.17, t => decay(t, 0.16, 0.001, 6), 5), 'band', 1900, 0.8); metal(0.16, 520, 0.35, 6).forEach((v, i) => { if (i < o.length) o[i] += v; }); return o; }), step, gain, 0.12); }
  shaker(step, gain = 1) { this.put(this.sound('shaker', () => filter(noise(0.05, t => decay(t, 0.05, 0.004, 5), 8), 'high', 6000, 0.8)), step, gain * (0.8 + this.rnd() * 0.4), -0.35); }
  clank(step, gain = 1, freq = 830) { this.put(this.sound(`c${freq}`, () => metal(0.3, freq, 0.7, 9)), step, gain, 0.45); }
  tom(step, gain = 1, freq = 110) { this.put(this.sound(`m${freq}`, () => addOsc(tone(0.26), { freq: t => glide(freq * 1.6, freq, t / 0.08), level: t => decay(t, 0.25, 0.002, 4.5) })), step, gain, -0.2); }
  wave(step, gain, pan) { this.put(this.sound('wave', () => filter(noise(4, t => Math.sin(Math.PI * Math.min(1, t / 4)) ** 2, 21), 'low', t => 350 + 1500 * Math.sin(Math.PI * t / 4) ** 2, 0.7)), step, gain, pan); }
  shout(step, gain) { this.put(this.sound('hey', () => voice(0.22, t => 230 - t * 200, [[0, 'e'], [0.22, 'i']], t => decay(t, 0.22, 0.015, 2.2), 12, 0.3)), step, gain, 0.2); }

  /** "1 . 3 - 5" style line, one token per eighth: a degree, "." to hold, "-" to rest. */
  melody(text, bar, play) {
    const steps = text.replaceAll('|', ' ').trim().split(/\s+/);
    steps.forEach((token, i) => { if (token === '.' || token === '-') return; let n = 1; while (steps[i + n] === '.') n++; play(Number(token), bar * 8 + i, n); });
  }

  /** Short room echo, then scale to the peak. */
  render(peak) {
    for (const [side, taps] of [[this.left, [[1323, 0.16], [2903, 0.11], [5101, 0.07]]], [this.right, [[1571, 0.16], [3271, 0.11], [4759, 0.07]]]]) {
      const dry = side.slice();
      for (const [delay, gain] of taps) for (let i = 0; i < side.length; i++) { const from = i - delay; if (from >= 0 || this.loop) side[i] += dry[(from + side.length) % side.length] * gain; }
    }
    let max = 0; for (const side of [this.left, this.right]) for (const v of side) max = Math.max(max, Math.abs(v));
    for (const side of [this.left, this.right]) for (let i = 0; i < side.length; i++) { side[i] = Math.tanh(side[i] / max * 1.5) / Math.tanh(1.5) * peak; if (!this.loop) side[i] *= Math.min(1, (side.length - i) / (RATE * 0.4)); }
    return [this.left, this.right];
  }
}

const FORM = ['A', 'A', 'B', 'A']; // eight bars each

function backing(band, song, { busy = 1 } = {}) {
  FORM.forEach((part, p) => song.chords[part].forEach((chord, b) => {
    const s = (p * 8 + b) * 8, low = chord > 4 ? chord - 7 : chord, fill = b === 7;
    band.tuba(band.hz(low, -1), s, 2, 0.95); band.tuba(band.hz(low + 4, -2), s + 4, 2, 0.85);
    if (busy > 1) band.tuba(band.hz(low, -1), s + 7, 1, 0.6);
    for (const [off, tones] of [[2, [0, 2]], [3, [4]], [6, [0, 2]], [7, [4]]]) for (const t of tones) band.banjo(band.hz(low + t, 1), s + off, off % 2 ? 0.34 : 0.4, -0.4);
    band.kick(s, 0.95); band.kick(s + 4, 0.8); band.can(s + 2, 0.5); band.can(s + 6, 0.55);
    for (let i = 0; i < 8; i++) band.shaker(s + i, i % 2 ? 0.2 : 0.12);
    if (b % 4 === 3) band.clank(s + 7, 0.22);
    if (fill) for (let i = 0; i < 4; i++) band.tom(s + 6 + i * 0.5, 0.5, 150 - i * 18);
  }));
}

function battle(song) {
  const bars = 32, base = new Band({ ...song, bars }), hot = new Band({ ...song, bars, seed: 2 });
  backing(base, song, { busy: 2 });
  if (song.waves) for (let b = 0; b < bars; b += 4) base.wave(b * 8, 0.5, b % 8 ? 0.5 : -0.5);
  FORM.forEach((part, p) => {
    base.melody(song[part], p * 8, (d, s, n) => p === 1 ? (base.banjo(base.hz(d, 1), s, 0.75, 0.25), base.banjo(base.hz(d, 2), s, 0.3, 0.25)) : base.kazoo(base.hz(d, 1), s, n, 0.3, 0.1));
    song.chords[part].forEach((chord, b) => {
      const s = (p * 8 + b) * 8, low = chord > 4 ? chord - 7 : chord;
      for (let i = 0; i < 16; i++) hot.tom(s + i / 2, i % 4 === 0 ? 0.62 : i % 4 === 2 ? 0.34 : 0.2, i % 8 === 6 ? 130 : 92);
      for (let i = 0; i < 8; i++) hot.banjo(hot.hz(low + [0, 2, 4, 7, 4, 2, 4, 2][i], 2), s + i, 0.3, 0.4);
      hot.kick(s + 3, 0.5); hot.kick(s + 6.5, 0.45); hot.clank(s + 2, 0.22, 640); hot.clank(s + 6, 0.26, 640);
      const chordTones = [low, low + 2, low + 4].map(d => hot.hz(d, 0));
      hot.brass(chordTones, s, 1, 0.5); hot.brass(chordTones, s + 3, 1, 0.45); if (b % 2) hot.brass(chordTones, s + 6, 2, 0.5);
      if (b % 4 === 3) { hot.shout(s + 4, 0.5); hot.shout(s + 6, 0.5); }
    });
  });
  return { base: base.render(0.62), intense: hot.render(0.5) };
}

const THEMES = {
  Battle: { bpm: 132, root: 62, scale: 'dorian', seed: 11, chords: { A: [1, 1, 7, 7, 1, 3, 7, 1], B: [6, 3, 6, 7, 4, 3, 4, 5] },
    A: '1 - 1 3 4 . 5 . | 5 4 3 1 - 0 1 . | 4 - 4 5 4 . 2 . | 0 . 2 . 4 . - . | 1 - 1 3 4 . 5 . | 8 . 7 5 4 . 5 . | 4 2 4 5 2 . 0 . | 0 2 1 . . . - .',
    B: '6 . . 5 6 . 8 . | 7 . 5 . 3 . 5 . | 6 . . 5 6 . 8 . | 9 . 7 8 9 . . . | 8 . . 6 8 . 6 . | 7 . 5 . 3 . 5 . | 6 . 4 . 8 . 6 . | 5 . . . 5 4 3 2' },
  Battle_Volcano: { bpm: 118, root: 57, scale: 'phrygian', seed: 12, chords: { A: [1, 1, 2, 1, 1, 4, 2, 1], B: [4, 1, 4, 1, 6, 6, 2, 5] },
    A: '1 . . 2 3 . 2 1 | 3 . 5 . 3 . - . | 4 . 3 2 4 . 6 . | 5 . 3 . 1 . - . | 1 . . 2 3 . 2 1 | 4 . 6 . 8 . 6 . | 6 5 4 2 4 . 2 . | 1 . . . - 1 2 3',
    B: '8 . 6 . 4 . 6 . | 5 . . 3 5 . . . | 8 . 6 . 9 . 8 . | 8 . 7 6 5 . . . | 6 . 8 . 10 . 8 . | 8 . 6 . 3 . 6 . | 6 . 4 . 2 . 4 . | 5 . . 4 3 2 1 0' },
  Battle_Sea: { bpm: 116, root: 60, scale: 'minor', swing: 0.3, waves: true, seed: 15, chords: { A: [1, 1, 4, 1, 6, 3, 7, 1], B: [3, 7, 6, 3, 4, 1, 7, 5] },
    A: '1 . 3 5 . 3 1 . | 5 . 8 . 7 5 3 . | 4 . 6 8 . 6 4 . | 5 . 3 . 1 . - . | 6 . 8 . 6 5 3 . | 5 . 7 . 5 3 5 . | 4 . 2 0 . 2 4 . | 3 2 1 . . . - .',
    B: '7 . . 5 10 . 7 . | 9 . 7 . 4 . 7 . | 8 . . 6 10 . 8 . | 7 . 5 . 3 . - . | 8 . 6 . 4 . 6 . | 5 . 3 . 5 . 8 . | 7 . 9 . 7 . 4 . | 5 . . . 4 3 2 0' },
};

const MENU = { bpm: 100, root: 55, scale: 'mixolydian', swing: 0.3, seed: 14, chords: { A: [1, 1, 4, 1, 1, 6, 5, 1], B: [4, 1, 4, 5, 4, 1, 2, 5] },
  A: '3 . 5 . 3 2 1 . | - 1 2 3 5 . 3 . | 4 . 6 . 4 . 8 . | 5 . . . 3 . - . | 3 . 5 . 3 2 1 . | 6 . 8 . 6 5 3 . | 2 . 4 . 5 . 4 2 | 1 . . . - . - .',
  B: '6 . 6 8 6 . 4 . | 5 . 3 . 1 . - . | 6 . 6 8 11 . 8 . | 9 . 7 . 5 . - . | 8 . 6 . 4 . 6 . | 5 . 8 . 5 . 3 . | 4 . 2 . 4 . 6 . | 5 . 4 . 2 . - .' };

function menu() {
  const band = new Band({ ...MENU, bars: 32 });
  backing(band, MENU);
  FORM.forEach((part, p) => band.melody(MENU[part], p * 8, (d, s, n) => p === 1 ? band.kazoo(band.hz(d, 1), s, n, 0.22, 0.1) : band.banjo(band.hz(d, 2), s, 0.8, 0.2)));
  return band.render(0.6);
}

function jingle(song) {
  const band = new Band({ ...song, loop: false });
  band.melody(song.tune, 0, (d, s, n) => { band.kazoo(band.hz(d, 1), s, n, 0.34); band.banjo(band.hz(d, 1), s, 0.5, -0.3); });
  for (const [s, chord, n] of song.hits) { band.brass([chord, chord + 2, chord + 4].map(d => band.hz(d, 0)), s, n, 0.5); band.tuba(band.hz(chord, -1), s, n, 0.9); band.kick(s, 0.9); }
  if (song.cheer) { band.clank(song.cheer, 0.4); band.can(song.cheer, 0.6); }
  return band.render(0.75);
}

/** File name to a function that returns the left and right channels. */
export function tracks() {
  const list = {
    BGM_MainMenu: menu,
    BGM_Victory: () => jingle({ bpm: 150, root: 62, scale: 'major', bars: 3, tune: '5 5 5 8 . 7 8 9 | 10 . . 9 10 . . . | . . . . - - - -', hits: [[0, 1, 2], [3, 4, 2], [8, 1, 3], [12, 1, 6]], cheer: 12 }),
    BGM_Defeat: () => jingle({ bpm: 92, root: 57, scale: 'minor', bars: 2, tune: '5 . 4 . 3 . 2 . | 1 . . . . . - -', hits: [[0, 1, 2], [2, 7, 2], [4, 6, 2], [6, 5, 2], [8, 1, 6]] }),
  };
  for (const [name, song] of Object.entries(THEMES)) {
    let made; const get = () => (made ??= battle(song));
    list[`BGM_${name}`] = () => get().base; list[`BGM_${name}_Intense`] = () => get().intense;
  }
  return list;
}
