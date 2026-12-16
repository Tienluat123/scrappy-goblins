// The 16 clips of each hero, 10 FPS. Every frame is an offset from the rest pose in heroes.mjs.
import { REST } from './heroes.mjs';

const up = v => Math.max(0, v);
/** Foot angle in a step: steep while the foot is lifted, less while it pushes off. */
const footAngle = (lifted, pushing, steep, push) => {
  if (lifted) return steep;
  return pushing ? push : 0;
};
const w = (i, k, f = 0) => Math.sin((i / k + f) * Math.PI * 2);
const BRUISER_AIM = { lean: 2, hx: 3, near: [184, 182], nb: [-8, 24], nrot: -12, far: [214, 188], fb: [4, 12], brow: 3, eyes: 'open', pk: 3, sho: -10, fa: [112, 0, 0], fb2: [168, 0, 0], grip: 0 };
const BRUISER = {
  Idle: {
    loop: 1,
    f: 6,
    p: i => {
      const b = w(i, 6),
        l = w(i, 6, -0.15);
      return {
        y: 2 + 2 * b,
        sq: 1 - 0.012 * b,
        hy: 1.6 * l,
        hr: 0.8 * l,
        ear: 4 * w(i, 6, -0.25),
        near: [75, 224 + 1.5 * b],
        far: [201, 216 + 2.4 * l],
        pk: -0.8 * l,
        pky: 1.2 * l,
        eyes: i === 4 ? 'shut' : 'open',
        brow: i === 4 ? 3 : 0,
      };
    },
  },
  Walk: {
    loop: 1,
    f: 8,
    p: i => {
      const s = w(i, 8),
        c = Math.cos((i / 8) * Math.PI * 2),
        bob = -5 * Math.abs(c) + 2;
      return {
        y: bob,
        lean: 6,
        hr: 2 * w(i, 4),
        hy: 1.5 * w(i, 4, 0.1),
        ear: 8 * w(i, 4, -0.1),
        pk: -4 + 3 * w(i, 4, -0.15),
        pky: 2 * w(i, 4, -0.2),
        fa: [120 + 30 * s, -15 * up(c), footAngle(c > 0, s > 0.5, -12, -10)],
        fb2: [160 - 30 * s, -15 * up(-c), footAngle(c < 0, s < -0.5, -12, -10)],
        near: [112 - 30 * s, 206 - 4 * Math.abs(s)],
        nb: [-14, 10],
        nrot: -8 * s,
        far: [196 + 22 * s, 204],
        brow: 2,
        sho: -8 * s,
        grip: -14 + 8 * s,
      };
    },
  },
  Jump: {
    f: 2,
    p: i =>
      [
        { y: 17, sq: 0.9, lean: 8, hy: 3, near: [70, 216], far: [190, 222], ear: 14, eyes: 'open', brow: 4, pk: 6, fa: [114, 0, 0], fb2: [168, 0, 0], grip: -30 },
        {
          y: -9,
          sq: 1.07,
          lean: 5,
          near: [126, 158],
          nb: [-6, 22],
          far: [222, 130],
          fb: [10, 10],
          ear: -22,
          jaw: 8,
          brow: -3,
          pk: -8,
          pky: 6,
          fa: [118, -22, 24],
          fb2: [170, -8, 8],
          grip: 10,
          sho: -20,
        },
      ][i],
  },
  Fall: {
    loop: 1,
    f: 2,
    p: i => ({
      y: -6,
      sq: 1.04,
      hy: -2,
      near: [58, 124 - i * 8],
      nb: [-16, -4],
      nrot: -60,
      far: [226, 116 - i * 8],
      fb: [12, 4],
      ear: 26 + i * 8,
      eyes: 'wide',
      jaw: 9,
      brow: -5,
      pk: 5 + i * 4,
      pky: -6,
      fa: [112, -14 - i * 4, -10],
      fb2: [170, -18 + i * 5, 12],
      grip: -50,
      sho: 30,
    }),
  },
  Land: {
    f: 2,
    p: i =>
      [
        {
          y: 24,
          sq: 0.84,
          lean: 6,
          hy: 6,
          near: [62, 230],
          nb: [-14, -6],
          far: [216, 232],
          fb: [14, -6],
          ear: -24,
          eyes: 'shut',
          jaw: 2,
          brow: 4,
          pk: 9,
          pky: 9,
          fa: [106, 0, 0],
          fb2: [176, 0, 0],
          grip: -10,
        },
        { y: 9, sq: 0.95, lean: 3, hy: 2, near: [72, 226], far: [206, 222], ear: -8, brow: 2, pk: 3, pky: 3, fa: [112, 0, 0], fb2: [170, 0, 0], grip: -10 },
      ][i],
  },
  Aim: { f: 1, p: () => BRUISER_AIM },
  Fire: {
    f: 3,
    p: i =>
      [
        { ...BRUISER_AIM, x: -7, lean: -8, near: [164, 178], far: [198, 180], nrot: -20, hr: -5, ear: 26, eyes: 'shut', jaw: 7, pk: -7, fa: [106, 0, 0], fb2: [172, 0, 0], grip: 12 },
        { ...BRUISER_AIM, x: -4, lean: -3, near: [174, 181], far: [206, 186], ear: 12, jaw: 4, brow: 1, pk: -2, grip: 5 },
        BRUISER_AIM,
      ][i],
  },
  Hit: {
    f: 2,
    p: i =>
      [
        {
          x: -8,
          lean: -15,
          hr: -12,
          hx: -5,
          near: [66, 170],
          nb: [-18, 6],
          nrot: -30,
          far: [226, 160],
          fb: [10, 14],
          ear: 30,
          eyes: 'hurt',
          jaw: 9,
          brow: -2,
          pk: -10,
          fa: [112, 0, 0],
          fb2: [174, -12, -16],
        },
        { x: -4, lean: -7, hr: -5, near: [70, 208], far: [212, 200], ear: 12, eyes: 'hurt', jaw: 4, pk: -3, fa: [114, 0, 0], fb2: [168, 0, 0] },
      ][i],
  },
  // falls on the shield and stays there like a turtle
  Death: {
    f: 6,
    p: i =>
      [
        { x: -2, lean: -12, hr: -10, near: [66, 176], nb: [-16, 4], far: [222, 160], ear: 28, eyes: 'hurt', jaw: 10, fb2: [172, -8, -12] },
        {
          x: 30,
          roll: -30,
          drop: -32,
          hr: -6,
          near: [60, 130],
          nb: [-18, 6],
          nrot: -60,
          far: [226, 120],
          fb: [12, 6],
          ear: 30,
          eyes: 'wide',
          jaw: 11,
          brow: -5,
          fa: [118, -4, -14],
          fb2: [172, -10, -20],
        },
        {
          x: 68,
          roll: -64,
          drop: -84,
          hr: 4,
          near: [70, 104],
          nb: [-18, 0],
          nrot: -80,
          far: [228, 108],
          fb: [12, 0],
          ear: 34,
          eyes: 'wide',
          jaw: 11,
          brow: -5,
          fa: [124, -8, -10],
          fb2: [178, -16, -24],
        },
        {
          x: 88,
          roll: -91,
          drop: -112,
          hy: 4,
          sq: 0.97,
          near: [84, 120],
          nb: [-18, 0],
          nrot: -60,
          far: [226, 150],
          fb: [12, 0],
          ear: -20,
          eyes: 'shut',
          jaw: 6,
          fa: [126, -12, 10],
          fb2: [182, -20, 0],
        },
        { x: 86, roll: -80, drop: -100, near: [70, 150], nb: [-18, 0], nrot: -40, far: [224, 176], fb: [12, 0], ear: 20, eyes: 'dead', jaw: 9, fa: [120, -4, -14], fb2: [176, -10, -20] },
        { x: 88, roll: -90, drop: -112, hy: 2, near: [62, 176], nb: [-16, 0], nrot: -20, far: [216, 200], fb: [10, 0], ear: -6, eyes: 'dead', jaw: 10, fa: [118, -2, 14], fb2: [172, -4, 18] },
      ][i],
  },
  Dig: {
    loop: 1,
    f: 4,
    p: i =>
      [
        { lean: -3, y: 2, near: [158, 160], nb: [-10, 18], far: [206, 158], fb: [6, 12], brow: 3, ear: 8, fa: [110, 0, 0], fb2: [170, 0, 0], grip: -22, pk: -3 },
        { lean: 12, y: 10, hy: 3, near: [172, 190], nb: [-10, 14], far: [214, 202], brow: 5, ear: -6, fa: [108, 0, 0], fb2: [172, 0, 0], grip: 42, pk: 6 },
        { lean: 17, y: 16, sq: 0.95, hy: 5, near: [168, 206], nb: [-12, 8], far: [206, 220], eyes: 'shut', brow: 5, jaw: 2, ear: -16, fa: [106, 0, 0], fb2: [174, 0, 0], grip: 56, pk: 10 },
        { lean: 4, y: 5, near: [164, 176], nb: [-10, 18], far: [212, 178], brow: 2, ear: 10, fa: [110, 0, 0], fb2: [170, 0, 0], grip: -4, pk: 1 },
      ][i],
  },
  Craft: {
    f: 3,
    p: i =>
      [
        { lean: 8, y: 6, hr: 6, look: 3, near: [150, 192], nb: [-6, 20], far: [206, 196], brow: 4 },
        { lean: -2, y: 2, hr: -4, look: 1, near: [52, 104], nb: [-20, 8], nrot: -70, far: [206, 196], brow: -2, jaw: 5, ear: 12, sho: -20 },
        { lean: 13, y: 12, hr: 8, hy: 3, near: [176, 200], nb: [-6, 16], nrot: 10, far: [206, 206], eyes: 'shut', brow: 4, jaw: 2, ear: -18, pk: 6 },
      ][i],
  },
  // Shield Wall: reach back, heave it over, slam; from the slam on the wall is its own object and the back is bare
  Ability: {
    f: 4,
    p: i =>
      [
        { lean: -7, y: 8, hr: -4, near: [50, 132], nb: [-20, 6], nrot: -70, far: [196, 200], brow: 4, eyes: 'open', ear: 12, pk: -6 },
        { lean: 5, y: 20, sq: 0.96, hy: 2, near: [104, 100], nb: [-26, 0], nrot: -30, far: [214, 128], fb: [8, 8], jaw: 9, brow: 3, ear: 18, pk: 38, pkx: 0, pky: -4, sho: -30 },
        { lean: 19, y: 22, sq: 0.9, hy: 5, x: 4, near: [196, 212], nb: [-10, 4], nrot: 30, far: [226, 214], jaw: 10, brow: 5, ear: -26, pack: false, fa: [104, 0, 0], fb2: [176, 0, 0] },
        { lean: 4, y: 6, near: [160, 200], nb: [-10, 18], far: [214, 196], brow: 2, ear: 4, pack: false, fa: [108, 0, 0], fb2: [172, 0, 0] },
      ][i],
  },
  PickUp: {
    f: 4,
    p: i =>
      [
        { lean: 14, y: 14, hy: 3, look: 4, near: [150, 226], nb: [-12, 4], far: [204, 216], brow: -1 },
        { lean: 21, y: 22, sq: 0.92, hy: 6, look: 4, near: [186, 234], nb: [-10, -4], nrot: 14, far: [200, 222], jaw: 3 },
        { lean: 4, y: 6, near: [172, 190], nb: [-6, 20], look: 2, jaw: 5, far: [204, 212] },
        { lean: -3, y: -1, hr: -5, near: [232, 96], nb: [-16, 34], nrot: -60, jaw: 10, ear: 16, brow: -5, far: [200, 214], sho: -30 },
      ][i],
  },
  Throw: {
    f: 4,
    p: i =>
      [
        { lean: -6, y: 4, near: [62, 128], nb: [-18, 8], nrot: -70, far: [216, 176], brow: 3, ear: 8, grip: -40, gy: -6 },
        { lean: -14, y: 9, x: -3, near: [44, 104], nb: [-18, 10], nrot: -90, far: [222, 154], brow: 4, ear: 14, jaw: 3, fb2: [172, -12, -14], pk: -6, grip: -70, gy: -6, sho: 20 },
        { lean: 14, x: 4, near: [234, 128], nb: [-10, 26], nrot: -10, far: [176, 204], jaw: 10, brow: 2, ear: -28, pk: 9, fa: [106, -6, 20], fb2: [176, 0, 0], sho: -40 },
        { lean: 18, y: 9, x: 4, near: [206, 186], nb: [-8, 10], nrot: 30, far: [180, 212], jaw: 5, ear: -10, pk: 7, fa: [106, -3, 14], fb2: [176, 0, 0] },
      ][i],
  },
  Victory: {
    loop: 1,
    f: 6,
    p: i => {
      const b = i % 3;
      return {
        ...[
          { y: 8, sq: 0.95, near: [50, 112], far: [234, 124] },
          { y: -7, sq: 1.05, near: [40, 52], far: [246, 74] },
          { y: 0, sq: 1, near: [44, 80], far: [242, 98] },
        ][b],
        nb: [-18, 4],
        fb: [14, 6],
        nrot: -80,
        fa: [112, b === 1 ? -12 : 0, 0],
        fb2: [170, b === 1 ? -12 : 0, 0],
        jaw: b === 1 ? 11 : 8,
        ear: b === 1 ? 20 : -8,
        hr: i < 3 ? -5 : 5,
        brow: -5,
        eyes: b === 0 ? 'shut' : 'open',
        pk: b === 1 ? -4 : 3,
        sho: 30,
      };
    },
  },
  Defeat: {
    f: 4,
    p: i => ({
      y: 3 + i * 5,
      sq: 1 - i * 0.02,
      lean: 4 + i * 4,
      hy: i * 4,
      hr: 4 + i * 5,
      near: [84 + i * 8, 228],
      far: [198 - i * 2, 220 + i * 3],
      ear: -8 - i * 11,
      eyes: i < 2 ? 'open' : 'shut',
      look: 3,
      brow: i,
      pk: i * 2,
      pky: i * 2,
    }),
  },
};

/** The 16 clips from a hero's own numbers; c = {near,far,fa,fb} rest, aim/back/high/out/low hand spots, and how he moves. */
function clips(c, own) {
  const add = (a, x, y) => [a[0] + x, a[1] + y],
    fa = (x = 0, y = 0, r = 0) => [c.fa + x, y, r],
    fb = (x = 0, y = 0, r = 0) => [c.fb + x, y, r],
    L = c.lean;
  const AIM = { lean: L + 2, hx: 2, near: c.aim, nb: [-6, 16], nrot: -10, far: c.aimFar, fa: fa(-8), fb2: fb(8), brow: 3, grip: 0 };
  return {
    Idle: {
      loop: 1,
      f: 6,
      p: i => {
        const b = w(i, 6),
          l = w(i, 6, -0.15);
        return {
          lean: L,
          y: 1.5 + 1.8 * b * c.bob,
          sq: 1 - 0.012 * b,
          hy: 1.6 * l,
          hr: 1.2 * l,
          ear: 5 * w(i, 6, -0.25),
          near: add(c.near, 0, 1.8 * b),
          far: add(c.far, 0, 2.6 * l),
          pk: -0.8 * l,
          sway: 3 * w(i, 6, -0.3),
          eyes: i === 4 ? 'shut' : 'open',
        };
      },
    },
    Walk: {
      loop: 1,
      f: 8,
      p: i => {
        const s = w(i, 8),
          k = Math.cos((i / 8) * Math.PI * 2);
        return {
          y: (-6 * Math.abs(k) + 2) * c.hop + c.dip,
          lean: L + c.wl,
          roll: c.waddle * s,
          hr: 2 * w(i, 4),
          hy: 1.5 * w(i, 4, 0.1),
          ear: 9 * w(i, 4, -0.1),
          pk: 2.5 * w(i, 4, -0.15),
          sway: c.wl + 6 * w(i, 4, -0.2),
          fa: [c.mid - 8 + c.st * s, -c.lift * up(k), footAngle(k > 0, s > 0.5, -14, -12)],
          fb2: [c.mid + 14 - c.st * s, -c.lift * up(-k), footAngle(k < 0, s < -0.5, -14, -12)],
          near: add(c.carry, -c.sw * s, -3 * Math.abs(s)),
          nb: [-12, 8],
          nrot: -8 * s,
          far: add(c.far, c.sw * 0.8 * s, -4),
          brow: 1,
          grip: -14 + 8 * s,
        };
      },
    },
    Jump: {
      f: 2,
      p: i =>
        [
          { y: 15, sq: 0.9, lean: L + 8, hy: 3, near: add(c.back, 8, 50), far: add(c.far, -10, 14), ear: 14, brow: 4, pk: 5, sway: -4, grip: -30, fa: fa(-4), fb2: fb(4) },
          {
            y: -11,
            sq: 1.07,
            lean: L + 4,
            near: c.carry.map((v, n) => v + [8, -30][n]),
            nb: [-6, 18],
            far: c.far2,
            ear: -22,
            jaw: 7,
            brow: -3,
            pk: -6,
            pky: 4,
            sway: -9,
            fa: fa(-4, -24, 26),
            fb2: fb(8, -9, 8),
            grip: 8,
          },
        ][i],
    },
    Fall: {
      loop: 1,
      f: 2,
      p: i => ({
        y: -7,
        sq: 1.04,
        hy: -2,
        lean: L,
        near: add(c.back, 4, -6 * i),
        nb: [-12, -4],
        nrot: -60,
        far: add(c.far2, 4, -8 * i - 6),
        ear: 26 + i * 8,
        eyes: 'wide',
        jaw: 8,
        brow: -5,
        pk: 3 + i * 3,
        pky: -5,
        sway: 12 + i * 6,
        fa: fa(-6, -14 - i * 5, -10),
        fb2: fb(8, -20 + i * 6, 14),
        grip: -50,
      }),
    },
    Land: {
      f: 2,
      p: i =>
        [
          {
            y: 23,
            sq: 0.83,
            lean: L + 6,
            hy: 5,
            near: add(c.near, -14, 12),
            far: add(c.far, 8, 20),
            ear: -24,
            eyes: 'shut',
            jaw: 2,
            brow: 4,
            pk: 5,
            pky: 8,
            sway: -6,
            fa: fa(-12),
            fb2: fb(14),
            grip: -10,
          },
          { y: 9, sq: 0.95, lean: L + 3, hy: 2, near: add(c.near, -4, 5), far: add(c.far, 2, 8), ear: -8, brow: 2, pk: 2, pky: 3, fa: fa(-6), fb2: fb(8), grip: -10 },
        ][i],
    },
    Aim: { f: 1, p: () => AIM },
    Fire: {
      f: 3,
      p: i =>
        [
          { ...AIM, x: -c.kick, lean: L - c.kick * 1.3, near: add(c.aim, -18, -5), far: add(c.aimFar, -10, -12), nrot: -20, hr: -6, ear: 26, eyes: 'shut', jaw: 7, pk: -5, sway: 12, grip: 13 },
          { ...AIM, x: -c.kick * 0.5, lean: L - 3, near: add(c.aim, -8, -2), ear: 12, jaw: 4, brow: 1, sway: 6, grip: 5 },
          AIM,
        ][i],
    },
    Hit: {
      f: 2,
      p: i =>
        [
          {
            x: -9,
            lean: L - 19,
            hr: -14,
            hx: -5,
            near: add(c.back, 14, 28),
            nb: [-14, 6],
            nrot: -30,
            far: add(c.far2, 0, 20),
            ear: 30,
            eyes: 'hurt',
            jaw: 9,
            brow: -3,
            pk: -5,
            sway: 14,
            fa: fa(-8),
            fb2: fb(14, -13, -18),
          },
          { x: -4, lean: L - 8, hr: -5, near: add(c.near, -8, -12), far: add(c.far, 4, -6), ear: 12, eyes: 'hurt', jaw: 4, sway: 5, fa: fa(-6), fb2: fb(8) },
        ][i],
    },
    Dig: {
      loop: 1,
      f: 4,
      p: i => ({
        nb: [-8, 14],
        fa: fa(-10),
        fb2: fb(10),
        sway: [4, -4, -6, 2][i],
        ...[
          { lean: L - 3, y: 2, near: add(c.aim, -12, -20), far: add(c.aimFar, 0, -20), brow: 3, ear: 8, grip: -22 },
          { lean: L + 13, y: 10, hy: 3, near: add(c.aim, 2, 12), far: add(c.aimFar, 4, 6), brow: 5, ear: -6, pk: 4, grip: 42 },
          { lean: L + 18, y: 15, sq: 0.95, hy: 4, near: add(c.aim, 0, 28), far: add(c.aimFar, 0, 22), eyes: 'shut', brow: 5, jaw: 2, ear: -16, pk: 7, grip: 56 },
          { lean: L + 4, y: 5, near: add(c.aim, -6, -4), far: c.aimFar, brow: 2, ear: 10, grip: -4 },
        ][i],
      }),
    },
    Craft: {
      f: 3,
      p: i =>
        [
          { lean: L + 8, y: 6, hr: 6, look: 3, near: add(c.aim, -12, 14), far: add(c.aimFar, -4, 8), brow: 4 },
          { lean: L - 2, y: 2, hr: -4, near: add(c.back, 0, -14), nb: [-14, 6], nrot: -70, far: add(c.aimFar, -4, 8), brow: -2, jaw: 5, ear: 12, sway: 4 },
          { lean: L + 14, y: 12, hr: 8, hy: 3, near: add(c.aim, 8, 24), nrot: 10, far: add(c.aimFar, -2, 18), eyes: 'shut', brow: 4, jaw: 2, ear: -18, pk: 5, sway: -6 },
        ][i],
    },
    PickUp: {
      f: 4,
      p: i =>
        [
          { lean: L + 14, y: 13, hy: 3, look: 3, near: add(c.low, -24, -10), far: c.far, fa: fa(-6), fb2: fb(6) },
          { lean: L + 23, y: 21, sq: 0.92, hy: 5, look: 3, near: c.low, nrot: 14, far: add(c.far, -6, 14), jaw: 3, pk: 4, sway: -5 },
          { lean: L + 4, y: 5, near: add(c.aim, 0, 10), look: 2, jaw: 5, far: c.far },
          { lean: L - 4, y: -2, hr: -5, near: c.high, nb: [-12, 24], nrot: -60, jaw: 9, ear: 16, brow: -5, far: c.far, sway: 6 },
        ][i],
    },
    Throw: {
      f: 4,
      p: i =>
        [
          { lean: L - 6, y: 4, near: add(c.back, 6, 0), nb: [-14, 6], nrot: -70, far: c.aimFar, brow: 3, ear: 8, grip: -40, gy: -5 },
          {
            lean: L - 15,
            y: 9,
            x: -3,
            near: add(c.back, -10, -18),
            nb: [-14, 8],
            nrot: -90,
            far: c.far2,
            brow: 4,
            ear: 14,
            jaw: 3,
            pk: -4,
            sway: 9,
            fa: fa(-6),
            fb2: fb(10, -14, -16),
            grip: -70,
            gy: -5,
          },
          { lean: L + 15, x: 4, near: c.out, nb: [-8, 22], nrot: -10, far: add(c.far, -30, 0), jaw: 9, brow: 2, ear: -28, pk: 6, sway: -10, fa: fa(-14, -7, 22), fb2: fb(14) },
          { lean: L + 19, y: 8, x: 4, near: add(c.out, -28, 46), nb: [-6, 10], nrot: 30, far: add(c.far, -26, 8), jaw: 5, ear: -10, pk: 5, fa: fa(-14, -3, 14), fb2: fb(14) },
        ][i],
    },
    Victory: {
      loop: 1,
      f: 6,
      p: i => {
        const b = i % 3;
        return {
          lean: 0,
          y: [8, -9, 0][b],
          sq: [0.94, 1.05, 1][b],
          near: add(c.cheer[0], 0, [30, -14, 10][b]),
          far: add(c.cheer[1], 0, [30, -14, 10][b]),
          nb: [-12, 4],
          fb: [10, 6],
          nrot: -80,
          fa: fa(-4, b === 1 ? -15 : 0, b === 1 ? 12 : 0),
          fb2: fb(6, b === 1 ? -15 : 0, b === 1 ? -8 : 0),
          jaw: b === 1 ? 10 : 7,
          ear: b === 1 ? 20 : -8,
          hr: i < 3 ? -6 : 6,
          brow: -5,
          eyes: b === 0 ? 'shut' : 'open',
          pk: b === 1 ? -4 : 3,
          sway: b === 1 ? -6 : 5,
        };
      },
    },
    Defeat: {
      f: 4,
      p: i => ({
        y: 3 + i * 5,
        sq: 1 - i * 0.02,
        lean: L + 4 + i * 4,
        hy: i * 3,
        hr: 4 + i * 5,
        near: add(c.slump, i * 4, 0),
        far: add(c.far, -8 - i * 5, 14 + i * 5),
        ear: -8 - i * 11,
        eyes: i < 2 ? 'open' : 'shut',
        look: 3,
        brow: i,
        pk: i * 1.5,
        fa: fa(-4),
        fb2: fb(4),
      }),
    },
    ...own,
  };
}
const TINKERER = clips(
  {
    near: REST.Tinkerer.near,
    far: REST.Tinkerer.far,
    fa: 122,
    fb: 154,
    lean: 0,
    bob: 1.4,
    aim: [168, 182],
    aimFar: [198, 206],
    back: [68, 134],
    high: [206, 92],
    out: [192, 134],
    low: [176, 232],
    carry: [130, 194],
    far2: [214, 128],
    cheer: [
      [76, 92],
      [214, 100],
    ],
    slump: [112, 222],
    hop: 1.5,
    dip: 0,
    wl: 5,
    waddle: 0,
    mid: 132,
    st: 28,
    lift: 20,
    sw: 20,
    kick: 10,
  },
  {
    // reach back, swing the box over, set it down in front, pull the starter cord
    Ability: {
      f: 4,
      p: i =>
        [
          { lean: -6, y: 6, hr: -4, near: [72, 128], nb: [-14, 4], nrot: -60, brow: 2, ear: 12, pk: -5, fa: [116, 0, 0], fb2: [160, 0, 0] },
          { lean: 8, y: 12, near: [120, 84], nb: [-18, 0], far: [206, 140], jaw: 8, ear: 18, pk: 34, pky: -24, sway: 8, fa: [114, 0, 0], fb2: [164, 0, 0] },
          { lean: 24, y: 19, sq: 0.93, hy: 4, x: 2, near: [196, 214], nb: [-4, 10], nrot: 20, far: [214, 206], jaw: 8, ear: -24, pack: false, sway: -9, fa: [108, 0, 0], fb2: [168, 0, 0] },
          { lean: -7, y: 2, hr: -4, near: [128, 150], nb: [-16, 10], nrot: -30, far: [210, 160], jaw: 9, ear: 14, pack: false, sway: 6, fa: [112, 0, 0], fb2: [166, 0, 0] },
        ][i],
    },
    // knocked flat on his back, the turret barrel sticks out past him
    Death: {
      f: 6,
      p: i =>
        [
          { x: -4, lean: -16, hr: -10, near: [72, 148], far: [216, 132], ear: 28, eyes: 'hurt', jaw: 10, sway: 12, fb2: [164, -10, -14] },
          { x: 16, roll: -32, drop: -22, near: [70, 110], nb: [-12, 4], far: [214, 116], ear: 30, eyes: 'wide', jaw: 12, sway: 14, fa: [122, -4, -14], fb2: [164, -14, -20] },
          { x: 46, roll: -66, drop: -58, near: [74, 96], far: [216, 120], ear: 34, eyes: 'wide', jaw: 12, sway: 16, fa: [124, -10, -10], fb2: [168, -22, -24] },
          { x: 68, roll: -93, drop: -72, hy: 4, sq: 0.96, near: [84, 140], far: [212, 160], ear: -20, eyes: 'shut', jaw: 8, sway: -10, fa: [122, -14, 12], fb2: [168, -26, 0] },
          { x: 66, roll: -84, drop: -69, near: [76, 160], far: [210, 178], ear: 14, eyes: 'dead', jaw: 9, sway: 4, fa: [122, -4, -12], fb2: [166, -14, -20] },
          { x: 68, roll: -91, drop: -71, hy: 2, near: [70, 178], far: [208, 196], ear: -6, eyes: 'dead', jaw: 10, fa: [120, -2, 12], fb2: [164, -5, 16] },
        ][i],
    },
  },
);
const SNEAK = clips(
  {
    near: REST.Sneak.near,
    far: REST.Sneak.far,
    fa: 108,
    fb: 174,
    lean: 0,
    bob: 0.7,
    aim: [178, 190],
    aimFar: [204, 208],
    back: [64, 150],
    high: [212, 110],
    out: [206, 146],
    low: [190, 234],
    carry: [152, 202],
    far2: [222, 142],
    cheer: [
      [78, 104],
      [216, 112],
    ],
    slump: [140, 222],
    hop: 0.6,
    dip: 5,
    wl: 9,
    waddle: 0,
    mid: 138,
    st: 33,
    lift: 24,
    sw: 12,
    kick: 8,
  },
  {
    // pulls the cloak round himself, drops low, the smoke hides the swap, then "shh"
    Ability: {
      f: 4,
      p: i =>
        [
          { lean: -5, y: 3, near: [108, 176], far: [216, 140], brow: 2, ear: 10, sway: 10 },
          { lean: 8, y: 14, sq: 0.94, near: [178, 150], nb: [-6, -16], far: [196, 176], ear: -12, sway: -14, hr: 4 },
          { lean: 12, y: 30, sq: 0.8, hy: 10, near: [176, 200], far: [196, 214], eyes: 'shut', ear: -30, sway: -4 },
          { lean: 2, y: 8, near: [196, 162], nb: [4, 26], nrot: -60, far: [208, 214], ear: 12, hr: 3, sway: 3 },
        ][i],
    },
    // pitches forward and the cloak settles over him
    Death: {
      f: 6,
      p: i =>
        [
          { x: -6, lean: -18, hr: -12, near: [84, 168], far: [220, 146], ear: 28, eyes: 'hurt', jaw: 8, sway: 14, fb2: [184, -12, -16] },
          { x: -6, lean: 6, y: 14, hr: 10, near: [140, 214], far: [208, 214], ear: -10, eyes: 'wide', sway: -6 },
          { x: -22, roll: 30, drop: -28, lean: 10, y: 16, near: [170, 190], far: [214, 176], ear: 30, eyes: 'wide', jaw: 8, sway: 16, fa: [104, -6, 20], fb2: [168, 0, 10] },
          { x: -58, roll: 74, drop: -76, lean: 8, y: 12, near: [176, 150], far: [212, 150], ear: -24, eyes: 'shut', sway: -10, fa: [104, -4, 30], fb2: [160, -12, 30] },
          { x: -56, roll: 68, drop: -74, lean: 8, y: 10, near: [172, 146], far: [210, 152], ear: 14, eyes: 'dead', sway: 8, fa: [104, -10, 24], fb2: [160, -8, 30] },
          { x: -58, roll: 74, drop: -76, lean: 8, y: 12, near: [174, 148], far: [210, 150], ear: -14, eyes: 'dead', sway: -6, fa: [104, -2, 30], fb2: [160, -4, 30] },
        ][i],
    },
  },
);
const DIGGER = clips(
  {
    near: REST.Digger.near,
    far: REST.Digger.far,
    fa: 119,
    fb: 160,
    lean: 0,
    bob: 1,
    aim: [176, 194],
    aimFar: [200, 214],
    back: [66, 146],
    high: [212, 124],
    out: [200, 152],
    low: [180, 234],
    carry: [130, 208],
    far2: [216, 150],
    cheer: [
      [66, 118],
      [222, 126],
    ],
    slump: [108, 226],
    hop: 1,
    dip: 0,
    wl: 4,
    waddle: 4.5,
    mid: 134,
    st: 24,
    lift: 16,
    sw: 16,
    kick: 7,
  },
  {
    // pulls the drill off his back, starts it, then holds the last two frames while he bores through
    Ability: {
      f: 4,
      p: i =>
        [
          { lean: -6, y: 6, hr: -4, near: [68, 130], nb: [-14, 4], nrot: -60, far: [196, 200], brow: 3, ear: 12 },
          { lean: -3, y: 9, near: [150, 186], nb: [-12, 14], far: [188, 200], drill: [-14], jaw: 6, brow: 3, ear: 18, fa: [112, 0, 0], fb2: [168, 0, 0] },
          { x: -4, lean: 26, y: 12, hy: 2, near: [176, 196], nb: [-6, 10], far: [200, 200], drill: [6], spin: 1, jaw: 10, brow: 4, ear: -32, pk: -8, sway: 10, fa: [86, -9, 32], fb2: [150, -2, 16] },
          { x: -4, lean: 27, y: 15, hy: 3, near: [178, 199], nb: [-6, 10], far: [202, 203], drill: [6], spin: 0, jaw: 9, brow: 4, ear: -38, pk: -5, sway: 14, fa: [90, -3, 26], fb2: [146, -10, 26] },
        ][i],
    },
    // sits down hard against his sack and the hat slides over his eyes
    Death: {
      f: 6,
      p: i =>
        [
          { x: -4, lean: -15, hr: -10, near: [76, 172], far: [216, 158], ear: 28, eyes: 'hurt', jaw: 9, haty: -6, hatr: -8, fb2: [168, -12, -16] },
          { x: -2, lean: -12, y: 6, hr: -6, near: [66, 150], far: [218, 146], ear: 30, eyes: 'wide', jaw: 10, haty: -22, hatr: -16, fa: [132, -8, -30], fb2: [176, -14, -30] },
          { lean: -14, y: 9, sq: 0.95, near: [62, 196], far: [206, 190], ear: 24, eyes: 'wide', jaw: 9, haty: -20, hatr: -6, fa: [172, -12, -50], fb2: [204, -16, -46] },
          { lean: -12, y: 13, sq: 0.88, hy: 5, near: [66, 232], far: [196, 226], ear: -20, eyes: 'shut', jaw: 3, haty: 8, hatr: 4, fa: [186, -10, -64], fb2: [214, -13, -58] },
          { lean: -14, y: 13, sq: 0.93, hr: 4, near: [64, 230], far: [196, 222], ear: 8, eyes: 'dead', jaw: 6, haty: 16, hatr: 8, fa: [186, -10, -64], fb2: [214, -13, -58] },
          { lean: -12, y: 13, sq: 0.92, hy: 3, hr: 12, near: [64, 232], far: [196, 226], ear: -12, eyes: 'dead', jaw: 6, haty: 20, hatr: 10, hatx: 4, fa: [186, -10, -58], fb2: [214, -13, -66] },
        ][i],
    },
  },
);

const ORDER = Object.keys(BRUISER),
  SAD = new Set(['Hit', 'Defeat', 'Death']);
/** Clips by hero, in atlas order. */
export const CLIPS = Object.fromEntries(
  Object.entries({ Bruiser: BRUISER, Tinkerer: TINKERER, Sneak: SNEAK, Digger: DIGGER }).map(([hero, clips]) => [
    hero,
    ORDER.map(name => ({ name, frames: Array.from({ length: clips[name].f }, (_, i) => ({ sad: SAD.has(name), ...clips[name].p(i) })) })),
  ]),
);
