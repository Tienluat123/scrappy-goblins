import { Pen, group, r } from './lib.mjs';

// Scrap machines and a sea monster, so they never read as goblins: the bomb walks, the dragon flies, the octopus sits and its tentacles comb the shores. Frame lists: Idle 6 (48 for the dragon), Attack 6, Hit 2, Death 6; see BOSSES for the octopus and its tentacle.
const p = new Pen();
const wave = (i, n, phase = 0) => Math.sin(((i / n) + phase) * Math.PI * 2);
const STEEL = '#8d8f99', LIGHT = '#b9bcc6', DARK = '#5f616b', RUST = '#b5623a', RUST_DARK = '#8a4427', GLOW = '#ffb02e', RED = '#e0443a';

const burst = (x, y, s, color = '#ffd23f') => {
  let d = '';
  for (let i = 0; i < 16; i++) { const a = i * Math.PI / 8, q = i % 2 ? s * 0.55 : s; d += `${i ? 'L' : 'M'}${r(x + Math.cos(a) * q)},${r(y + Math.sin(a) * q)} `; }
  return p.path(`${d}Z`, color);
};
const puff = (x, y, s) => p.ellipse(x, y, s, s * 0.85, '#b8b2ad', 2.2) + p.ellipse(x - s * 0.25, y - s * 0.25, s * 0.4, s * 0.3, '#dcd8d3', 0);

/** Walking barrel bomb: one eye, a fuse and a hatch that spits. 128x128, feet on (64, 125). */
function smallBoss(q) {
  const s = { y: 0, rot: 0, squash: 1, feet: [0, 0], eye: 1, hatch: 0, glow: 0.4, fuse: 1, fall: 0, ...q };
  const leg = (x, lift) => p.tube(`M${x},-26 L${x + (x < 0 ? -5 : 5)},-14 L${x},${-5 - lift}`, DARK, 5) + p.path(`M${x - 8},${-lift} L${x - 5},${-7 - lift} L${x + 7},${-7 - lift} L${x + 10},${-lift} Z`, STEEL, 2.4);
  const eye = s.eye === 0 ? p.line('M5,-4 L19,6 M19,-4 L5,6', undefined, 3)
    : p.ellipse(12, 0, 11, 11 * s.eye, '#fff3b8') + p.ellipse(15, 0.5, 4.6, 5.4 * s.eye, RED, 0) + p.ellipse(16, 0, 2, 2.6 * s.eye, '#2a1f2b', 0) + p.line('M0,-13 L22,-9', undefined, 4);
  const body = p.tube('M-26,-18 L-43,-26 M-26,17 L-44,25 M26,-18 L42,-27 M26,17 L43,25', DARK, 3.6, 2) + p.path('M-27,-27 Q0,-33 27,-27 Q33,0 27,27 Q0,33 -27,27 Q-33,0 -27,-27 Z', RUST, 3) + p.path('M-22,-23 Q-14,-26 -10,-26 Q-15,0 -10,27 L-21,24 Q-27,0 -22,-23 Z', '#d0835a', 0)
    + p.path('M-29.6,-17 Q0,-11 29.6,-17 L30.4,-10 Q0,-4 -30.4,-10 Z', STEEL, 2.2) + p.path('M-30.4,12 Q0,18 30.4,12 L29.4,19 Q0,25 -29.4,19 Z', STEEL, 2.2)
    + eye + (s.hatch ? p.path(`M4,9 Q18,${9 - s.hatch} 28,9 Q26,${12 + s.hatch * 9} 16,${12 + s.hatch * 9} Q6,${12 + s.hatch * 9} 4,9 Z`, '#3a2620') + p.ellipse(17, 12 + s.hatch * 3, 3 + s.hatch * 3.4, 1.5 + s.hatch * 2.2, GLOW, 0) : p.line('M6,13 L11,10.5 L15,13.5 L20,10.5 L25,13', undefined, 2.6))
    + p.ellipse(-15, 0, 6.4, 6.4, '#3a2620', 2.2) + p.ellipse(-15, 0, 4, 4, s.glow > 0.7 ? '#fff1a0' : s.glow > 0.35 ? GLOW : '#8a4427', 0)
    + p.path('M-8,-29 L-6,-37 L6,-37 L8,-29 Z', STEEL) + p.line('M0,-37 Q1,-45 9,-45', undefined, 6) + p.line('M0,-37 Q1,-45 9,-45', '#d8c9a3', 2.6) + (s.fuse ? burst(11, -46, 5 + s.fuse * 2.4) : '');
  return group(leg(-13, s.feet[0]) + leg(13, s.feet[1]) + group(body, `translate(0,${r(-47 + s.y)}) rotate(${r(s.rot)}) scale(${r(2 - s.squash)},${r(s.squash)})`), `translate(64,${125 + s.fall})`);
}

const smallDeath = i => {
  if (i < 2) return smallBoss({ rot: -8 - i * 8, y: 3 + i * 5, eye: 0, fuse: 0, glow: 0, feet: [0, i * 4] }) + (i ? puff(94, 44, 8) : burst(94, 60, 11));
  const t = i - 2; // barrel splits: lid and hoop roll off, the shell settles
  const shell = p.path('M-28,0 L-26,-27 L-16,-20 L-8,-31 L1,-19 L10,-29 L18,-18 L27,-25 L28,0 Q0,7 -28,0 Z', RUST, 3) + p.path('M-29,-13 Q0,-7 29,-13 L29,-6 Q0,0 -29,-6 Z', STEEL, 2.2) + p.line('M2,-24 L10,-32', undefined, 2.4);
  const lid = group(p.ellipse(0, 0, 15, 5, STEEL) + p.rect(-5, -9, 10, 6, DARK, 1, 2.2), `translate(${[14, 27, 36, 38][t]},${[-46, -34, -12, -5][t]}) rotate(${[20, 70, 130, 176][t]})`);
  return group(shell + lid + group(p.ellipse(0, 0, 8, 8, '#fff3b8') + p.ellipse(1.5, 1, 3, 3, RED, 0), `translate(${[-22, -33, -40, -41][t]},${[-40, -27, -9, -8][t]})`), 'translate(64,122)')
    + [puff(46, 74 - t * 8, 11 - t * 2), puff(78, 66 - t * 9, 13 - t * 2.4), t < 2 ? puff(62, 52 - t * 8, 8) : ''].join('');
};

/** Flying junk dragon: boiler chest, hose neck, patched tin wings. 256x256, hovering around the cell centre. */
function largeBoss(q) {
  // wing is the angle of the arm bone: 245 is fully raised, 180 level, 140 the end of the downstroke.
  const s = { x: 0, y: 0, rot: 0, wing: 200, head: [76, -50], headRot: 0, jaw: 4, eye: GLOW, core: 0.5, tail: 0, claw: 0, turn: 0, ...q }; // turn: 0 profile, 1 facing the viewer
  const at = ([x, y], deg, len) => [x + Math.cos(deg * Math.PI / 180) * len, y + Math.sin(deg * Math.PI / 180) * len];
  const xy = ([x, y]) => `${r(x)},${r(y)}`;
  const wing = (root, deg, near) => {
    const wrist = at(root, deg, 46), tips = [12, -16, -46].map((turn, i) => at(wrist, deg + turn, [64, 62, 52][i])), rear = [root[0] - 34, root[1] + 20];
    const dip = (m, n) => { const mid = [(m[0] + n[0]) / 2, (m[1] + n[1]) / 2]; return [mid[0] + (wrist[0] - mid[0]) * 0.34, mid[1] + (wrist[1] - mid[1]) * 0.34]; };
    const skin = near ? '#c9573c' : '#8f3b2d', bone = near ? LIGHT : DARK;
    const patch = [0, 1].map(k => wrist[k] * 0.5 + (tips[1][k] + tips[2][k]) * 0.25);
    return p.path(`M${xy(root)} L${xy(wrist)} L${xy(tips[0])} Q${xy(dip(tips[0], tips[1]))} ${xy(tips[1])} Q${xy(dip(tips[1], tips[2]))} ${xy(tips[2])} Q${xy(dip(tips[2], rear))} ${xy(rear)} Z`, skin, 3.2)
      + (near ? group(p.rect(-9, -8, 18, 16, '#4f78a0', 2, 2.4) + p.line('M-12,-4 L-7,-4 M-12,3 L-7,3 M7,-4 L12,-4 M7,3 L12,3', '#fff4d6', 2), `translate(${xy(patch)}) rotate(${r(deg)}) scale(0.7)`) : '')
      + tips.slice(1).map(t => p.tube(`M${xy(wrist)} L${xy(t)}`, bone, 3.4, 2)).join('') + p.tube(`M${xy(root)} L${xy(wrist)} L${xy(tips[0])}`, bone, 6.5, 2.8)
      + p.ellipse(wrist[0], wrist[1], 7, 7, near ? RUST : RUST_DARK, 2.8) + p.ellipse(wrist[0], wrist[1], 2.4, 2.4, DARK, 0);
  };
  // Overlapping plates along a curve; used for neck and tail.
  const plates = (p0, p1, p2, n, from, to, color) => Array.from({ length: n }, (_, i) => {
    const t = i / (n - 1), u = 1 - t, x = u * u * p0[0] + 2 * u * t * p1[0] + t * t * p2[0], y = u * u * p0[1] + 2 * u * t * p1[1] + t * t * p2[1], size = from + (to - from) * t;
    const turn = Math.atan2(2 * u * (p1[1] - p0[1]) + 2 * t * (p2[1] - p1[1]), 2 * u * (p1[0] - p0[0]) + 2 * t * (p2[0] - p1[0])) * 180 / Math.PI;
    return group((color ? p.path(`M${r(-size * 0.4)},${r(-size * 0.8)} L0,${r(-size * 1.55)} L${r(size * 0.45)},${r(-size * 0.8)} Z`, RUST, 2.4) : '') + p.ellipse(0, 0, size * 0.82, size, i % 2 ? STEEL : LIGHT, 2.8), `translate(${r(x)},${r(y)}) rotate(${r(color ? turn : turn + 180)})`);
  }).join('');
  const tailTip = [-95, 52 + s.tail];
  const tail = group(p.path('M4,-9 L-24,-13 L-17,0 L-24,13 L4,9 Z', RUST, 3), `translate(${xy(tailTip)}) rotate(${r(-18 + s.tail * 0.9)})`) + plates(tailTip, [-72, 62 + s.tail * 0.5], [-30, 22], 9, 6.5, 17, true);
  const neck = plates([30, 2], [66, 8], [s.head[0] - 10, s.head[1] + 8], 7, 18, 12.5, true);
  const claw = (x, y, near) => group(p.tube('M0,0 L-7,15 L4,25', near ? LIGHT : DARK, 7, 2.8) + p.path('M-4,23 L-3,36 L3,29 L8,37 L11,28 L18,31 L12,20 Z', near ? STEEL : DARK, 2.6), `translate(${x},${y}) rotate(${r(48 + s.claw)})`); // trailing, so it reads as flying
  const chest = p.path('M-44,10 Q-40,-24 0,-27 Q40,-27 46,2 Q44,38 4,42 Q-36,40 -44,10 Z', RUST, 3.6) + p.path('M-36,4 Q-30,-17 -6,-21 Q-24,-6 -22,28 Q-36,22 -36,4 Z', '#d0835a', 0)
    + p.path('M-12,-26 L16,-27 L12,-14 L-10,-13 Z', STEEL, 2.8) + [[-6, -20], [10, -21]].map(([x, y]) => p.ellipse(x, y, 2, 2, DARK, 0)).join('')
    + p.ellipse(14, 12, 19, 19, DARK, 3.2) + p.ellipse(14, 12, 13, 13, s.core > 0.75 ? '#fff1a0' : s.core > 0.3 ? GLOW : '#4a2c22', 2.4) + p.line('M8,1 L8,23 M14,0 L14,24 M20,1 L20,23', undefined, 2.8);
  const headArt = p.path('M-14,-12 L-38,-27 L-18,-1 Z', LIGHT, 3) + p.path('M-6,-16 L-22,-40 L6,-18 Z', LIGHT, 3)
    + group(p.path('M-12,5 L34,3 L36,9 Q14,18 -10,14 Z', DARK, 3) + p.path('M8,5 l3,-7 l4,7 Z M19,4.5 l3,-7 l4,7 Z M29,4 l2.6,-6 l3,6 Z', '#fff4d6', 1.8), `rotate(${r(s.jaw)} -10 6)`)
    + p.path('M-18,-14 Q0,-22 14,-13 L36,-8 Q42,-4 39,4 L-14,8 Q-24,-2 -18,-14 Z', STEEL, 3.2) + p.path('M-10,-13 Q0,-17 10,-12 L4,-7 L-12,-6 Z', LIGHT, 0)
    + p.path('M3,4.6 l3,8 l4,-8.4 Z M15,4 l3,8 l4,-8.4 Z M28,3.6 l3,8 l4,-8.4 Z', '#fff4d6', 1.8) + p.ellipse(34, -3.5, 2.2, 1.8, '#2a1f2b', 0)
    + p.path('M0,-9 L15,-6 L11,1 L1,-1 Z', s.eye, 2.6) + p.line('M-3,-12 L17,-7', undefined, 3.4) + p.ellipse(-11, 1, 3, 3, RUST, 2);
  const both = art => art + group(art, 'scale(-1,1)');
  const front = both(p.path('M-9,-13 L-31,-39 L-19,-6 Z', LIGHT, 3) + p.path('M-18,-4 L-35,-9 L-17,7 Z', STEEL, 2.8))
    + group(p.path('M-12,9 L12,9 L9,24 Q0,29 -9,24 Z', DARK, 3) + both(p.path('M-9,17 l2.4,-7 l3.4,7 Z', '#fff4d6', 1.6)), `translate(0,${r(s.jaw * 0.45)})`)
    + p.path('M-21,-11 Q0,-23 21,-11 L17,5 L13,15 Q0,21 -13,15 L-17,5 Z', STEEL, 3.2) + p.path('M-5,-16 L5,-16 L3,2 L-3,2 Z', LIGHT, 0)
    + both(p.path('M-17,-8 L-5,-2 L-6,4 L-15,1 Z', s.eye, 2.6) + p.line('M-19,-11 L-4,-4', undefined, 3.4) + p.ellipse(-5, 10, 2.2, 1.8, '#2a1f2b', 0) + p.path('M-11,15 l2.6,8 l3.6,-6.6 Z', '#fff4d6', 1.6));
  const face = s.turn === 1 ? front : s.turn ? group(headArt, `translate(${r(-8 * s.turn)},0) scale(${r(1 - s.turn * 0.7)},1)`) : headArt;
  return group(wing([4, -18], s.wing + 14, false) + claw(22, 34, false) + claw(-18, 34, false) + tail + neck + chest + claw(8, 37, true) + claw(-30, 31, true)
    + wing([-8, -16], s.wing, true) + group(face, `translate(${xy(s.head)}) rotate(${r(s.headRot)})`), `translate(${r(128 + s.x)},${r(134 + s.y)}) rotate(${r(s.rot)})`);
}

const flame = (x, y, size, rot) => group(p.path('M0,-5 Q16,-16 34,-11 Q30,-5 46,-2 Q32,3 37,12 Q17,15 0,6 Z', '#ff8a2b', 2.8) + p.path('M2,-2 Q14,-8 26,-5 Q24,0 30,3 Q14,8 2,3 Z', '#ffe27a', 0), `translate(${x},${y}) rotate(${rot}) scale(${size})`);

// It breaks up in the air: the gameplay object has no ground under it when the boss dies.
const largeDeath = i => {
  if (i < 2) return largeBoss({ wing: 225 - i * 70, rot: -10 + i * 24, y: i * 8, head: [74, -54 + i * 22], headRot: -24 + i * 50, jaw: 20, eye: i ? '#5a3a2c' : '#ffffff', core: i ? 0 : 1, claw: 20, tail: -14 }) + burst(i ? 96 : 158, i ? 120 : 148, 22) + puff(i ? 160 : 92, i ? 84 : 96, 14);
  const t = i - 2, spread = [0.55, 0.85, 1.05, 1.15][t], fall = [0, 6, 18, 32][t], size = [1, 0.95, 0.8, 0.6][t];
  const piece = (x, y, turn, art) => group(art, `translate(${r(128 + x * spread)},${r(128 + y * spread + fall)}) rotate(${turn * (t + 1)}) scale(${size})`);
  const plate = p.path('M-20,-12 L14,-17 L22,6 L-8,16 Z', RUST, 3), tin = p.path('M-26,-8 L22,-18 L10,2 L18,16 L-10,8 Z', '#c9573c', 3), cog = p.path('M-16,-6 L-6,-16 L8,-15 L17,-4 L13,11 L-2,17 L-15,9 Z', STEEL, 3) + p.ellipse(0, 0, 5.5, 5.5, DARK, 2.4);
  const skull = p.path('M-18,-14 Q0,-22 14,-13 L36,-8 Q42,-4 39,4 L-14,8 Q-24,-2 -18,-14 Z', STEEL, 3.2) + p.path('M0,-9 L15,-6 L11,1 L1,-1 Z', '#4a2c22', 2.6);
  return (t === 0 ? burst(128, 128, 78, '#ff8a2b') + burst(128, 128, 52, '#ffe27a') : t === 1 ? burst(128, 128, 50, '#ff8a2b') : '')
    + [[-40, -20], [38, -30], [10, 34], [-20, 40], [50, 22]].map(([x, y], k) => (t < 3 || k < 2 ? puff(128 + x * (0.7 + t * 0.25), 128 + y * (0.7 + t * 0.25) - t * 6, 25 - t * 6) : '')).join('')
    + piece(-72, -34, -24, tin) + piece(64, 40, 18, plate) + piece(-50, 52, 30, cog) + piece(20, 66, -16, plate) + piece(66, -46, 14, skull);
};

const PINK = '#c23b6b', PINK_LIGHT = '#e2658c', PINK_DARK = '#7a2c57', SUCKER = '#f6b6c4';

/** A tapering arm along the points of a curve, with suckers on its inner side (side 1 or -1). */
function arm(points, from, to, side, color = PINK, shade = PINK_LIGHT, steps = 26) {
  const at = t => { // Catmull-Rom through the points
    const n = points.length - 1, k = Math.min(n - 1, Math.floor(t * n)), u = t * n - k, q = i => points[Math.max(0, Math.min(n, i))];
    return [0, 1].map(c => 0.5 * (2 * q(k)[c] + (q(k + 1)[c] - q(k - 1)[c]) * u + (2 * q(k - 1)[c] - 5 * q(k)[c] + 4 * q(k + 1)[c] - q(k + 2)[c]) * u * u + (3 * q(k)[c] - q(k - 1)[c] - 3 * q(k + 1)[c] + q(k + 2)[c]) * u * u * u));
  };
  const spine = Array.from({ length: steps + 1 }, (_, i) => at(i / steps)), left = [], right = [];
  spine.forEach((s, i) => {
    const a = spine[Math.max(0, i - 1)], b = spine[Math.min(steps, i + 1)], len = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1;
    const w = from + (to - from) * i / steps, nx = -(b[1] - a[1]) / len, ny = (b[0] - a[0]) / len;
    left.push([s[0] + nx * w, s[1] + ny * w, nx, ny, w]); right.unshift([s[0] - nx * w, s[1] - ny * w]);
  });
  const line = list => list.map(([x, y]) => `${r(x)},${r(y)}`).join(' L');
  const inner = (i, off) => { const [x, y, nx, ny, w] = left[i], s = spine[i]; return [s[0] + nx * w * off * side, s[1] + ny * w * off * side, w]; };
  const suckers = [...Array.from({ length: steps }, (_, i) => i).filter(i => i && i % 3 === 0 && i < steps - 4), steps - 3].map(i => { const [x, y, w] = inner(i, 0.42); return p.ellipse(x, y, w * 0.34, w * 0.34, SUCKER, 1.4) + p.ellipse(x, y, w * 0.13, w * 0.13, PINK_DARK, 0); }).join('');
  const shine = Array.from({ length: steps - 6 }, (_, i) => inner(i + 2, -0.5));
  return p.path(`M${line(left)} L${line(right)} Z`, color, 3) + p.line(`M${line(shine)}`, shade, r(from * 0.24)) + suckers;
}

/**
 * Scarred giant patched with hull plates, hazed by distance, behind the whole middle of the Sea: 960x540 is 48x27 units, half
 * the arena's width and all of its height. The point it is placed by is just above its eyes, on (480, 190).
 */
function octopus(q) {
  const s = { y: 0, squash: 1, rot: 0, sway: 0, eye: 1, look: 0, mouth: 0, reach: 0, fall: 0, drop: 0, ...q };
  const k = s.sway, up = s.reach * 26, both = draw => draw(-1) + draw(1);
  // In the head's units (2 pixels each) from (480, 540), so both halves mirror; k sways them the same way.
  const limb = (side, points, from, to, turn, back) => arm(points.map(([x, y, give = 0]) => [side * x + k * give, y]), from, to, side * turn, back ? PINK_DARK : PINK, back ? '#99406d' : PINK_LIGHT, 44);
  const legs = back => both(side => back
    ? limb(side, [[40, -60], [96, -50], [142, -84, 0.4], [168, -138, 0.8], [202, -150 - up * 0.5, 1.2], [222, -122 - up * 0.5, 1.5]], 21, 5, -1, true)
    : limb(side, [[44, -70], [84, -22], [120, -42], [128, -112, 0.4], [124, -172 - up * 0.5, 0.8], [146, -214 - up, 1.2], [176, -204 - up, 1.6], [174, -178 - up, 1.8]], 24, 5, 1)
      + limb(side, [[26, -60], [62, 4], [128, 0], [176, -36], [202, -76 - up * 0.4, 0.8], [224, -70 - up * 0.4, 1.2]], 22, 5, -1));
  // Narrow lit slits under a heavy brow: the one part that is not hazed, since it is where shots hit.
  const eye = side => { const at = (x, y) => `${side * x},${r(y)}`, open = 9 * s.eye, x = side * 25 + s.look;
    return s.eye === 0 ? p.line(`M${at(10, 5)} L${at(42, -4)}`, '#2a1f2b', 4)
      : p.path(`M${at(9, 6)} Q${at(20, -open * 0.6)} ${at(43, -7)} Q${at(38, open + 2)} ${at(22, open + 1)} Q${at(13, open)} ${at(9, 6)} Z`, '#f0b04a', 2.6) + p.path(`M${r(x)},${r(-open * 0.35)} Q${r(x + 3.4)},${r(open * 0.45)} ${r(x)},${r(open)} Q${r(x - 3.4)},${r(open * 0.45)} ${r(x)},${r(-open * 0.35)} Z`, '#2a1f2b', 0); };
  const brow = both(side => p.path(`M${side * 3},8 L${side * 6},-6 Q${side * 26},-20 ${side * 54},-20 L${side * 50},-7 Q${side * 26},-5 ${side * 3},8 Z`, PINK_DARK, 2.6));
  const gape = s.mouth * 17, teeth = [-18, -9, 0, 9, 18];
  const maw = s.mouth ? p.path(`M-27,30 Q0,20 27,30 Q24,${r(34 + gape)} 0,${r(38 + gape)} Q-24,${r(34 + gape)} -27,30 Z`, '#2a1024', 3) + teeth.map(x => p.path(`M${x - 4},25.5 L${x},${r(27 + gape * 0.6)} L${x + 4},25.5 Z`, '#d8cba8', 1.4) + p.path(`M${x * 0.8 - 3},${r(35 + gape - Math.abs(x) * 0.12)} l3,${r(-gape * 0.4)} l3,${r(gape * 0.4)} Z`, '#d8cba8', 1.4)).join('') : '';
  const bolts = list => list.map(([x, y]) => p.ellipse(x, y, 2.2, 2.2, '#2a1f2b', 0)).join('');
  // Hull plates bolted over old wounds; they slip when it dies.
  const plates = group(p.path('M-44,-46 L-30,-82 L-2,-90 L6,-62 L-10,-38 Z', STEEL, 3) + p.path('M-38,-49 L-27,-77 L-14,-81 L-26,-46 Z', LIGHT, 0) + p.path('M-12,-88 L-4,-70 L-16,-58', 'none', 2.2) + bolts([[-36, -50], [-26, -76], [-5, -83], [-1, -63], [-12, -45]])
    + p.path('M22,-52 L30,-74 L48,-58 L50,-34 L32,-32 Z', RUST, 3) + bolts([[28, -52], [32, -67], [44, -55], [44, -39], [33, -38]]), `translate(0,${r(s.drop * 0.6)}) rotate(${r(s.drop * 0.5)})`);
  const scars = p.line('M10,-84 L16,-60 M7,-70 L18,-74 M10,-61 L20,-65 M-50,14 L-34,26 M-44,12 L-46,22 M-36,18 L-40,28 M40,20 L54,12', PINK_DARK, 3.2);
  const skin = p.path('M-44,34 Q-64,10 -57,-22 Q-58,-66 -24,-92 Q6,-104 30,-88 Q60,-62 57,-22 Q64,10 44,34 Q48,90 78,150 L-78,150 Q-48,90 -44,34 Z', PINK, 3.6) + p.path('M-46,22 Q-58,-2 -50,-28 Q-52,-60 -26,-82 Q-42,-54 -42,-26 Q-46,0 -34,28 Z', PINK_LIGHT, 0)
    + both(side => p.line(`M${side * 22},44 Q${side * 26},86 ${side * 42},130 M${side * 8},50 Q${side * 9},90 ${side * 16},130`, PINK_DARK, 3));
  const place = content => group(content, `translate(0,${r(-168 + s.y)}) rotate(${r(s.rot)}) scale(${r(2 - s.squash)},${r(s.squash)})`);
  const frame = content => group(content, `translate(480,${540 + s.fall}) scale(2)`);
  // No arm crosses the eyes, so they can go on top.
  return hazed(frame(legs(true) + place(skin + scars + plates + maw + brow) + legs(false)), 0.78) + hazed(frame(place(eye(-1) + eye(1))), 0.2);
}

/** Every colour of the drawing moved towards the Sea's far rocks and wrecks, so it reads as distance and not as ground. */
const hazed = (markup, amount) => markup.replace(/#[0-9a-f]{6}/g, hex => `#${[1, 3, 5].map((at, i) => Math.round(parseInt(hex.slice(at, at + 2), 16) * (1 - amount) + [0x54, 0x72, 0x88][i] * amount).toString(16).padStart(2, '0')).join('')}`);

// It sinks back behind the reef it held.
const octopusDeath = i => octopus([{ eye: 0, rot: -5, y: 2, drop: 6 }, { eye: 0, rot: 6, y: 8, squash: 0.95, drop: 12, mouth: 1, sway: -5, fall: 24 }, { eye: 0, rot: 3, y: 12, squash: 0.92, drop: 14, mouth: 1, sway: 5, fall: 96 }, { eye: 0, y: 14, squash: 0.92, drop: 14, sway: 8, fall: 214 }, { eye: 0, y: 14, squash: 0.92, drop: 14, fall: 360 }, { eye: 0, y: 14, squash: 0.92, drop: 14, fall: 500 }][i])
  + (i === 0 ? burst(580, 170, 46, '#d9d6b8') : '');

/**
 * One of the octopus's arms, as big as the arms in the Sea's terrain, reaching out of the water to feel for prey. 512x832 is
 * 16x26 units; it is rooted under the sea at the bottom centre. sway leans the whole arm, probe lifts (-) or lowers (+) the
 * tip, curl rolls it in, slam throws it down on the ground, down is how far it is still under water (1 is all of it).
 */
function tentacle(q) {
  const s = { sway: 0, probe: 0, curl: 0, slam: 0, down: 0, ...q };
  if (s.down >= 1) return '';
  const up = [[0, 14], [-9 + 2 * s.sway, -72], [-7 + 9 * s.sway, -146], [8 + 19 * s.sway, -212], [34 + 24 * s.sway, -256 + 5 * s.probe], [63 + 18 * s.sway, -249 + 14 * s.probe], [76 + 8 * s.sway - 10 * s.curl, -210 + 24 * s.probe], [60 + 8 * s.sway - 16 * s.curl, -188 + 26 * s.probe - 14 * s.curl]];
  const flat = [[0, 14], [-12, -70], [-12, -136], [6, -186], [38, -194], [66, -166], [80, -122], [86, -80]];
  const points = up.map((at, i) => at.map((v, c) => v + (flat[i][c] - v) * s.slam));
  return group(arm(points, 22, 3, 1, PINK, PINK_LIGHT, 48), `translate(256,${r(832 + s.down * 740)}) scale(2.6)`);
}

const smallAttack = [{ y: 4, squash: 0.94, glow: 0.8 }, { y: 7, squash: 0.88, rot: -6, glow: 1, eye: 0.6 }, { y: -4, squash: 1.07, rot: 8, hatch: 1, glow: 1, eye: 1.1 }, { y: -2, squash: 1.04, rot: 5, hatch: 0.8, glow: 0.8 }, { y: 1, rot: 2, hatch: 0.4, glow: 0.5 }, { y: 0, glow: 0.4 }];
const largeAttack = [
  { wing: 222, head: [66, -60], headRot: -14, core: 0.8, y: -4 }, { wing: 229, head: [54, -66], headRot: -26, core: 1, jaw: 10, eye: '#fff1a0', y: -8, rot: -6, claw: -10 }, { wing: 170, head: [80, -34], headRot: 24, core: 1, jaw: 30, eye: '#fff1a0', y: 4, rot: 4, claw: 16 },
  { wing: 148, head: [82, -30], headRot: 28, core: 0.8, jaw: 32, eye: '#fff1a0', y: 2, rot: 5, claw: 16 }, { wing: 185, head: [80, -38], headRot: 16, core: 0.5, jaw: 16 }, { wing: 215, head: [77, -47], headRot: 5, y: -1 }];

const clips = (idle, attack, hit, death, idleFrames = 6) => ({ Idle: { loop: true, frames: idleFrames, draw: idle }, Attack: { frames: 6, draw: attack }, Hit: { frames: 2, draw: hit }, Death: { frames: 6, draw: death } });

// Three wing beats of 0.8 s: cruise, turn to the viewer and roar, turn back and snort smoke.
// Timed in tenths of a second and drawn at 20 FPS, because this clip is large and always on screen.
const TURN = [0, 0, 0, 0, 0, 0, 0, 0, 0.45, 1, 1, 1, 1, 1, 1, 0.45, 0, 0, 0, 0, 0, 0, 0, 0];
const ROAR = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 8, 26, 30, 26, 8, 0, 0, 0, 0, 0, 0, 0, 0, 0];
const between = (list, i) => { const k = Math.floor(i), t = i - k; return list[k] * (1 - t) + list[(k + 1) % list.length] * t; };
const largeIdle = frame => {
  const i = frame / 2, beat = wave(i, 8, 0.25), turn = between(TURN, i), roar = between(ROAR, i), slow = wave(i, 24);
  const head = [76 - 8 * turn + 3 * slow, -48 + 5 * wave(i, 8, 0.1) - 4 * turn], y = 5 * wave(i, 8, 0.2);
  const smoke = i >= 18 && i < 22 ? puff(r(234 + (i - 18) * 3), r(98 - (i - 18) * 6), 4 + (i - 18) * 1.6) : '';
  return largeBoss({ wing: 192 + 40 * beat, y, rot: 2.5 * wave(i, 24, 0.1) - roar * 0.1, head: head.map(r), headRot: turn === 1 ? 4 * wave(i, 8) : 5 * slow, turn, jaw: 4 + roar,
    eye: Math.floor(i) === 5 || Math.floor(i) === 22 ? '#8a4427' : roar > 10 ? '#fff1a0' : GLOW, core: roar > 10 ? 1 : 0.5 + 0.35 * Math.max(0, beat), tail: r(13 * wave(i, 12, -0.2)), claw: r(9 * wave(i, 8, -0.1)) }) + smoke;
};

export const BOSSES = {
  SmallBoss: { size: 128, columns: 5, clips: clips(
    i => smallBoss({ y: 1.5 + 1.5 * wave(i, 6), rot: 2 * wave(i, 6, 0.25), glow: i % 3 === 0 ? 0.8 : 0.4, fuse: i % 2 ? 1 : 0.4, feet: [Math.max(0, 3 * wave(i, 6)), Math.max(0, -3 * wave(i, 6))], eye: i === 4 ? 0.25 : 1 }),
    i => smallBoss(smallAttack[i]) + (i === 2 ? burst(99, 90, 12) : i === 3 ? puff(102, 88, 8) : ''),
    i => smallBoss({ rot: -12 + i * 6, y: 2, eye: 0, glow: 0.2, feet: [0, 5 - i * 5] }) + (i ? '' : burst(98, 66, 11, '#fff3b8')),
    smallDeath) },
  LargeBoss: { size: 256, columns: 8, clips: clips(
    largeIdle,
    i => largeBoss(largeAttack[i]) + (i === 2 ? flame(212, 134, 0.75, 46) : i === 3 ? flame(208, 142, 1.05, 50) : i === 4 ? puff(232, 128, 9) : ''),
    i => largeBoss({ wing: 226 - i * 20, rot: -10 + i * 5, head: [68, -58 + i * 5], headRot: -24 + i * 12, jaw: 20 - i * 8, eye: i ? GLOW : '#ffffff', core: 0.2, claw: 18, x: -5 + i * 3 }) + (i ? '' : burst(168, 150, 20, '#fff3b8')),
    largeDeath, 48) },
  Octopus: { size: 960, height: 540, columns: 4, clips: clips(
    i => octopus({ y: 2 * wave(i, 14), squash: 1 + 0.015 * wave(i, 14, 0.2), sway: 5 * wave(i, 14), look: 3 * wave(i, 14, 0.4), eye: i === 11 ? 0.2 : 1 }),
    i => octopus([{ squash: 0.97, y: 4 }, { squash: 0.95, y: 7, eye: 0.6 }, { squash: 1.02, y: -2, reach: 1, mouth: 1, eye: 1.15 }, { squash: 1.02, y: -1, reach: 1, mouth: 1, eye: 1.1, sway: 5 }, { squash: 1.01, reach: 0.5, mouth: 0.5 }, {}][i]),
    i => octopus({ rot: -4 + i * 2, eye: 0, y: 3, squash: 0.98, drop: 4 - i * 2 }) + (i ? '' : burst(580, 180, 40, '#d9d6b8')),
    octopusDeath, 14) },
  Tentacle: { size: 512, height: 832, columns: 7, clips: {
    Rise: { frames: 6, draw: i => tentacle({ down: [0.86, 0.6, 0.32, 0.1, 0, 0][i], sway: [0, 0.3, 0.5, 0.1, -0.5, -0.2][i], curl: [1.6, 1.6, 1.2, 0.8, 0.2, 0][i], probe: [0, 0, 0, -0.4, -0.6, -0.2][i] }) },
    Idle: { loop: true, frames: 12, draw: i => tentacle({ sway: wave(i, 12) * 0.9, probe: wave(i, 6, 0.1) * 0.9, curl: 0.5 + 0.5 * wave(i, 12, 0.35) }) },
    Attack: { frames: 6, draw: i => tentacle([{ sway: -1.1, probe: -0.8 }, { sway: -1.7, probe: -1.2, curl: 0.6 }, { slam: 0.75 }, { slam: 1 }, { slam: 0.94 }, { slam: 0.4 }][i]) },
    Death: { frames: 4, draw: i => tentacle({ down: [0.18, 0.5, 0.82, 1][i], sway: [0.3, 0, -0.3, 0][i], curl: 1.2 }) } } },
};
