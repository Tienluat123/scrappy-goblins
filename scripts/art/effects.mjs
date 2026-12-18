// Effect frames: explosions, glue, magnet, air, sparks, muzzle flash, hit, dirt, trail, pickup and chest.
// 128 units are one Unity unit, like the heroes. Every frame is drawn around (0, 0).
import { INK, line, mix } from './rig.mjs';

const TAU = Math.PI * 2;
const round = v => Math.round(v * 10) / 10;
const range = (n, fn) => Array.from({ length: n }, (_, i) => fn(i));
const at = (markup, x, y, opacity = 1) => `<g transform="translate(${round(x)} ${round(y)})" opacity="${opacity}">${markup}</g>`;

/** A repeatable 0..1 sequence, so the art comes out the same on every run. Not used for anything secret. */
function sequence(seed) {
  let state = seed * 7919 + 17;
  return () => {
    state = (state * 16807) % 2147483647;
    return state / 2147483647;
  };
}

/** Three tones each: light, middle, dark. */
const FIRE = ['#fff3b0', '#ffb42e', '#e8542c'];
const SMOKE = ['#b8a9a6', '#8d7c80', '#675762'];
const PALE = ['#d8cfc9', '#b3a7a6', '#938589'];
const DIRT = ['#f0d3a2', '#d9a868', '#b4713f'];
const SCRAP = ['#9a9da8', '#c4622c', '#5b6a72'];

function star(points, outer, inner, color, seed, outline = 8) {
  const next = sequence(seed);
  const d = range(points * 2, i => {
    const angle = (i * Math.PI) / points;
    const reach = i % 2 ? inner : outer * (0.82 + next() * 0.3);
    return `${i ? 'L' : 'M'}${round(Math.cos(angle) * reach)},${round(Math.sin(angle) * reach)}`;
  }).join(' ');
  return `<path d="${d} Z" fill="${color}" stroke="${INK}" stroke-width="${outline}" stroke-linejoin="round"/>`;
}

/** Round lumps that share one outline, lit from the top left. */
function cloud(lumps, spread, radius, [light, middle, dark], seed) {
  const next = sequence(seed);
  const balls = range(lumps, i => {
    const angle = (i / lumps) * TAU + next() * 0.5;
    const reach = spread * (0.75 + next() * 0.4);
    return [Math.cos(angle) * reach, Math.sin(angle) * reach, radius * (0.7 + next() * 0.5)];
  });
  balls.push([0, 0, spread * 0.95]);
  const pass = (color, shift, size, extra = '') =>
    balls.map(([x, y, r]) => `<circle cx="${round(x - shift * r)}" cy="${round(y - shift * 1.2 * r)}" r="${round(r * size)}" fill="${color}" ${extra}/>`).join('');
  return pass(INK, 0, 1, `stroke="${INK}" stroke-width="15"`) + pass(dark, 0, 1) + pass(middle, 0.1, 0.88) + pass(light, 0.22, 0.55);
}

function puffs(count, spread, radius, colors, seed, lift) {
  const next = sequence(seed);
  return range(count, i => {
    const angle = (i / count) * TAU + 0.5 + next() * 0.4;
    const size = radius * (0.75 + next() * 0.5);
    return at(cloud(5, size * 0.75, size * 0.5, colors, seed + i * 7), Math.cos(angle) * spread, Math.sin(angle) * spread * 0.7 - lift);
  }).join('');
}

function bits(count, reach, colors, seed, size, lift = 0) {
  const next = sequence(seed);
  return range(count, i => {
    const angle = (i / count) * TAU + next() * 0.8;
    const d = reach * (0.8 + next() * 0.35);
    const z = size * (0.6 + next() * 0.7);
    const shape = `M${round(-z)},${round(-z * 0.6)} L${round(z * 0.7)},${round(-z)} L${round(z)},${round(z * 0.7)} L${round(-z * 0.6)},${round(z)} Z`;
    const place = `translate(${round(Math.cos(angle) * d)} ${round(Math.sin(angle) * d - lift)}) rotate(${round(next() * 360)})`;
    return `<path d="${shape}" transform="${place}" fill="${colors[i % colors.length]}" stroke="${INK}" stroke-width="5" stroke-linejoin="round"/>`;
  }).join('');
}

const ring = (r, width, opacity) => `<circle r="${round(r)}" fill="none" stroke="#fff6d8" stroke-width="${width}" opacity="${opacity}"/>`;

/** Flash, burst, fireball, cooling fireball, smoke, then two frames of smoke breaking up. */
function explosion(R, lumps, colors, seed, scrap = SCRAP) {
  const [light, middle, dark] = colors;
  return [
    star(8, R * 0.55, R * 0.28, light, seed),
    star(lumps, R * 1.1, R * 0.62, dark, seed + 1) + star(lumps, R * 0.85, R * 0.48, middle, seed + 2, 0) + star(lumps, R * 0.55, R * 0.3, '#ffffff', seed + 3, 0),
    ring(R * 1.05, 9, 0.9) + cloud(lumps, R * 0.6, R * 0.36, colors, seed + 4) + bits(7, R * 1.05, scrap, seed, R * 0.08),
    ring(R * 1.2, 5, 0.5) + cloud(lumps, R * 0.66, R * 0.33, [middle, dark, SMOKE[2]], seed + 5) + bits(7, R * 1.2, scrap, seed, R * 0.075, R * 0.06),
    at(cloud(lumps, R * 0.66, R * 0.33, SMOKE, seed + 7), 0, -R * 0.12) + bits(6, R * 1.3, scrap, seed, R * 0.06),
    at(puffs(4, R * 0.55, R * 0.34, PALE, seed + 8, R * 0.3), 0, 0, 0.8),
    at(puffs(3, R * 0.6, R * 0.2, PALE, seed + 9, R * 0.5), 0, 0, 0.45),
  ];
}

/** A puddle standing on y = 0 whose bubbles swell and pop. */
function glue(frame) {
  const bubble = (x, y, start, largest) => {
    const size = largest * [0.45, 0.75, 1, 0][(frame + start) % 4];
    return size ? `<circle cx="${x}" cy="${y}" r="${round(size)}" fill="#dff07a" stroke="${INK}" stroke-width="6"/>` : line(`M${x - 13},${y - 8} L${x - 20},${y - 18} M${x + 13},${y - 8} L${x + 20},${y - 18}`, '#dff07a', 6);
  };
  const wave = [0, 4, 6, 3][frame];
  return (
    `<path d="M-170,-6 C-176,-40 -120,-34 -104,-${50 + wave} C-84,-${80 - wave} -32,-${66 + wave} -12,-72 C26,-${88 - wave} 58,-60 88,-${52 + wave} C130,-50 176,-28 166,-6 C158,2 -160,2 -170,-6 Z" fill="#b8d93b" stroke="${INK}" stroke-width="8" stroke-linejoin="round"/>` +
    line(`M-128,-24 C-98,-38 -60,-42 -26,-${50 + wave / 2} M40,-48 C66,-48 90,-40 112,-32`, '#f3ffb5', 11) +
    bubble(-52, -62, 0, 18) + bubble(62, -62, 2, 15) + bubble(4, -70, 1, 13)
  );
}

/** Rings that close in on the centre. The last frame leads back into the first. */
function magnet(frame) {
  const rings = range(3, i => {
    const phase = (i + frame / 6) / 3;
    const r = 170 - 130 * phase;
    const turn = round(i * 40 + frame * (40 / 6));
    const d = `M${round(-r)},0 A${round(r)},${round(r)} 0 0 1 ${round(r * 0.5)},${round(-r * 0.87)} M${round(r)},0 A${round(r)},${round(r)} 0 0 1 ${round(-r * 0.5)},${round(r * 0.87)}`;
    const opacity = Math.min(1, phase * 6 + 0.15, (1 - phase) * 4);
    return `<g transform="rotate(${turn})" opacity="${round(opacity)}">${line(d, INK, 22 - 8 * phase)}${line(d, mix('#3a78d8', '#8df3ff', phase), 12 - 4 * phase)}</g>`;
  }).join('');
  return rings + star(6, 40 + (frame % 3) * 4, 20, '#ffffff', 5, 7) + at(bits(5, 140 - frame * 12, ['#9a9da8'], 8, 13), 0, 0, [0.5, 1, 1, 1, 1, 0.5][frame]);
}

/** Gusts that leave the nozzle at (0, 0) and run to the right. */
function air(frame) {
  const reach = [110, 210, 300, 330, 345][frame];
  const start = [0, 10, 40, 130, 220][frame];
  const gusts = [-1, -0.36, 0.36, 1].map(side => {
    const y = x => round(side * (10 + x * 0.24));
    const curl = side < 0 ? -1 : 1;
    const d = `M${start},${y(start)} Q${(start + reach) / 2},${round(y((start + reach) / 2) - 10 * curl)} ${reach},${y(reach)} q22,${4 * curl} 20,${-18 * curl} q-10,${-14 * curl} -24,${-2 * curl}`;
    return line(d, INK, 18) + line(d, '#f4fbff', 9);
  }).join('');
  const cone = `<path d="M${start},${-10 - start * 0.24} L${reach},${-10 - reach * 0.3} Q${reach + 44},0 ${reach},${10 + reach * 0.3} L${start},${10 + start * 0.24} Z" fill="#ffffff" opacity=".35"/>`;
  return at(cone + gusts, 0, 0, [1, 1, 1, 0.75, 0.4][frame]);
}

function rays(count, from, to, colors, [start, end], seed) {
  const next = sequence(seed);
  return range(count, i => {
    const angle = start + ((end - start) * i) / (count - 1) + next() * 0.12;
    const reach = from + (to - from) * (0.65 + next() * 0.35);
    const d = `M${round(Math.cos(angle) * from)},${round(Math.sin(angle) * from)} L${round(Math.cos(angle) * reach)},${round(Math.sin(angle) * reach)}`;
    return line(d, INK, 15) + line(d, colors[i % colors.length], 8);
  }).join('');
}

const UP = [-2.9, -0.4];
const sparks = frame => rays(8, 20 + frame * 8, [90, 165, 140, 170][frame], ['#ffd23f', '#fff3b0', '#ff8a2b'], UP, 4 + frame * 3) + star(7, [44, 36, 46, 34][frame], 19, '#fff3b0', 6 + frame, 7);

function muzzle(frame) {
  const [length, width] = [[110, 34], [176, 60], [120, 26]][frame];
  const d = (l, w) => `M0,${-w * 0.3} L${l * 0.28},${-w * 0.45} L${l * 0.62},${-w} L${l * 0.55},${-w * 0.32} L${l},0 L${l * 0.55},${w * 0.32} L${l * 0.62},${w} L${l * 0.28},${w * 0.45} L0,${w * 0.3} Z`;
  return `<path d="${d(length, width)}" fill="${frame === 2 ? '#e8542c' : '#ffb42e'}" stroke="${INK}" stroke-width="8" stroke-linejoin="round"/><path d="${d(length * 0.68, width * 0.5)}" fill="#fff6d8"/>`;
}

const ALL_ROUND = [0, 5.5];
const hit = [
  star(6, 46, 22, '#ffffff', 7),
  rays(8, 44, 124, ['#ffffff', '#fff3b0'], ALL_ROUND, 9) + star(6, 82, 40, '#ffffff', 7) + star(6, 48, 24, '#e8542c', 8, 0),
  rays(8, 76, 130, ['#ffffff', '#fff3b0'], ALL_ROUND, 9) + star(6, 58, 27, '#ffb42e', 7),
  at(rays(8, 100, 128, ['#ffffff', '#fff3b0'], ALL_ROUND, 9), 0, 0, 0.6),
];

/** Dirt thrown up from the ground. */
const dirt = [
  cloud(6, 26, 16, DIRT, 31) + bits(6, 46, ['#b4713f', '#7d4029', '#f3c878'], 32, 12, 8),
  cloud(7, 54, 30, DIRT, 31) + bits(9, 92, ['#b4713f', '#7d4029', '#f3c878'], 32, 14, 26),
  cloud(8, 70, 34, DIRT, 33) + bits(9, 122, ['#b4713f', '#7d4029', '#f3c878'], 32, 13, 22),
  at(puffs(4, 66, 40, DIRT, 35, 20), 0, 0, 0.85) + bits(8, 130, ['#b4713f', '#7d4029'], 32, 10, -6),
  at(puffs(3, 76, 24, DIRT, 37, 36), 0, 0, 0.5),
];

/** A small puff left behind a flying projectile. */
const trail = range(4, i => at(cloud(5, 15 + i * 4, 13 + i * 2, PALE, 41 + i), 0, -i * 5, [0.9, 0.75, 0.5, 0.25][i]));

const spark = (x, y, r, color) =>
  `<path d="M${x},${y - r} Q${x},${y} ${x + r},${y} Q${x},${y} ${x},${y + r} Q${x},${y} ${x - r},${y} Q${x},${y} ${x},${y - r} Z" fill="${color}" stroke="${INK}" stroke-width="6" stroke-linejoin="round"/>`;

/** Sparks that rise from a collected item. */
const pickup = range(5, i => {
  const size = [0.6, 1, 1, 0.8, 0.5][i];
  const sparks = [[-44, 20, 30], [40, 6, 36], [-8, -34, 42]].map(([x, y, r], k) => spark(x, round(y - i * (12 + k * 4)), round(r * size), k === 1 ? '#8df3ff' : '#ffd23f')).join('');
  return at(ring(30 + i * 14, 9, 0.8 - i * 0.16) + sparks, 0, 0, i === 4 ? 0.6 : 1);
});

/** Gold light and coins that fly out of an opened chest. The chest stands at (0, 0). */
const chest = range(6, i => {
  const reach = [60, 130, 170, 180, 180, 180][i];
  const light = rays(7, 30, reach, ['#fff3b0', '#ffd23f'], [-2.7, -0.45], 51);
  const coins = range(6, k => {
    const t = (i + 1) / 6;
    const x = (k - 2.5) * 62 * t;
    const y = -(300 - Math.abs(k - 2.5) * 34) * t + 190 * t * t;
    return `<circle cx="${round(x)}" cy="${round(y)}" r="13" fill="#ffc94d" stroke="${INK}" stroke-width="6"/><circle cx="${round(x - 3)}" cy="${round(y - 3)}" r="5" fill="#fff3b0"/>`;
  }).join('');
  return at(light, 0, 0, [1, 1, 1, 0.7, 0.4, 0.15][i]) + at(coins, 0, 0, i === 5 ? 0.5 : 1);
});

const small = (colors, seed) => explosion(128, 9, colors, seed, colors === FIRE ? SCRAP : ['#9a9da8', colors[1]]);

/** [file, columns, "minX minY width height" of one cell, frames]. Cut left to right, then top to bottom. */
export const EFFECTS = [
  ['ExplosionSmall', 4, '-232 -232 464 464', small(FIRE, 3)],
  ['ExplosionSmall_Glue', 4, '-232 -232 464 464', small(['#f3ffb5', '#cfe64a', '#7fa31c'], 22)],
  ['ExplosionSmall_Magnet', 4, '-232 -232 464 464', small(['#ffffff', '#8df3ff', '#3a78d8'], 23)],
  ['ExplosionSmall_PowerRing', 4, '-232 -232 464 464', small(['#ffffff', '#8df3ff', '#1d8fa8'], 24)],
  ['ExplosionSmall_Turret', 4, '-232 -232 464 464', small(['#fff6d8', '#ffd23f', '#d99a35'], 25)],
  ['ExplosionLarge', 4, '-336 -336 672 672', explosion(192, 12, FIRE, 11)],
  ['GlueArea', 4, '-192 -120 384 128', range(4, glue)],
  ['MagnetPull', 6, '-192 -192 384 384', range(6, magnet)],
  ['AirBlast', 5, '-16 -128 416 256', range(5, air)],
  ['SawSparks', 4, '-192 -192 384 256', range(4, sparks)],
  ['MuzzleFlash', 3, '-8 -72 192 144', range(3, muzzle)],
  ['Hit', 4, '-144 -144 288 288', hit],
  ['TerrainDebris', 5, '-176 -176 352 352', dirt],
  ['Trail', 4, '-64 -72 128 128', trail],
  ['ItemPickup', 5, '-128 -160 256 256', pickup],
  ['ChestOpening', 6, '-208 -224 416 256', chest],
];
