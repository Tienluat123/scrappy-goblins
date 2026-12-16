import { addOsc, decay, drive, filter, glide, metal, mix, noise, pluck, tone, voice } from './synth.mjs';

const thump = (seconds, from, to, gain = 1) => addOsc(tone(seconds), { freq: t => glide(from, to, t / (seconds * 0.6)), level: t => decay(t, seconds, 0.002, 5) * gain });
const hiss = (seconds, type, freq, seed, shape = 6, q = 0.8) => filter(noise(seconds, t => decay(t, seconds, 0.002, shape), seed), type, freq, q);
const chime = (notes, step, kind = 'triangle', ring = 0.4) => {
  const out = tone(step * notes.length + ring);
  notes.forEach((f, i) => { addOsc(out, { kind, freq: () => f, level: t => decay(t, ring, 0.003, 5) * 0.5, at: i * step }); addOsc(out, { freq: () => f * 2, level: t => decay(t, ring * 0.6, 0.003, 6) * 0.2, at: i * step }); });
  return out;
};

function explosion(seconds, low, seed) {
  const out = tone(seconds);
  mix(out, thump(seconds * 0.8, low * 3.2, low, 1.1));
  mix(out, filter(noise(seconds, t => decay(t, seconds, 0.002, 5.5), seed), 'low', t => glide(5200, 180, t / (seconds * 0.55)), 0.9), 1.5);
  mix(out, hiss(0.06, 'high', 2500, seed + 1), 0.8);
  mix(out, filter(noise(seconds, t => (t > seconds * 0.2 ? decay(t - seconds * 0.2, seconds * 0.75, 0.05, 4) : 0), seed + 2), 'band', 420, 0.7), 0.5);
  return drive(out, 2.2);
}

/** File name to samples. Names follow docs/asset-list/asset-register.csv. */
export const EFFECTS = {
  SFX_Footstep: () => mix(mix(tone(0.12), hiss(0.09, 'low', 900, 3, 7), 1), thump(0.1, 170, 80, 0.7)),
  SFX_Jump: () => { const out = addOsc(tone(0.26), { kind: 'triangle', freq: t => glide(210, 620, t / 0.2), level: t => decay(t, 0.25, 0.01, 3) }); return mix(out, hiss(0.14, 'band', 1500, 5, 5), 0.5); },
  SFX_Landing: () => mix(mix(tone(0.26), thump(0.22, 190, 55, 1.1)), hiss(0.22, 'low', 1300, 7, 6), 0.9),
  SFX_WeaponFireSmall: () => { // rubber band snap and twang
    const out = tone(0.36);
    mix(out, hiss(0.035, 'high', 1800, 9, 5), 1.1); mix(out, pluck(196, 0.3, 0.8, 4), 0.8);
    return addOsc(out, { kind: 'triangle', freq: t => glide(820, 240, t / 0.12), level: t => decay(t, 0.16, 0.002, 4) * 0.6 });
  },
  SFX_WeaponFireHeavy: () => { const out = mix(tone(0.6), thump(0.5, 260, 48, 1.3)); mix(out, hiss(0.5, 'low', t => glide(4200, 300, t / 0.3), 11, 5), 1.2); return drive(mix(out, metal(0.4, 310, 0.25, 12)), 2); },
  SFX_ExplosionSmall: () => explosion(0.8, 46, 21),
  SFX_ExplosionLarge: () => explosion(1.7, 33, 31),
  SFX_MechanicalFire: () => { const out = tone(0.34); for (let i = 0; i < 3; i++) { mix(out, metal(0.09, 900 + i * 130, 0.5, 40 + i), 1, i * 0.045); mix(out, hiss(0.03, 'high', 2000, 44 + i), 0.5, i * 0.045); } return mix(out, thump(0.2, 240, 70, 1), 1, 0.12); },
  SFX_CharacterHit: () => { const out = mix(tone(0.24), thump(0.2, 320, 75, 1.2)); return mix(out, hiss(0.1, 'band', 1100, 51, 6), 1.4); },
  SFX_CharacterDeath: () => { const out = addOsc(tone(0.85), { kind: 'triangle', freq: t => glide(560, 90, t / 0.7) * (1 + 0.06 * Math.sin(t * 55)), level: t => decay(t, 0.8, 0.01, 2.6) * 0.8 }); return mix(out, hiss(0.3, 'low', 900, 53), 0.9, 0.5); },
  SFX_Digging: () => { const out = tone(0.22); for (let i = 0; i < 4; i++) mix(out, hiss(0.06, 'band', 700 + i * 260, 60 + i, 5, 1.2), 0.9, i * 0.032); return mix(mix(out, thump(0.12, 150, 70, 0.6)), metal(0.08, 1400, 0.12, 64)); },
  SFX_ItemPickup: () => chime([659, 988], 0.07, 'triangle', 0.22),
  SFX_Crafting: () => { const out = tone(1); [0, 0.2, 0.4].forEach((at, i) => { mix(out, metal(0.28, 620 + i * 90, 0.8, 70 + i), 1, at); mix(out, hiss(0.04, 'high', 2500, 74 + i), 0.4, at); }); return mix(out, chime([784, 1175], 0.08, 'triangle', 0.3), 0.7, 0.58); },
  SFX_ChestOpening: () => { const out = tone(1.05); addOsc(out, { kind: 'saw', freq: t => 90 + 60 * t + 12 * Math.sin(t * 70), level: t => (t < 0.34 ? 0.22 * Math.sin(Math.PI * t / 0.34) : 0) }); return mix(filter(out, 'band', 900, 1.5), chime([523, 659, 784, 1047], 0.075, 'triangle', 0.4), 1, 0.32); },
  SFX_AbilityActivation: () => { const out = addOsc(tone(0.6), { kind: 'saw', freq: t => glide(140, 900, t / 0.4), level: t => decay(t, 0.55, 0.03, 2.6) * 0.5 }); return mix(filter(out, 'low', t => glide(500, 6000, t / 0.35), 2.5), chime([880, 1320], 0.06, 'sine', 0.3), 0.6, 0.25); },
  SFX_UIClick: () => mix(mix(tone(0.07), hiss(0.012, 'high', 3000, 81, 4), 0.5), addOsc(tone(0.07), { kind: 'triangle', freq: t => glide(1250, 760, t / 0.04), level: t => decay(t, 0.06, 0.001, 5) })),
  SFX_TurnTransition: () => { const out = tone(0.75); mix(out, metal(0.6, 392, 0.6, 91)); return mix(out, metal(0.6, 587, 0.6, 92), 1, 0.13); },
  SFX_EventWarning: () => { const out = tone(1.1); for (let i = 0; i < 3; i++) addOsc(out, { kind: 'square', freq: t => (t < 0.15 ? 740 : 554), level: t => (t < 0.3 ? 0.4 * Math.min(1, t / 0.01, (0.3 - t) / 0.02) : 0), at: i * 0.36 }); return filter(out, 'low', 2600, 1); },
  SFX_ImpactSolid: () => mix(mix(tone(0.2), metal(0.12, 780, 0.5, 95)), thump(0.12, 260, 110, 0.9)),

  VOX_Attack: () => voice(0.36, t => glide(190, 330, t / 0.14) * (t > 0.2 ? 0.86 : 1), [[0, 'i'], [0.07, 'a'], [0.36, 'a']], t => decay(t, 0.36, 0.015, 2.2), 101, 0.3),
  VOX_Hurt: () => voice(0.32, t => glide(360, 170, t / 0.28), [[0, 'a'], [0.14, 'o'], [0.32, 'u']], t => decay(t, 0.32, 0.008, 2.4), 102, 0.4),
  VOX_Death: () => voice(1.05, t => glide(430, 105, t / 0.95) * (1 + 0.07 * Math.sin(t * 42)), [[0, 'a'], [0.45, 'a'], [0.8, 'o'], [1.05, 'u']], t => decay(t, 1.05, 0.02, 1.6), 103, 0.4),
  VOX_Cheer: () => { const out = tone(1.15); [0, 0.17, 0.34].forEach((at, i) => mix(out, voice(0.15, t => 270 + i * 30 - t * 260, [[0, 'e'], [0.15, 'e']], t => decay(t, 0.15, 0.02, 2), 104 + i, 0.3), 0.85, at)); return mix(out, voice(0.6, t => glide(250, 410, t / 0.25), [[0, 'i'], [0.12, 'a'], [0.6, 'a']], t => decay(t, 0.6, 0.03, 1.8), 108, 0.3), 1, 0.52); },
};
