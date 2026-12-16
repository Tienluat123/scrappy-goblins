// The three shop skins. A skin recolours a hero and replaces named parts: head, ears, hands, boots, headgear and what the hero carries.
import { INK, chain, line, mix, move, oval, rivets, scale, turn } from './rig.mjs';

const RUST = '#c4622c',
  STEEL = '#7fa9a6',
  STEEL_LIGHT = '#b5d5ca',
  STEEL_DARK = '#47656b',
  GOLD = '#f3b92f',
  GOLD_DARK = '#c9821e',
  GOLD_LIGHT = '#ffe07a',
  TURQUOISE = '#2f9c95',
  BLUE = '#2f6fa8',
  MOSS = '#6fae3c',
  VINE = '#4f8a2c',
  ROCK = '#9a9d98',
  ROCK_DARK = '#6d707a',
  SPOT = '#fff6e4';

const rgb = hex => [1, 3, 5].map(i => Number.parseInt(hex.slice(i, i + 2), 16));
const brightness = hex => {
  const [r, g, b] = rgb(hex);
  return (r * 0.3 + g * 0.59 + b * 0.11) / 255;
};
/** Maps a colour to a material by its brightness. */
const ramp = stops => color => {
  const t = Math.max(0, Math.min(0.999, (brightness(color) - 0.16) / 0.6)) * (stops.length - 1),
    i = Math.floor(t);
  return mix(stops[i], stops[i + 1], t - i);
};
const isGreen = hex => {
  const [r, g, b] = rgb(hex);
  return g > r * 1.04 && g > b * 1.12;
};
const steel = ramp(['#24393f', '#3c636b', '#5f9092', '#8fbdb6', '#bfdcd0']),
  stone = ramp(['#3d3f4a', '#676b76', '#8d918d', '#b4b8ab', '#d3d5c5']),
  gold = ramp(['#7d4312', '#c07a1a', '#efb02e', '#ffd85c', '#fff0a0']),
  linen = ramp(['#8a4b1c', '#c9821e', '#eec45a', '#f2e2bd', '#fff6e0']);

/** Eyes, teeth, ink and lenses look the same on every skin. */
const FIXED = new Set([INK, '#ffe27a', '#ffe86a', '#fff1cf', '#ffffff', '#5e1f30', '#6b2233', '#2c2138', '#54cfdb']);
const STAYS_RUSTY = new Set([RUST, '#e0682c', '#c9622e', '#e6b23a', '#8a5733', '#5c3a2a', '#4a3534']);

/** Where the new parts go. head: centre and size of the skull; ears: turning points; torso: centre and size; eyes: from the head centre; pack: the item on the back, with the top of it. */
const BODY = {
  Bruiser: {
    head: [161, 107, 1, 1],
    ears: [
      [124, 104],
      [199, 99],
    ],
    torso: [130, 170, 1],
    eyes: [
      [-2, -5, 9],
      [32, -8, 8],
    ],
    pack: { at: [44, 146], size: 1, top: [34, -128] },
  },
  Tinkerer: {
    head: [150, 94, 0.9, 1.08],
    ears: [
      [114, 100],
      [188, 98],
    ],
    torso: [134, 172, 0.58],
    eyes: [
      [-11, -8, 10],
      [27, -9, 9],
    ],
    pack: { at: [70, 140], size: 0.55, top: [-4, -48] },
  },
  Sneak: {
    head: [160, 120, 0.72, 0.66],
    ears: [
      [108, 116],
      [198, 108],
    ],
    torso: [112, 172, 0.8],
    eyes: [
      [-14, -10, 10],
      [32, -12, 9],
    ],
  },
  Digger: {
    head: [149, 115, 1.1, 1],
    ears: [
      [106, 114],
      [194, 110],
    ],
    torso: [131, 186, 0.8],
    eyes: [
      [-9, -9, 9],
      [26, -10, 8],
    ],
    pack: { at: [62, 176], size: 0.75, top: [4, -64] },
  },
};

const GLOW = {
  shut: (x, y, q, color) => line(`M${x - q},${y} h${2 * q}`, color, 4),
  hurt: (x, y, q, color) => line(`M${x - q},${y - q * 0.7} L${x + q * 0.6},${y} L${x - q},${y + q * 0.7}`, color, 4),
  dead: (x, y, q, color) => line(`M${x - q * 0.7},${y - q * 0.7} l${q * 1.4},${q * 1.4} m0,${-q * 1.4} l${-q * 1.4},${q * 1.4}`, color, 4),
  open: (x, y, q, color) =>
    `<circle cx="${x}" cy="${y}" r="${q * 1.25}" fill="${color}" opacity=".3"/><circle cx="${x}" cy="${y}" r="${q * 0.8}" fill="${color}"/><circle cx="${x + 1}" cy="${y - 1}" r="${q * 0.35}" fill="#ffffff"/>`,
};
const glow = (x, color) => x.body.eyes.map(([cx, cy, q]) => (GLOW[x.pose.eyes] ?? GLOW.open)(cx, cy, q, color)).join('');

const spots = (...ovals) => ovals.map(([x, y, rx, ry = rx]) => `<ellipse cx="${x}" cy="${y}" rx="${rx}" ry="${ry}" fill="${SPOT}"/>`).join('');
const mushroom = (layer, T, size, cap = 'TEAM') => {
  const M = chain(T, scale(size, size));
  layer.add('M-8,2 L-6,-26 L8,-26 L10,2 Z', '#f3e6c4', { T: M, lx: -2, ly: -2 });
  layer.add('M-30,-22 C-30,-48 -14,-58 1,-58 C18,-58 32,-46 31,-22 C14,-30 -14,-30 -30,-22 Z', cap, { T: M, lx: -5, ly: -5 });
  layer.mark(spots([-11, -40, 5], [9, -46, 4], [18, -34, 3.4]), M);
};
const leaf = (layer, [x, y, deg], size, color = MOSS, options = {}) =>
  layer.add('M0,0 C4,-14 18,-20 30,-16 C28,-2 16,8 0,0 Z', color, { ...options, T: chain(options.T, move(x, y), turn(deg), scale(size, size)), lx: -2, ly: -4 });

const cog = Array.from({ length: 8 }, (_, i) => {
  const at = (offset, radius) => `${(Math.cos((i * Math.PI) / 4 + offset) * radius).toFixed(1)},${(Math.sin((i * Math.PI) / 4 + offset) * radius).toFixed(1)}`;
  return `${at(-0.25, 22)} L${at(-0.17, 31)} L${at(0.17, 31)} L${at(0.25, 22)}`;
}).join(' L');

// Each entry draws with x: pose, hero, body (above), layers back, skin and gear, and the frames head (the head joint), face (centred on the skull) and torso.

const rust = {
  id: 'skin-rust',
  color: c => (STAYS_RUSTY.has(c) ? c : steel(c)),
  keepsPatches: true,
  hidesNose: x => x.hero !== 'Tinkerer',
  ears(x) {
    for (const [i, side] of [
      [0, -1],
      [1, 1],
    ]) {
      const size = i ? 0.85 : 1,
        T = chain(x.head, move(...x.body.ears[i]), turn(x.pose.ear * side * -0.8), scale(size, size));
      x.skin.add(`M0,-5 L${side * 34},-36 L${side * 39},-31 L${side * 4},6 Z`, STEEL_DARK, { T, lx: -1, ly: -2 });
      x.skin.add(oval(side * 38, -36, 9), '#ff6b4a', { T, lx: -3, ly: -3 });
      x.skin.add(oval(0, 0, 15, 16), RUST, { T, lx: -3, ly: -4 });
      x.skin.mark(`<circle r="5" fill="${INK}"/>`, T);
    }
  },
  skull(x) {
    x.skin.add('M-46,-22 C-45,-36 -36,-41 -22,-42 L28,-43 C42,-42 48,-34 48,-22 L47,24 C46,38 38,42 24,42 L-22,42 C-38,42 -46,35 -47,22 Z', STEEL, { T: x.face, lx: -7, ly: -7 });
  },
  face(x) {
    const T = x.face,
      J = chain(T, move(0, x.pose.jaw * 0.7));
    x.skin.add('M-25,-24 C-25,-28 -22,-30 -18,-30 L46,-32 L50,-28 L51,6 L-20,9 C-24,9 -26,6 -26,2 Z', '#223a42', { T, lx: 3, ly: 4 });
    x.skin.mark(glow(x, '#7df3ff'), T);
    if (x.hero !== 'Digger') {
      x.skin.add('M-22,16 L50,12 L47,38 C44,46 36,48 22,48 L-10,48 C-20,48 -23,42 -23,34 Z', STEEL_LIGHT, { T: J, lx: -4, ly: -5 });
      x.skin.mark(line('M-8,24 v15 M4,23 v16 M16,23 v16 M28,22 v16 M39,21 v14', INK, 4), J);
    }
    if (x.hero === 'Bruiser') x.skin.mark(`<path d="M-18,20 L-12,-2 L-3,20 Z M31,18 L41,-4 L46,17 Z" fill="#fff1cf" stroke="${INK}" stroke-width="3" stroke-linejoin="round"/>`, J);
    x.skin.mark(rivets([-38, -30, 3], [-39, 30, 3]), T);
    x.skin.add('M-44,0 C-36,-6 -30,2 -32,10 C-28,18 -36,24 -44,18 Z', RUST, { T, seam: false, outlined: false, lx: -2, ly: -2 });
  },
  gear(x) {
    const T = x.face,
      add = (d, color, options) => x.gear.add(d, color, { T, ...options });
    if (x.hero === 'Bruiser') {
      add('M-30,-58 L-30,-90 L-8,-90 L-9,-58 Z', STEEL_DARK);
      add('M-36,-98 L-3,-98 L-4,-86 L-35,-86 Z', RUST);
    }
    if (x.hero === 'Digger') {
      add('M-16,-58 C-16,-86 18,-86 18,-58 Z', '#ff8a3c');
      x.gear.mark(line('M-8,-66 Q-6,-76 2,-77', '#ffe9b8', 4), T);
    }
    if (x.hero === 'Tinkerer') {
      add('M-5,-56 L-4,-80 L5,-80 L6,-56 Z', STEEL_DARK);
      for (const [y, r] of [
        [-61, 19],
        [-69, 14],
        [-77, 9],
      ])
        add(oval(0, y, r, 5.5), '#e0682c', { lx: -2, ly: -2 });
      add(oval(0, -86, 8), '#7df3ff', { lx: -3, ly: -3 });
    }
    add('M-48,-30 C-46,-50 -34,-60 -14,-61 L20,-62 C38,-60 48,-50 49,-32 Z', STEEL, { lx: -7, ly: -6 });
    add('M-52,-24 L-51,-38 L52,-41 L54,-27 Z', 'TEAM');
    x.gear.mark(rivets([-42, -31, 3], [-14, -32, 3], [16, -33, 3], [43, -34, 3]), T);
  },
  hood(x) {
    const T = x.head;
    x.skin.add('M94,66 L72,42 L80,36 L104,56 Z', STEEL_DARK, { T });
    x.skin.add(oval(70, 36, 12), '#e6b23a', { T, lx: -3, ly: -3 });
    x.skin.add('M94,128 L92,78 C94,58 110,48 132,48 L166,50 C192,54 206,74 206,104 L204,136 C200,152 186,160 164,160 L120,158 C102,154 94,144 94,128 Z', STEEL, { T, lx: -8, ly: -7 });
    x.skin.mark(line('M120,50 C112,84 112,124 122,157', STEEL_DARK, 4) + rivets([104, 82], [102, 112], [106, 140], [134, 58], [160, 60]), T);
    x.skin.add('M98,118 C106,112 114,120 110,130 C112,140 100,142 96,134 Z', RUST, { T, seam: false, outlined: false });
  },
  front(x) {
    const G = chain(x.torso, move(x.hero === 'Sneak' ? 38 : 16, x.hero === 'Bruiser' ? 22 : 2));
    x.skin.mark(line('M-44,-20 C-20,-28 20,-28 46,-18 M-42,26 C-20,34 22,34 44,24', STEEL_DARK, 4) + rivets([-38, -10], [-38, 16], [42, -8], [42, 14]), x.torso);
    x.skin.add(oval(0, 0, 20), '#e6b23a', { T: G, lx: -3, ly: -4 });
    x.skin.mark('<circle r="13" fill="#f6f1de"/>' + line('M-8,4 A9,9 0 0 1 3,-8', MOSS, 4) + line('M3,-8 A9,9 0 0 1 8,4', '#d8483a', 4) + line('M0,2 L6,-6', INK, 3), G);
  },
  limb(layer, limb, kind, options) {
    for (const t of kind === 'leg' ? [0.45] : [0.3, 0.5, 0.7]) layer.add(limb.band(t, t + 0.07, 1.5), STEEL_DARK, { ...options, lx: -1, ly: -2 });
  },
  hand(layer, options) {
    layer.add('M6,-22 C26,-34 44,-20 40,0 L28,0 C30,-10 22,-14 10,-8 Z', STEEL, { ...options, lx: -3, ly: -4 });
    layer.add('M6,20 C22,34 42,24 41,6 L29,6 C28,14 20,14 10,8 Z', STEEL, { ...options, lx: -3, ly: -4 });
    layer.add(oval(-2, 0, 21), RUST, { ...options, lx: -4, ly: -5 });
    layer.mark(`<circle cx="-2" r="6" fill="${INK}"/>`, options.T);
  },
  boot: (a, b) => [`M${-a - 2},0 L${-a - 2},-12 L${-a + 4},-21 L${b - 12},-21 L${b + 2},-9 L${b + 2},0 Z`, STEEL_DARK],
  pack(x, T) {
    if (x.hero === 'Tinkerer') return;
    x.back.add(`M${cog} Z`, RUST, { T, outlined: false, lx: -3, ly: -4 });
    x.back.mark(`<circle r="9" fill="${INK}"/>`, T);
  },
};

const moss = {
  id: 'skin-moss',
  color: c => stone(c),
  hidesBeard: true,
  hidesNose: () => true,
  ears(x) {
    const N = chain(x.head, move(...x.body.ears[0]), turn(-x.pose.ear)),
      F = chain(x.head, move(...x.body.ears[1]), turn(x.pose.ear));
    x.skin.add('M10,-14 L-18,-30 L-54,-30 L-46,-14 L-60,-6 L-36,10 L8,16 Z', ROCK, { T: N, lx: -5, ly: -6 });
    x.skin.mark(line('M-36,-28 L-30,-14 L-38,-6', ROCK_DARK, 3), N);
    x.skin.add('M-54,-31 C-40,-38 -24,-34 -16,-26 C-18,-18 -24,-20 -26,-12 C-32,-12 -32,-20 -38,-18 C-44,-12 -54,-20 -54,-31 Z', MOSS, { T: N, lx: -2, ly: -4 });
    x.skin.add('M-8,-14 L14,-32 L40,-30 L34,-14 L44,-6 L22,10 L-6,12 Z', mix(ROCK, '#3b2348', 0.18), { T: F, lx: -4, ly: -5 });
  },
  skull(x) {
    x.skin.add('M-46,-8 L-38,-34 L-12,-44 L24,-43 L44,-26 L49,6 L40,32 L14,43 L-20,41 L-42,24 Z', ROCK, { T: x.face, lx: -8, ly: -8 });
  },
  face(x) {
    const T = x.face,
      J = chain(T, move(0, x.pose.jaw * 0.6)),
      nose = x.hero === 'Tinkerer' ? 'M14,-4 L28,-6 L68,18 L54,26 L16,18 Z' : 'M4,-2 L22,-6 L34,6 L28,22 L8,22 L-2,10 Z';
    if (x.hero === 'Sneak') {
      x.skin.mark(glow(x, '#c4f56b'), T);
      return;
    }
    x.skin.add('M-27,-12 L46,-18 L48,4 L-22,9 Z', '#3a3c48', { T, lx: 3, ly: 4 });
    x.skin.mark(glow(x, '#c4f56b'), T);
    x.skin.add('M-34,-32 L50,-38 L53,-18 L26,-19 L14,-12 L2,-17 L-30,-12 Z', ROCK_DARK, { T, lx: -3, ly: -5 });
    x.skin.add(nose, '#b4b8ab', { T, lx: -4, ly: -5 });
    x.skin.mark(line('M-40,-6 L-30,4 L-36,14 L-28,22', ROCK_DARK, 3), T);
    x.skin.add('M-38,16 C-28,28 -14,26 -2,24 L4,29 L12,23 L20,28 L28,22 C38,22 46,16 50,8 C54,30 46,42 42,56 C37,48 33,50 28,66 C22,52 15,54 9,72 C2,54 -5,54 -11,64 C-16,50 -38,46 -38,16 Z', MOSS, {
      T: J,
      lx: -5,
      ly: -6,
    });
    x.skin.mark(line('M-16,36 q3,8 1,14 M8,38 q3,8 2,16 M28,34 q2,6 0,14', VINE, 3), J);
  },
  gear(x) {
    const T = x.face,
      add = (d, color, options) => x.gear.add(d, color, { T, ...options });
    if (x.hero === 'Bruiser') {
      mushroom(x.gear, chain(T, move(-20, -42), turn(-16)), 1.05);
      mushroom(x.gear, chain(T, move(24, -44), turn(10)), 0.8);
      add('M-50,-18 C-54,-44 -26,-56 2,-55 C32,-55 52,-42 50,-24 C42,-30 40,-18 32,-26 C24,-36 18,-22 8,-30 C-2,-36 -6,-20 -16,-28 C-24,-32 -26,-12 -36,-20 C-42,-22 -44,-8 -50,-18 Z', MOSS, {
        lx: -5,
        ly: -6,
      });
    }
    if (x.hero === 'Tinkerer') {
      const tree = chain(T, scale(0.92, 0.68, 0, -38)); // low enough to stay in the cell when he falls over
      add('M-10,-38 L-22,-66 L-42,-76 L-40,-82 L-20,-74 L-18,-96 L-10,-96 L-8,-70 L2,-38 Z', '#7a5636', { T: tree, lx: -2, ly: -2 });
      add('M0,-38 L10,-74 L2,-96 L10,-98 L18,-80 L36,-92 L40,-86 L22,-68 L16,-38 Z', '#7a5636', { T: tree, lx: -2, ly: -2 });
      for (const spot of [
        [-42, -80, -150],
        [-15, -96, -70],
        [6, -98, -100],
        [38, -90, -10],
        [-28, -74, -60],
        [24, -70, 10],
      ])
        leaf(x.gear, spot, 0.95, spot[0] > 0 ? '#8cc24a' : MOSS, { T: tree });
      add('M-46,-22 C-44,-44 -22,-50 2,-49 C28,-50 46,-40 48,-24 C38,-30 34,-18 24,-26 C14,-34 8,-20 -4,-27 C-14,-32 -20,-18 -28,-24 C-36,-28 -40,-12 -46,-22 Z', 'TEAM', { lx: -4, ly: -5 });
    }
    if (x.hero === 'Digger') {
      add('M-46,-26 C-20,-14 28,-16 50,-30 L44,-40 L-40,-38 Z', '#f3e6c4', { lx: -3, ly: -4 });
      add('M-66,-24 C-66,-66 -32,-84 2,-84 C40,-84 68,-64 66,-28 C34,-42 -32,-42 -66,-24 Z', 'TEAM', { lx: -9, ly: -7 });
      x.gear.mark(spots([-28, -56, 11, 9], [8, -68, 10, 7], [40, -52, 9, 8], [4, -47, 6, 4]), T);
    }
  },
  hood(x) {
    const T = x.head;
    x.skin.add('M98,96 L104,146 L128,160 L180,158 L204,138 L206,92 Z', ROCK, { T });
    x.skin.add('M104,92 C130,104 180,104 212,90 L206,76 L108,78 Z', '#f3e6c4', { T });
    x.skin.add('M66,98 C62,46 100,22 146,22 C194,22 232,48 226,94 C186,76 110,78 66,98 Z', 'TEAM', { T, lx: -10, ly: -8 });
    x.skin.mark(spots([104, 64, 13, 10], [146, 42, 13, 8], [190, 60, 11, 9], [146, 68, 7, 5]), T);
  },
  front(x) {
    const T = x.torso;
    x.skin.mark(line('M-46,-14 L-20,-8 L-8,-24 L18,-18 L44,-28 M-20,-8 L-14,18 L-40,26 M-14,18 L20,24 L24,44 M18,-18 L26,4 L46,8', ROCK_DARK, 4), T);
    x.skin.add('M-52,-30 C-34,-22 -10,-6 4,10 C18,24 34,34 48,36 L46,44 C28,42 12,32 -2,18 C-18,2 -38,-14 -54,-22 Z', VINE, { T, lx: -1, ly: -3 });
    for (const spot of [
      [-28, -16, -60],
      [-4, 4, 60],
      [14, 20, -50],
      [34, 34, 50],
    ])
      leaf(x.skin, spot, 0.8, MOSS, { T });
  },
  limb(layer, limb, kind, options) {
    for (const t of kind === 'leg' ? [0.5] : [0.36, 0.66]) layer.add(limb.band(t, t + 0.035, 1.5), '#3d3f4a', { ...options, flat: true });
    if (kind !== 'leg') layer.add(limb.band(0.48, 0.56, 2.5), MOSS, { ...options, lx: -2, ly: -2 });
  },
  hand(layer, options) {
    layer.add('M-30,-4 L-24,-22 L-4,-30 L20,-25 L32,-6 L29,14 L10,28 L-16,25 L-29,12 Z', ROCK, { ...options, lx: -5, ly: -6 });
    layer.mark(line('M-8,4 l2,18 M8,4 l0,20', ROCK_DARK, 4.5), options.T);
    layer.add('M-26,-18 C-14,-32 6,-32 14,-26 C10,-18 4,-22 0,-14 C-8,-12 -8,-20 -14,-12 C-20,-8 -28,-10 -26,-18 Z', MOSS, { ...options, lx: -2, ly: -3 });
  },
  boot: (a, b) => [`M${-a - 3},0 L${-a},-14 L${-a + 12},-22 L${b - 14},-20 L${b},-10 L${b + 3},0 Z`, ROCK_DARK],
  pack(x, T) {
    const size = 0.8 / x.body.pack.size,
      M = chain(T, move(...x.body.pack.top), scale(size, size));
    x.back.add('M-44,18 C-46,-6 -18,-16 6,-16 C30,-16 50,-6 48,14 C42,8 40,30 32,24 C26,12 18,34 8,26 C0,12 -6,44 -16,34 C-22,18 -32,40 -36,28 C-38,20 -42,26 -44,18 Z', MOSS, {
      T: M,
      outlined: false,
      lx: -4,
      ly: -5,
    });
    mushroom(x.back, chain(M, move(12, -2), turn(4)), 0.64, '#e0533d');
    if (x.hero === 'Tinkerer') return;
    x.back.mark(line('M-28,20 C-14,0 -24,-22 -8,-40', VINE, 5), T);
    for (const spot of [
      [-24, 12, -40],
      [-18, -14, 150],
      [-12, -34, -30],
    ])
      leaf(x.back, spot, 0.7, MOSS, { T, outlined: false });
  },
};

const COLLAR = { Bruiser: [14, 26, 1], Tinkerer: [4, 4, 1.1], Sneak: [4, 0, 1.1], Digger: [4, 18, 1.1] };
const gilded = {
  id: 'skin-gold',
  color(c, onBack) {
    if (isGreen(c) || c === '#c9622e') return c;
    return onBack ? gold(c) : linen(c);
  },
  earring(x) {
    const T = chain(x.head, move(...x.body.ears[0]), turn(-x.pose.ear));
    x.skin.mark(`<circle cx="-38" cy="6" r="10" fill="none" stroke="${INK}" stroke-width="9"/><circle cx="-38" cy="6" r="10" fill="none" stroke="${GOLD}" stroke-width="4.5"/>`, T);
  },
  face(x) {
    if (x.pose.eyes === 'dead') return;
    const [[ex, ey, eq], [fx, fy]] = x.body.eyes,
      q = eq * 1.35;
    x.skin.mark(
      line(
        `M${ex - q * 2.1},${ey + 3} L${ex - q},${ey} Q${ex},${ey - q * 1.2} ${ex + q},${ey + 1} M${ex - q * 0.6},${ey + q * 0.8} l-4,12 M${fx - q * 0.9},${fy} Q${fx},${fy - q * 1.2} ${fx + q},${fy - 1}`,
        INK,
        5,
      ),
      x.face,
    );
  },
  falseBeard(x) {
    const T = chain(x.face, move(0, x.pose.jaw)),
      at = x.hero === 'Tinkerer' ? 2 : 8;
    if (x.hero === 'Digger') {
      x.skin.add('M4,40 L24,40 L22,50 L6,50 Z', GOLD, { T, lx: -2, ly: -2 });
      return;
    }
    x.skin.add(`M${at},42 L${at + 22},40 L${at + 20},74 C${at + 18},84 ${at + 6},84 ${at + 3},75 Z`, GOLD, { T, lx: -3, ly: -4 });
    x.skin.mark(line(`M${at + 2},52 l19,-3 M${at + 3},62 l17,-3 M${at + 4},72 l15,-3`, BLUE, 4), T);
  },
  gear(x) {
    const T = x.face,
      add = (d, color, options) => x.gear.add(d, color, { T, ...options });
    add('M-52,4 C-60,-34 -36,-60 2,-60 C38,-60 56,-40 52,-18 C30,-32 -8,-32 -27,-12 C-33,10 -32,38 -20,66 L-62,72 C-70,48 -62,24 -52,4 Z', GOLD, { lx: -7, ly: -6 });
    for (const stripe of [
      'M-36,-46 L-26,-53 C-30,-42 -33,-32 -32,-18 L-42,-12 C-42,-26 -40,-36 -36,-46 Z',
      'M-8,-59 L6,-60 C2,-50 0,-42 0,-30 L-14,-25 C-14,-38 -12,-48 -8,-59 Z',
      'M26,-56 L37,-50 C32,-44 29,-38 28,-28 L15,-30 C16,-40 20,-48 26,-56 Z',
      'M-55,14 L-31,6 L-31,17 L-60,26 Z',
      'M-63,38 L-30,29 L-28,40 L-65,50 Z',
      'M-65,60 L-24,52 L-20,64 L-63,71 Z',
    ])
      add(stripe, 'TEAM', { seam: false, outlined: false, lx: -2, ly: -3 });
    add('M-33,-4 C-20,-28 28,-32 54,-14 L54,-25 C28,-43 -20,-40 -40,-15 Z', GOLD_LIGHT, { lx: -3, ly: -3 });
    add('M18,-34 C14,-50 18,-62 28,-64 C40,-64 42,-52 34,-48 C30,-44 32,-38 33,-33 Z', TURQUOISE, { lx: -3, ly: -3 });
    x.gear.mark('<circle cx="30" cy="-56" r="2.6" fill="#ffffff"/>', T);
  },
  hood(x) {
    const T = x.head;
    x.skin.add('M92,116 C82,74 106,48 142,48 C184,48 210,74 207,112 C210,134 212,150 218,166 L190,172 C176,160 140,160 122,172 L76,178 C76,154 86,136 92,116 Z', GOLD, { T, lx: -8, ly: -7 });
    for (const stripe of [
      'M106,66 L120,55 C114,72 112,88 114,104 L96,108 C96,92 98,78 106,66 Z',
      'M136,48 L154,49 C150,60 148,72 148,84 L132,88 C130,74 132,60 136,48 Z',
      'M176,56 L190,66 C184,74 180,82 178,92 L164,86 C166,74 170,64 176,56 Z',
      'M90,124 L116,120 L118,134 L84,140 Z',
      'M80,154 L120,148 L121,162 L77,170 Z',
    ])
      x.skin.add(stripe, 'TEAM', { T, seam: false, outlined: false, lx: -2, ly: -3 });
    x.skin.add('M112,108 C126,78 180,72 206,94 L204,80 C176,60 124,66 104,98 Z', GOLD_LIGHT, { T });
    x.skin.add('M150,76 C144,58 148,42 160,40 C174,40 176,54 167,58 C162,62 164,70 166,76 Z', TURQUOISE, { T, lx: -3, ly: -3 });
    x.skin.mark('<circle cx="163" cy="49" r="2.8" fill="#ffffff"/>', T);
  },
  front(x) {
    const [dx, dy, size] = COLLAR[x.hero],
      T = chain(x.torso, move(dx, dy), scale(size, size));
    for (const [r, color] of [
      [60, GOLD],
      [52, TURQUOISE],
      [43, '#d8483a'],
      [35, BLUE],
      [26, GOLD],
    ])
      x.skin.add(`M${-r},-46 C${-r * 0.95},${r * 0.62 - 38} ${r * 0.95},${r * 0.62 - 38} ${r},-50 Z`, color, { T, lx: -2, ly: -4 });
  },
  limb(layer, limb, kind, options) {
    if (kind === 'leg') return;
    layer.add(limb.band(0.62, 0.84, 2.5), GOLD, { ...options, lx: -3, ly: -4 });
    layer.add(limb.band(0.71, 0.76, 3), TURQUOISE, { ...options, lx: -1, ly: -2 });
  },
  boot: () => [null, GOLD],
  pack(x, T) {
    if (x.hero === 'Tinkerer') return;
    x.back.mark(line('M-32,-6 Q-4,-34 28,-8 M-30,4 Q-2,-20 26,2 Q0,20 -30,4 M-8,16 L-10,34 M6,14 C10,28 22,34 28,26', BLUE, 6) + `<circle cx="-2" cy="1" r="8.5" fill="${BLUE}"/>`, T);
  },
};

/** File name → skin. */
export const SKINS = { Rust: rust, Moss: moss, Gold: gilded };

/** What a skin does when a hero draws a named part. True means the hero's own drawing is dropped. */
const REPLACE = {
  ear(x, skin) {
    skin.ears?.(x);
    return Boolean(skin.ears);
  },
  earInner: (x, skin) => Boolean(skin.ears),
  earFar(x, skin) {
    skin.earring?.(x);
    return Boolean(skin.ears);
  },
  hood(x, skin) {
    skin.hood(x);
    return true;
  },
  skull(x, skin) {
    skin.skull?.(x);
    return Boolean(skin.skull);
  },
  face: (x, skin) => Boolean(skin.skull),
  beard: (x, skin) => Boolean(skin.hidesBeard),
  nose(x, skin, layer, d, color, options) {
    skin.face(x);
    if (skin.hidesNose?.(x)) return true;
    if (!skin.falseBeard) return false;
    layer.add(d, color, options);
    skin.falseBeard(x);
    return true;
  },
  mask(x, skin, layer, d, color, options) {
    layer.add(d, color, options);
    if (skin.skull) skin.face(x);
    return true;
  },
  front(x, skin, layer, d, color, options) {
    if (x.hero !== 'Bruiser') layer.add(d, color, { T: options.T });
    skin.front(x);
    return true;
  },
  patch: (x, skin) => !skin.keepsPatches,
  patchFront(x, skin) {
    skin.front(x);
    return true;
  },
  hand(x, skin, layer, d, color, { T, outlineOn }) {
    skin.hand?.(layer, { T, outlineOn });
    return Boolean(skin.hand);
  },
  boot(x, skin, layer, d, color, options) {
    const [shape, tone] = skin.boot(...options.sole);
    layer.add(shape ?? d, tone, options);
    return true;
  },
  pack(x, skin, layer, d, color, { T }) {
    x.packAt = T;
    return false;
  },
};

/** One skin on one frame of one hero. The rig tells it the joints, the layers ask it about every part. */
class Look {
  skinning = true;
  packAt = null;

  constructor(design, hero) {
    this.design = design;
    this.hero = hero;
    this.body = BODY[hero];
  }

  wear(pose, layers, U, H) {
    const [hx, hy, hw, hh] = this.body.head,
      [tx, ty, size] = this.body.torso;
    this.pose = pose;
    this.back = layers.back;
    this.skin = layers.body;
    this.gear = layers.gear;
    this.head = H;
    this.face = chain(H, move(hx, hy), scale(hw, hh));
    this.torso = chain(U, move(tx, ty), scale(size, size));
  }

  /** Runs the skin's own drawing, which is neither recoloured nor replaced. */
  draw(work) {
    this.skinning = false;
    const result = work();
    this.skinning = true;
    return result;
  }

  color(color, layer) {
    if (!this.skinning || color === 'TEAM' || FIXED.has(color)) return color;
    return this.design.color(color, layer === this.back);
  }

  markup(markup, layer) {
    return markup.replaceAll(/#[0-9a-f]{6}/g, color => this.color(color, layer));
  }

  replaces(layer, part, d, color, options) {
    if (!this.skinning) return false;
    if (layer === this.gear) return true;
    if (!part) return false;
    const shade = this.color(color, layer);
    return this.draw(() => REPLACE[part](this, this.design, layer, d, part === 'front' ? shade : color, options));
  }

  replacesMark(layer, part) {
    if (!this.skinning) return false;
    if (layer === this.gear) return true;
    return Boolean({ face: this.design.skull, beard: this.design.hidesBeard, patch: !this.design.keepsPatches, hand: this.design.hand }[part]);
  }

  limb(layer, limb, kind, options) {
    this.draw(() => this.design.limb(layer, limb, kind, options));
  }

  finish() {
    this.draw(() => {
      if (this.hero !== 'Sneak') this.design.gear(this);
      if (this.packAt) this.design.pack(this, chain(this.packAt, move(...this.body.pack.at), scale(this.body.pack.size, this.body.pack.size)));
    });
  }
}

export const dress = (skin, hero) => new Look(SKINS[skin], hero);
