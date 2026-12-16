// Small synthesiser shared by the effects and the music. Deterministic: the same source always gives the same files.
export const RATE = 44100;
const TAU = Math.PI * 2;

export function random(seed) {
  let a = seed >>> 0;
  return () => { a = (a + 0x6d2b79f5) >>> 0; let t = Math.imul(a ^ (a >>> 15), 1 | a); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
}

export const tone = seconds => new Float32Array(Math.round(seconds * RATE));
/** Value that slides from a to b, exponentially for frequencies. */
export const glide = (a, b, t) => a * Math.pow(b / a, Math.min(1, Math.max(0, t)));
/** Attack, then exponential decay; reaches silence at the end. */
export const decay = (t, length, attack = 0.004, shape = 5) => t >= length ? 0 : Math.min(1, t / attack) * Math.exp(-shape * t / length) * Math.min(1, (length - t) / 0.01);

export function osc(kind, phase) {
  const p = phase - Math.floor(phase);
  switch (kind) {
    case 'saw': return 2 * p - 1;
    case 'square': return p < 0.5 ? 1 : -1;
    case 'triangle': return 4 * Math.abs(p - 0.5) - 1;
    default: return Math.sin(TAU * p);
  }
}

/** Adds an oscillator whose frequency and level are functions of time in seconds. */
export function addOsc(out, { kind = 'sine', freq, level, at = 0 }) {
  let phase = 0;
  for (let i = Math.round(at * RATE), n = 0; i < out.length; i++, n++) {
    const t = n / RATE;
    phase += freq(t) / RATE;
    out[i] += osc(kind, phase) * level(t);
  }
  return out;
}

/** State variable filter; frequency may move over time. */
export function filter(input, type, freq, q = 0.8) {
  const out = new Float32Array(input.length);
  let low = 0, band = 0;
  for (let i = 0; i < input.length; i++) {
    const f = typeof freq === 'function' ? freq(i / RATE) : freq;
    const g = Math.tan(Math.PI * Math.min(f, RATE * 0.45) / RATE), k = 1 / q, a = 1 / (1 + g * (g + k));
    const v3 = input[i] - low, v1 = a * band + a * g * v3, v2 = low + a * g * band + a * g * g * v3;
    band = 2 * v1 - band; low = 2 * v2 - low;
    out[i] = type === 'low' ? v2 : type === 'band' ? v1 * k : input[i] - k * v1 - v2;
  }
  return out;
}

export function noise(seconds, level, seed = 1) {
  const rnd = random(seed), out = tone(seconds);
  for (let i = 0; i < out.length; i++) out[i] = (rnd() * 2 - 1) * level(i / RATE);
  return out;
}

export function mix(out, input, gain = 1, at = 0) {
  const start = Math.round(at * RATE);
  for (let i = 0; i < input.length && start + i < out.length; i++) out[start + i] += input[i] * gain;
  return out;
}

export function drive(out, amount) {
  for (let i = 0; i < out.length; i++) out[i] = Math.tanh(out[i] * amount) / Math.tanh(amount);
  return out;
}

/** Struck metal: partials that are not whole multiples, the higher ones fading first. */
export function metal(seconds, base, level = 1, seed = 1) {
  const out = tone(seconds), rnd = random(seed);
  for (const [ratio, gain] of [[1, 1], [2.76, 0.6], [5.4, 0.35], [8.93, 0.22], [11.3, 0.12]]) {
    const f = base * ratio * (1 + (rnd() - 0.5) * 0.02);
    if (f < RATE * 0.45) addOsc(out, { freq: () => f, level: t => decay(t, seconds / Math.sqrt(ratio), 0.001, 6) * gain * level });
  }
  return out;
}

/** Karplus-Strong string. The string length is a whole number of samples, so the result is resampled to the exact pitch. */
export function pluck(freq, seconds, bright = 0.5, seed = 1) {
  const size = Math.max(2, Math.ceil(RATE / freq)), speed = freq / (RATE / (size - 0.5)), line = new Float32Array(size), rnd = random(seed);
  const raw = new Float32Array(Math.ceil(seconds * RATE * speed) + 2), out = tone(seconds);
  let last = 0;
  for (let i = 0; i < size; i++) { const w = rnd() * 2 - 1; last += (w - last) * (0.25 + 0.75 * bright); line[i] = last; }
  for (let i = 0; i < raw.length; i++) {
    const p = i % size, v = line[p];
    line[p] = (v + line[(p + 1) % size]) * 0.498;
    raw[i] = v;
  }
  for (let i = 0; i < out.length; i++) {
    const at = i * speed, k = Math.floor(at), u = at - k;
    out[i] = (raw[k] * (1 - u) + raw[k + 1] * u) * Math.min(1, (out.length - i) / 400);
  }
  return out;
}

const VOWELS = { a: [780, 1250, 2600], e: [480, 1850, 2550], i: [320, 2300, 3000], o: [480, 850, 2500], u: [340, 720, 2400] };
/**
 * Goblin voice: a rough buzz through three moving vowel resonances.
 * pitch and level are functions of time; vowels is [[time, letter], ...].
 */
export function voice(seconds, pitch, vowels, level, seed = 1, rough = 0.25) {
  const buzz = tone(seconds), rnd = random(seed);
  let phase = 0, jitter = 0;
  for (let i = 0; i < buzz.length; i++) {
    const t = i / RATE;
    if (i % 90 === 0) jitter = (rnd() - 0.5) * rough;
    phase += pitch(t) * (1 + jitter + 0.02 * Math.sin(TAU * 31 * t)) / RATE;
    const p = phase - Math.floor(phase);
    buzz[i] = ((p < 0.42 ? Math.sin(Math.PI * p / 0.42) : -0.35) + (rnd() - 0.5) * 0.35) * level(t);
  }
  const formant = n => t => {
    let k = 0; while (k < vowels.length - 2 && t > vowels[k + 1][0]) k++;
    const [t0, a] = vowels[k], [t1, b] = vowels[Math.min(k + 1, vowels.length - 1)], u = t1 > t0 ? Math.min(1, Math.max(0, (t - t0) / (t1 - t0))) : 0;
    return VOWELS[a][n] * (1 - u) + VOWELS[b][n] * u;
  };
  const out = tone(seconds);
  mix(out, filter(buzz, 'band', formant(0), 7), 1); mix(out, filter(buzz, 'band', formant(1), 9), 0.75); mix(out, filter(buzz, 'band', formant(2), 9), 0.35);
  return drive(out, 1.8);
}

/** Removes the offset, trims silence and scales to the peak. */
export function finish(out, peak = 0.85) {
  let mean = 0; for (const v of out) mean += v; mean /= out.length;
  let max = 0; for (let i = 0; i < out.length; i++) { out[i] -= mean; max = Math.max(max, Math.abs(out[i])); }
  let end = out.length; while (end > 1 && Math.abs(out[end - 1]) < max * 0.002) end--;
  let start = 0; while (start < end && Math.abs(out[start]) < max * 0.002) start++;
  const cut = out.slice(start, end), fade = Math.min(200, cut.length);
  for (let i = 0; i < cut.length; i++) cut[i] *= peak / max * Math.min(1, (cut.length - 1 - i) / fade);
  return cut;
}

/** 16-bit PCM WAV from one or two channels. */
export function wav(...channels) {
  const n = channels[0].length, c = channels.length, data = Buffer.alloc(44 + n * c * 2);
  data.write('RIFF', 0); data.writeUInt32LE(36 + n * c * 2, 4); data.write('WAVEfmt ', 8); data.writeUInt32LE(16, 16); data.writeUInt16LE(1, 20); data.writeUInt16LE(c, 22);
  data.writeUInt32LE(RATE, 24); data.writeUInt32LE(RATE * c * 2, 28); data.writeUInt16LE(c * 2, 32); data.writeUInt16LE(16, 34); data.write('data', 36); data.writeUInt32LE(n * c * 2, 40);
  for (let i = 0; i < n; i++) for (let k = 0; k < c; k++) data.writeInt16LE(Math.round(Math.max(-1, Math.min(1, channels[k][i])) * 32767), 44 + (i * c + k) * 2);
  return data;
}
