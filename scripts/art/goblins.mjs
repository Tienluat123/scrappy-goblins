import { Pen, attribute, group, place, r } from './lib.mjs';

// One rig, four heroes. Cells are 128x128, the goblin faces right, its feet stand on (64, 126).
// Poses are offsets from the rest pose; y grows downwards and angles turn clockwise.

export const HEROES = {
  Bruiser: { skin: '#79a83f', shade: '#5b8430', belly: '#94bd57', torso: 21, torsoH: 15, arm: 11, head: [21.5, 17.5], ear: 20, boot: '#5a4636', pants: '#6b5240' },
  Tinkerer: { skin: '#a3bf45', shade: '#7f9a33', belly: '#b9d162', torso: 12.5, torsoH: 13, arm: 7, head: [21, 19], ear: 23, boot: '#6e4a2f', pants: '#4f6572' },
  Sneak: { skin: '#5fa37a', shade: '#447d5c', belly: '#79b991', torso: 11, torsoH: 13, arm: 6, head: [20, 18], ear: 25, boot: '#35303f', pants: '#463f55' },
  Digger: { skin: '#8fb04a', shade: '#6d8b36', belly: '#a8c662', torso: 14, torsoH: 13.5, arm: 8, head: [22, 18.5], ear: 20, boot: '#7a4f2a', pants: '#466a8c' },
};

const REST = {
  x: 0, y: 0, lean: 0, squash: 1, roll: 0, drop: 0,
  headX: 0, headY: 0, headRot: 0, ear: 0, cloth: 0,
  handF: [13, 12], handB: [-11, 13], footF: [8, 0], footB: [-8, 0],
  eyes: 'open', mouth: 'grin', spark: 0,
};
const wave = (i, n, phase = 0) => Math.sin(((i / n) + phase) * Math.PI * 2);

// Aim and Fire keep the front hand near this point so a weapon sprite can be attached and rotated there.
const AIM = { handF: [26, 1], handB: [17, 6], lean: 3, headX: 1, eyes: 'focus', mouth: 'flat' };

/** Frame counts follow section 4.7.3.2 of docs/asset-list/asset-list.md. */
export const CLIPS = {
  Idle: { loop: true, frames: 6, pose: i => ({ y: 0.9 + 0.9 * wave(i, 6), headY: 0.7 * wave(i, 6, -0.12), ear: 4 * wave(i, 6, -0.2), cloth: 2 * wave(i, 6), handF: [13, 12 + wave(i, 6, -0.1)], handB: [-11, 13 + wave(i, 6, -0.1)], eyes: i === 4 ? 'shut' : 'open' }) },
  Walk: { loop: true, frames: 8, pose: i => {
    const step = wave(i, 8), lift = p => Math.max(0, -Math.cos((i / 8 + p) * Math.PI * 2 + Math.PI / 2 + Math.PI / 2));
    return { y: -1.6 * Math.abs(Math.cos(i / 8 * Math.PI * 2)) + 1, lean: 5, footF: [12 * step, -7 * lift(0.5)], footB: [-12 * step, -7 * lift(0)], handF: [8 - 11 * step, 10 - 2 * Math.abs(step)], handB: [-2 + 11 * step, 11 - 2 * Math.abs(step)], ear: 7 * wave(i, 4), cloth: -7 + 4 * wave(i, 4), headRot: 2 * wave(i, 4), mouth: 'grin' };
  } },
  Jump: { frames: 2, pose: i => [
    { y: 5, squash: 0.9, lean: 5, footF: [9, 0], footB: [-9, 0], handF: [5, 17], handB: [-15, 13], ear: 10, eyes: 'focus', mouth: 'flat' },
    { y: -6, squash: 1.06, lean: 4, footF: [10, -11], footB: [-7, -3], handF: [31, -15], handB: [-25, -9], ear: 20, cloth: 12, mouth: 'open' }][i] },
  Fall: { loop: true, frames: 2, pose: i => ({ y: -6, squash: 1.03, footF: [9, -5 - i * 2], footB: [-9, -8 + i * 2], handF: [31, -19 + i * 5], handB: [-27, -14 - i * 5], ear: -26 - i * 6, cloth: -22 + i * 8, eyes: 'wide', mouth: 'open' }) },
  Land: { frames: 2, pose: i => [
    { y: 9, squash: 0.82, footF: [12, 0], footB: [-12, 0], handF: [19, 9], handB: [-18, 9], ear: 20, headY: 2, eyes: 'shut', mouth: 'flat' },
    { y: 4, squash: 0.94, footF: [10, 0], footB: [-10, 0], handF: [15, 11], handB: [-14, 12], ear: 8, eyes: 'open', mouth: 'flat' }][i] },
  Aim: { frames: 1, pose: () => AIM },
  Fire: { frames: 3, pose: i => [
    { ...AIM, x: -3, lean: -7, handF: [21, 0], handB: [12, 5], headRot: -5, ear: -14, eyes: 'shut', mouth: 'open', cloth: 8 },
    { ...AIM, x: -2, lean: -3, handF: [24, 0], handB: [15, 5], ear: -6, mouth: 'open', cloth: 4 },
    AIM][i] },
  Hit: { frames: 2, pose: i => [
    { x: -4, lean: -15, headRot: -10, headX: -2, footF: [10, -4], footB: [-7, 0], handF: [26, -9], handB: [-25, -5], ear: -22, eyes: 'hurt', mouth: 'open', spark: 1 },
    { x: -2, lean: -8, headRot: -5, footF: [9, 0], footB: [-8, 0], handF: [14, 3], handB: [-14, 5], ear: -10, eyes: 'hurt', mouth: 'frown' }][i] },
  Death: { frames: 6, pose: i => [
    { x: -3, lean: -12, headRot: -10, handF: [17, -7], handB: [-16, -5], ear: -20, eyes: 'hurt', mouth: 'open' },
    { roll: -28, drop: 1, x: -2, footF: [10, -5], handF: [17, -10], handB: [-16, -8], ear: -26, eyes: 'hurt', mouth: 'open' },
    { roll: -58, drop: 8, footF: [10, -2], footB: [-5, -3], handF: [24, -14], handB: [-10, -2], ear: 40, eyes: 'dead', mouth: 'open' },
    { roll: -90, drop: 18, footF: [8, -3], footB: [-6, 0], handF: [24, -12], handB: [-7, 5], ear: 58, eyes: 'dead', mouth: 'open' },
    { roll: -86, drop: 15, footF: [10, -5], footB: [-6, 0], handF: [25, -4], handB: [-7, 7], ear: 48, eyes: 'dead', mouth: 'open' },
    { roll: -90, drop: 18, footF: [8, 0], footB: [-6, 0], handF: [14, 8], handB: [-7, 10], ear: 60, eyes: 'dead', mouth: 'tongue' }][i] },
  Dig: { loop: true, frames: 4, pose: i => [
    { lean: 2, y: 0, handF: [25, -10], handB: [15, -2], footF: [12, 0], footB: [-10, 0], eyes: 'focus', mouth: 'flat' },
    { lean: 12, y: 3, handF: [27, 3], handB: [17, 8], footF: [12, 0], footB: [-10, 0], eyes: 'focus', mouth: 'frown', ear: 8 },
    { lean: 19, y: 6, handF: [25, 11], handB: [15, 14], footF: [12, 0], footB: [-10, 0], eyes: 'shut', mouth: 'frown', ear: 14, squash: 0.95 },
    { lean: 9, y: 2, handF: [27, -1], handB: [17, 5], footF: [12, 0], footB: [-10, 0], eyes: 'focus', mouth: 'flat', ear: -6 }][i] },
  Craft: { frames: 3, pose: i => [
    { lean: 6, headRot: 6, handF: [21, 5], handB: [15, 9], eyes: 'down', mouth: 'flat' },
    { lean: 4, headRot: 4, handF: [27, -14], handB: [16, 9], eyes: 'down', mouth: 'grin', ear: -6 },
    { lean: 9, headRot: 8, y: 2, handF: [22, 7], handB: [15, 9], eyes: 'shut', mouth: 'grin', ear: 10, spark: 2 }][i] },
  Ability: { frames: 4, pose: i => [
    { y: 4, squash: 0.93, handF: [7, 9], handB: [-6, 10], eyes: 'shut', mouth: 'flat', ear: 10 },
    { y: 5, squash: 0.91, handF: [5, 6], handB: [-4, 7], eyes: 'focus', mouth: 'flat', ear: 14 },
    { y: -3, squash: 1.05, handF: [32, -24], handB: [-28, -22], eyes: 'wide', mouth: 'open', ear: -18, cloth: 14, spark: 3 },
    { y: -1, squash: 1.02, handF: [28, -14], handB: [-27, -12], eyes: 'focus', mouth: 'grin', ear: -8, cloth: 8 }][i] },
  PickUp: { frames: 4, pose: i => [
    { lean: 12, y: 5, squash: 0.95, handF: [23, 12], handB: [-9, 10], eyes: 'down', mouth: 'flat', footF: [11, 0], footB: [-10, 0] },
    { lean: 22, y: 9, squash: 0.9, handF: [21, 14], handB: [-13, 4], eyes: 'down', mouth: 'grin', footF: [12, 0], footB: [-10, 0] },
    { lean: 8, y: 3, handF: [15, 4], handB: [-9, 10], eyes: 'open', mouth: 'grin' },
    { lean: 0, y: 0, handF: [31, -24], handB: [-11, 12], eyes: 'shut', mouth: 'open', ear: -10 }][i] },
  Throw: { frames: 4, pose: i => [
    { lean: -9, handF: [-18, -12], handB: [17, 4], footF: [10, 0], footB: [-9, 0], eyes: 'focus', mouth: 'flat', ear: 8 },
    { lean: -14, x: -2, handF: [-27, -16], handB: [21, 1], footF: [11, -4], footB: [-9, 0], eyes: 'focus', mouth: 'frown', ear: 12 },
    { lean: 13, x: 2, handF: [30, -9], handB: [-14, 7], footF: [13, 0], footB: [-11, 0], eyes: 'wide', mouth: 'open', ear: -20, cloth: -12 },
    { lean: 15, x: 2, handF: [26, 8], handB: [-16, 5], footF: [13, 0], footB: [-11, -3], eyes: 'open', mouth: 'grin', ear: -8, cloth: -6 }][i] },
  Victory: { loop: true, frames: 6, pose: i => {
    const hop = Math.max(0, wave(i, 6));
    return { y: i === 4 || i === 5 ? 4 : -8 * hop, squash: i >= 4 ? 0.93 : 1.02, footF: [8, -8 * hop], footB: [-8, -8 * hop], handF: [31, -28 + (i % 2) * 6], handB: [-27, -22 - (i % 2) * 6], ear: i >= 4 ? 12 : -14, cloth: 10 * hop, eyes: i % 3 === 0 ? 'open' : 'shut', mouth: 'open', headRot: 4 * wave(i, 6, 0.25) };
  } },
  Defeat: { frames: 4, pose: i => ({ y: 1 + i * 2, squash: 1 - i * 0.025, lean: 3 + i * 3, headY: i * 1.4, headRot: 3 + i * 4, handF: [11 - i * 0.5, 13 + i], handB: [-9 + i, 14 + i], ear: 8 + i * 11, eyes: i < 2 ? 'down' : 'shut', mouth: 'frown' }) },
};

function ear(p, hero, side, angle) {
  // Drawn pointing outwards along +x from the side of the head, then mirrored for the back ear.
  const l = hero.ear;
  const shape = p.path(`M-3,-7 C${l * 0.35},-12 ${l * 0.75},-10 ${l},-9 C${l * 0.8},0 ${l * 0.45},7 -3,7 Z`, hero.skin)
    + p.path(`M1,-3 C${l * 0.35},-7 ${l * 0.6},-7 ${l * 0.78},-6.5 C${l * 0.55},0 ${l * 0.35},3 1,3 Z`, '#c98a6a', 0);
  return group(shape, `translate(${side * (hero.head[0] - 3)},-1) scale(${side},1) rotate(${r(angle)})`);
}

function eye(p, x, y, size, mood) {
  if (mood === 'shut') return p.line(`M${x - size},${y} Q${x},${y - size * 1.2} ${x + size},${y}`, undefined, 2.2);
  if (mood === 'hurt') return p.line(`M${x - size},${y - size} L${x + size * 0.6},${y} L${x - size},${y + size}`, undefined, 2.2);
  if (mood === 'dead') return p.line(`M${x - size * 0.8},${y - size * 0.8} L${x + size * 0.8},${y + size * 0.8} M${x + size * 0.8},${y - size * 0.8} L${x - size * 0.8},${y + size * 0.8}`, undefined, 2.4);
  const big = mood === 'wide' ? 1.15 : 1;
  const look = mood === 'down' ? [1, 2] : [1.6, 0];
  const lid = mood === 'focus' ? p.line(`M${x - size - 1},${y - size - 1} L${x + size},${y - size + 1.5}`, undefined, 2.6) : '';
  return p.ellipse(x, y, size * big, size * big * 1.08, '#fff3b8', 2) + p.ellipse(x + look[0], y + look[1], size * 0.45, size * 0.55, '#2a1f2b', 0) + lid;
}

function mouth(p, mood, tusks) {
  const tusk = tusks ? p.path('M1,11 l1.6,-6 l2.8,5.4 Z', '#fff4d6', 1.6) + p.path('M14,10.4 l1.2,-5.6 l2.4,4.6 Z', '#fff4d6', 1.6) : '';
  switch (mood) {
    case 'open': return p.path('M1,8 Q9,6.5 17,7.5 Q16,16 9,16 Q2,15.5 1,8 Z', '#6b2233', 2.2) + p.path('M3.5,8.3 l2,3.4 l2.2,-3.7 Z', '#fff4d6', 0) + p.path('M11.5,7.8 l1.6,3.4 l2,-3.4 Z', '#fff4d6', 0) + tusk;
    case 'tongue': return p.line('M2,10 Q9,12.5 16,9.5', undefined, 2.2) + p.path('M8,11.5 Q8,17 11,17 Q14,17 13.4,10.8 Z', '#d9687a', 1.8);
    case 'flat': return p.line('M3,10.5 L16,10', undefined, 2.2) + tusk;
    case 'frown': return p.line('M3,12 Q9,8 16,11.5', undefined, 2.2) + tusk;
    default: return p.path('M1,8.5 Q9,12.5 17,8 Q14,15 8,14.5 Q3,14 1,8.5 Z', '#fff4d6', 2) + p.line('M6,11 L6.2,13.8 M10.5,11 L10.6,14 ', undefined, 1.2) + tusk;
  }
}

function head(p, name, hero, pose) {
  const [w, h] = hero.head, big = name === 'Bruiser';
  let out = '';
  if (name === 'Sneak') out += p.gear(() => p.path(`M-${w + 3},14 C-${w + 8},-10 -14,-${h + 11} 3,-${h + 7} C18,-${h + 5} ${w + 4},-8 ${w - 2},14 C6,21 -12,21 -${w + 3},14 Z`, '#3f3854'));
  out += ear(p, hero, -1, -6 - pose.ear) + ear(p, hero, 1, -6 - pose.ear);
  out += p.ellipse(0, 0, w, h, hero.skin);
  out += p.path(`M-${w - 4},6 C-12,${h + 1} 10,${h + 1} ${w - 5},8 C8,14 -8,14 -${w - 4},6 Z`, hero.shade, 0);
  if (big) out += p.path(`M-12,10 Q4,26 ${w - 3},9 Q${w},2 ${w - 3},3 L-12,4 Z`, hero.skin, 0) + p.line(`M-12,12.5 Q4,25 ${w - 3.5},8`, undefined, 2.4);

  if (name === 'Sneak') {
    // Mask in the team colour under a deep hood.
    out += p.path(`M-${w - 1},-6 Q4,-11 ${w},-5 L${w},4 Q4,0 -${w - 1},5 Z`, 'TEAM', 2.2);
  }
  out += eye(p, 1, -3, 5, pose.eyes) + eye(p, 14, -3.2, 4.4, pose.eyes);
  out += mouth(p, pose.mouth, big);
  out += p.path('M6,-2 C8,-4 13,-1 17,5 C16,8.5 10,8.5 6.5,6.5 C4,5 4.5,0 6,-2 Z', hero.belly, 2.2);

  return out + p.gear(() => headgear(p, name, w, h));
}

/** What a hero wears by default; kept apart so a shop hat can take its place. */
function headgear(p, name, w, h) {
  if (name === 'Bruiser') {
    return p.path(`M-${w},-4 C-${w - 2},-${h + 5} -8,-${h + 8} 1,-${h + 8} C12,-${h + 8} ${w - 1},-${h + 3} ${w},-5 L${w - 2},-8 Q0,-12 -${w - 2},-6 Z`, '#8d8f99')
      + p.path(`M-15,-17 Q-8,-24 2,-23 Q-8,-19 -13,-12 Z`, '#b9bcc6', 0)
      + p.path(`M-${w},-3.5 Q0,-12.5 ${w},-5 L${w},-9 Q0,-17 -${w - 1},-8.5 Z`, 'TEAM', 2.2)
      + p.path('M-4,-25 L0,-36 L5,-25.5 Z', '#c8a15a') + p.ellipse(-13, -16.5, 1.6, 1.6, '#5f616b', 0) + p.ellipse(14, -16.5, 1.6, 1.6, '#5f616b', 0);
  }
  if (name === 'Tinkerer') {
    return p.path(`M-13,-13 L-18,-27 L-9,-21 L-5,-32 L1,-21.5 L8,-30 L9,-17 Z`, '#d9622e')
      + p.path(`M-${w},-6 Q0,-16 ${w},-7 L${w - 1},-12 Q0,-21 -${w - 2},-11 Z`, 'TEAM', 2.2)
      + p.ellipse(1, -12.5, 7, 6.4, '#b87a35') + p.ellipse(1, -12.5, 4.4, 4, '#8fe0e8', 1.6)
      + p.ellipse(15, -11.6, 5.6, 5.8, '#b87a35') + p.ellipse(15, -11.6, 3.4, 3.6, '#8fe0e8', 1.6)
      + p.line('M-0.6,-14 L1.2,-15.2 M14,-13 L15.4,-14', '#ffffff', 1.6);
  }
  if (name === 'Sneak') {
    return p.path(`M-${w + 1},2 C-${w + 6},-16 -12,-${h + 11} 3,-${h + 8} C17,-${h + 6} ${w + 3},-14 ${w + 1},-4 C13,-13 -4,-15 -13,-9 Q-19,-5 -${w + 1},2 Z`, '#544a6e')
      + p.path(`M-19,-10 Q-12,-24 2,-23 Q-9,-18 -15,-8 Z`, '#6c6189', 0);
  }
  return p.path(`M-${w - 1},-7 C-${w - 1},-${h + 8} -8,-${h + 10} 0,-${h + 10} C10,-${h + 10} ${w - 2},-${h + 6} ${w - 1},-8 Z`, '#eeb52f')
      + p.path('M-14,-16 Q-9,-25 0,-25 Q-8,-20 -10,-12 Z', '#ffd968', 0)
      + p.path(`M-5,-${h + 10} Q0,-${h + 12} 5,-${h + 9.6} L6,-9 L-5,-9 Z`, 'TEAM', 2.2)
      + p.path(`M-${w + 2},-5 Q0,-12 ${w + 7},-7 Q${w + 8},-10.5 ${w + 4},-11.5 Q0,-16 -${w + 1},-9.5 Z`, '#d99a1f')
      + p.ellipse(15, -18, 5.2, 5.2, '#70737d') + p.ellipse(16.4, -18, 3.3, 3.8, '#fff6c4', 1.6);
}

function torso(p, name, hero, pose) {
  const w = hero.torso, h = hero.torsoH;
  const body = fill => p.path(`M-${w - 2},-${h} Q0,-${h + 4} ${w - 2},-${h} Q${w + 2},0 ${w - 1},${h - 2} Q0,${h + 4} -${w - 1},${h - 2} Q-${w + 2},0 -${w - 2},-${h} Z`, fill);
  switch (name) {
    case 'Bruiser': return body(hero.skin) + p.path(`M3,-8 Q${w - 2},-6 ${w - 3},6 Q8,10 2,7 Z`, hero.belly, 0)
      + p.path(`M-${w - 3},-${h - 1} L-7,-${h + 2} L${w - 1},5 L${w - 2},${h - 4} Z`, 'TEAM', 2.2)
      + p.path(`M-${w - 0.5},${h - 7} Q0,${h} ${w - 0.5},${h - 7} L${w - 1},${h - 1} Q0,${h + 5} -${w - 1},${h - 1} Z`, '#5a3d28') + p.rect(1, h - 5, 8, 7, '#c8a15a', 1.5, 2);
    case 'Tinkerer': return body('#c9a878') + p.path(`M-4,-${h - 3} L${w - 2},-${h - 3} L${w},${h - 1} Q4,${h + 4} -6,${h} Z`, '#8a5a35')
      + p.rect(0, 1, 9, 7.5, '#a9734a', 1.5, 1.8) + p.line('M3,1 L2,-4 M6,1 L7,-3', '#c2c5cf', 2)
      + p.path(`M-${w - 1},-${h} Q2,-${h - 5} ${w},-${h} L${w - 3},-${h - 6} L4,-2 L-5,-${h - 7} Z`, 'TEAM', 2.2);
    case 'Sneak': return body('#4b4462') + p.path(`M-2,-${h - 2} L6,${h - 3}`, 'none', 2, '#2f2940')
      + p.path(`M-${w - 1},4 Q0,9 ${w},4 L${w - 1},9 Q0,14 -${w - 1},9 Z`, '#7a5638', 2) + p.path(`M-${w + 2},-${h + 1} Q2,-${h - 4} ${w + 3},-${h + 1} Q${w + 2},-${h - 7} 3,-${h - 9} Q-${w + 1},-${h - 8} -${w + 2},-${h + 1} Z`, 'TEAM', 2.2);
    default: return body('#d8c9a3') + p.path(`M-${w},0 L-5,-1 L-5,-8 L${w - 3},-8 L${w - 2},-1 L${w},0 L${w - 1},${h - 1} Q0,${h + 4} -${w - 1},${h - 1} Z`, '#4f78a0')
      + p.path(`M-3,-8 L-7,-${h + 2} L-11,-${h} L-5,-4 Z`, 'TEAM', 2) + p.path(`M${w - 4},-8 L${w - 6},-${h + 1} L${w - 2},-${h} L${w - 2},-4 Z`, 'TEAM', 2)
      + p.rect(-1, -5, 8.5, 6.5, 'TEAM', 1.5, 1.8) + p.ellipse(-4, -6.5, 1.4, 1.4, '#eeb52f', 0);
  }
}

/** Cape, scarf tails and back gear: everything behind the torso. */
function back(p, name, hero, pose) {
  const c = pose.cloth;
  const tails = pose.roll > -40; // lying down, the scarf tails are under the body
  if (name === 'Sneak') return p.path(`M8,-12 L-8,-13 C-16,-4 -${r(19 - c * 0.2)},8 -${r(20 - c * 0.5)},${r(21 + Math.min(0, -c) * 0.8)} L-${r(13 - c * 0.3)},${r(17 - Math.max(0, c) * 0.7)} L-8,${r(22 - Math.max(0, c) * 0.5)} L-3,17 L5,18 Z`, '#3f3854')
    + (!tails ? '' : p.path(`M-8,-12 C-16,-13 -20,${r(-9 - c * 0.3)} -27,${r(-5 - c * 0.6)} L-25,${r(1 - c * 0.5)} C-18,-4 -14,-5 -8,-5 Z`, 'TEAM_SHADE', 2.2));
  if (name === 'Digger') return group(p.rect(-6, -11, 12, 19, '#7c7f8a', 3) + p.path('M-6,-11 L0,-24 L6,-11 Z', '#b9bcc6') + p.line('M-4.4,-14.5 L3,-17 M-5,-10.5 L4.6,-13.6', '#70737d', 2), 'translate(-15,0) rotate(-16)');
  if (name === 'Tinkerer') return group(p.rect(-8, -9, 13, 18, '#8a5a35', 3) + p.line('M2,-10 L3,-19', '#9a9da8', 3.4) + p.ellipse(3, -20.5, 3.6, 3.6, '#9a9da8', 2) + p.line('M-4,-10 L-6,-17', '#d9622e', 3.4), 'translate(-13,0)');
  return '';
}

function limb(p, from, to, bend, color, width) {
  const mx = (from[0] + to[0]) / 2 + bend[0], my = (from[1] + to[1]) / 2 + bend[1];
  return p.tube(`M${r(from[0])},${r(from[1])} Q${r(mx)},${r(my)} ${r(to[0])},${r(to[1])}`, color, width, 2.4);
}

function arm(p, name, hero, shoulder, hand, front) {
  // Hands are measured from the middle of the chest, so every hero reaches the same spot.
  const at = [hand[0], hand[1] - 7];
  const sleeve = { Bruiser: hero.skin, Tinkerer: '#c9a878', Sneak: '#4b4462', Digger: '#d8c9a3' }[name];
  let out = limb(p, shoulder, at, hand[1] < -11 ? [front ? 6 : -6, 5] : [front ? -3 : -4, 4], sleeve, hero.arm * 0.82);
  const glove = { Bruiser: hero.skin, Tinkerer: '#8a5a35', Sneak: hero.skin, Digger: '#c77a2c' }[name];
  out += p.ellipse(at[0], at[1], hero.arm * 0.58 + 1.2, hero.arm * 0.56 + 1, glove, 2.4);
  if (name === 'Bruiser') out += front
    ? p.path(`M${shoulder[0] - 9},${shoulder[1] + 4} Q${shoulder[0] - 9},${shoulder[1] - 9} ${shoulder[0] + 1},${shoulder[1] - 9} Q${shoulder[0] + 9},${shoulder[1] - 8} ${shoulder[0] + 8},${shoulder[1] + 4} Z`, '#8d8f99')
      + p.path(`M${shoulder[0] - 2},${shoulder[1] - 8} l3,-7 l3.5,7.5 Z`, '#c8a15a', 2) + p.ellipse(shoulder[0] - 4, shoulder[1], 1.4, 1.4, '#5f616b', 0) + p.ellipse(shoulder[0] + 4, shoulder[1], 1.4, 1.4, '#5f616b', 0)
    : p.ellipse(shoulder[0] - 1, shoulder[1] - 1, 8, 7.5, '#70737d');
  return out;
}

function spark(p, kind) {
  if (!kind) return '';
  const star = (x, y, s, c) => p.path(`M${x},${y - s} L${x + s * 0.3},${y - s * 0.3} L${x + s},${y} L${x + s * 0.3},${y + s * 0.3} L${x},${y + s} L${x - s * 0.3},${y + s * 0.3} L${x - s},${y} L${x - s * 0.3},${y - s * 0.3} Z`, c, 1.8);
  if (kind === 1) return star(99, 58, 8, '#ffe27a') + star(107, 74, 5, '#fff3b8');
  if (kind === 2) return star(94, 88, 6, '#ffe27a') + star(102, 80, 4, '#ffb347');
  return star(20, 62, 6, '#ffe27a') + star(108, 60, 6, '#ffe27a') + star(64, 12, 5, '#fff3b8');
}

const GROUND = 124.6;

/** Nested transforms of a pose: the whole goblin, everything above the hips, the head. */
const stages = pose => ({
  whole: [['translate', 64 + pose.x, GROUND], ['translate', 0, pose.roll ? pose.drop : 0], ['rotate', pose.roll, 0, -40]],
  upper: [['translate', 0, -26 + pose.y], ['rotate', pose.lean, 0, 12], ['scale', 2 - pose.squash, pose.squash]],
  head: [['translate', 2 + pose.headX, -27 + pose.headY], ['rotate', pose.headRot - pose.lean * 0.6]],
});

/** Top of the bare skull for every pose, in Unity units from the feet; angles turn counter-clockwise. */
export function hatAnchor(name, rawPose) {
  const { whole, upper, head } = stages({ ...REST, ...rawPose });
  const at = place([...whole, ...upper, ...head], [0, -HEROES[name].head[1]]);
  const units = pixels => Math.round(pixels / 64 * 1000) / 1000;
  return { x: units(at.x - 64), y: units(128 - at.y), deg: r(-at.deg) };
}

/** One frame as SVG markup in a 128x128 cell. */
export function drawGoblin(name, rawPose, mode = 'scene') {
  const p = new Pen(mode), hero = HEROES[name], pose = { ...REST, ...rawPose };
  const steps = stages(pose), hip = [0, -15 + pose.y * 0.8];
  const leg = (foot, side) => {
    const ankle = [foot[0], foot[1] - 8];
    return limb(p, [side * hero.torso * 0.42, hip[1]], ankle, [2, 0], hero.pants, hero.arm * 0.5 + 4)
      + p.path(`M${r(foot[0] - 5.5)},${r(foot[1] - 6)} Q${r(foot[0] + 2)},${r(foot[1] - 8)} ${r(foot[0] + 4)},${r(foot[1] - 4.8)} Q${r(foot[0] + 10)},${r(foot[1] - 4)} ${r(foot[0] + 9.5)},${r(foot[1])} L${r(foot[0] - 6)},${r(foot[1])} Z`, hero.boot, 2.4);
  };
  const raised = pose.handF[1] < -11 && pose.handF[0] > 0; // keeps a raised arm beside the face, not across it
  const shoulderY = -8, upper =
    back(p, name, hero, pose)
    + arm(p, name, hero, [-hero.torso * 0.62, shoulderY], pose.handB, false)
    + torso(p, name, hero, pose)
    + group(head(p, name, hero, pose), attribute(steps.head))
    + arm(p, name, hero, [raised ? hero.torso * 0.75 : name === 'Bruiser' ? -7 : -hero.torso * 0.1, shoulderY + 2], pose.handF, true);
  const body = leg(pose.footB, -1) + leg(pose.footF, 1)
    + group(upper, attribute(steps.upper));
  return group(body, attribute(steps.whole)) + (mode === 'body' || mode === 'scene' ? spark(p, pose.spark) : '');
}

/** Every frame of every clip in atlas order. */
export const FRAMES = Object.entries(CLIPS).flatMap(([clip, c]) =>
  Array.from({ length: c.frames }, (_, i) => ({ clip, index: i, pose: c.pose(i) })));
