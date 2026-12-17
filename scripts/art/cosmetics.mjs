// The rest of the shop art: hats, gravestones, the Coins icon, hero cards and the icons of the shop items.
import { DRAW } from './heroes.mjs';
import { INK, Layer, line, oval, rivets, turn } from './rig.mjs';
import { dress } from './skins.mjs';

const drawn = draw => {
  const layer = new Layer();
  draw(layer);
  return layer.render();
};
const sparkle = (x, y, r) => {
  const a = r * 0.15;
  return `<path d="M${x},${y - r} Q${x + a},${y - a} ${x + r},${y} Q${x + a},${y + a} ${x},${y + r} Q${x - a},${y + a} ${x - r},${y} Q${x - a},${y - a} ${x},${y - r} Z" fill="#ffffff"/>`;
};

/** Drawn around HatAnchor, one drawing for every hero. */
export const HATS = {
  Goggles: l => {
    l.add('M-50,21 C-58,31 -56,49 -48,57 L-34,51 C-38,39 -36,29 -34,17 Z', '#7a4628');
    l.add('M-50,25 C-53,-9 -30,-25 0,-25 C30,-25 50,-9 49,19 C20,3 -20,5 -50,25 Z', '#96592f', { lx: -8, ly: -7 });
    l.mark(line('M4,-24 C10,-13 11,-5 10,5', '#5c3420'));
    l.add('M-51,23 C-20,1 20,-1 50,17 L49,5 C20,-13 -20,-11 -50,9 Z', '#4a3a36');
    for (const [shape, color, ly] of [
      [oval(4, 3, 18, 17), '#d99a35', -4],
      [oval(4, 3, 12, 11), '#54cfdb', -4],
      [oval(36, 4, 14, 16), '#d99a35', -4],
      [oval(36, 4, 9, 11), '#54cfdb', -4],
    ])
      l.add(shape, color, { lx: -3, ly });
    l.mark(line('M-3,-1 l6,-5 M32,-1 l4,-4', '#ffffff', 3.4));
  },
  Helmet: l => {
    l.add('M-38,-9 C-62,-9 -74,-27 -68,-53 C-58,-39 -46,-33 -28,-33 Z', '#f4e3bb', { lx: -4, ly: -5 });
    l.add('M36,-11 C60,-11 72,-27 68,-53 C58,-39 46,-33 28,-33 Z', '#e3cf9f', { lx: -4, ly: -5 });
    l.mark(line('M-60,-31 l8,-5 M-54,-21 l7,-7 M60,-31 l-8,-5 M54,-21 l-7,-7', '#b99a66'));
    l.add('M-50,15 C-54,-25 -30,-41 0,-41 C30,-41 52,-25 49,13 C20,-3 -20,-3 -50,15 Z', '#8fa3ad', { lx: -9, ly: -7 });
    l.add('M-9,-42 C-2,-46 8,-46 14,-41 L16,1 L-9,1 Z', '#d8483a', { lx: -4, ly: -3 });
    l.add('M-54,19 C-20,-5 20,-5 53,15 L51,27 C20,7 -20,7 -52,31 Z', '#5d6f7a');
    l.mark(rivets([-38, 15], [-14, 5], [16, 4], [38, 12]) + line('M-36,-13 C-32,-23 -24,-29 -18,-31', '#eef7f6', 5));
  },
  Crown: l => {
    const T = turn(-5);
    l.add('M-40,22 L-50,-28 L-25,-6 L-2,-46 L22,-7 L46,-30 L39,20 C14,6 -14,8 -40,22 Z', '#f3b92f', { T, lx: -6, ly: -5 });
    l.add('M-41,27 C-14,10 14,9 40,24 L39,10 C14,-4 -14,-3 -41,12 Z', '#d08a1f', { T });
    l.add(oval(0, 9, 8, 8), '#e0453d', { T, lx: -2, ly: -3 });
    for (const x of [-25, 25]) l.add(oval(x, 12.5, 5.5, 6), '#49b7d8', { T, lx: -2, ly: -2 });
    for (const [x, y] of [
      [-50, -31],
      [-2, -50],
      [46, -33],
    ])
      l.add(oval(x, y, 6.5), '#fff0a8', { T, lx: -2, ly: -2 });
    l.mark(line('M-34,2 L-40,-12', '#fffbe0', 4), T);
  },
};

/** Standing on (0, 0). */
export const GRAVESTONES = {
  Wood: l => {
    const T = turn(9, 0, -110);
    l.add('M-8,0 L-11,-104 L11,-106 L9,0 Z', '#7d4b2b');
    l.add('M-46,-88 L44,-96 L53,-78 L47,-54 L-44,-48 L-52,-66 Z', '#b87a42', { lx: -4, ly: -6 });
    l.mark(line('M-40,-58 C-20,-62 6,-60 24,-62 M18,-87 C28,-89 36,-88 42,-86', '#8d5730'));
    l.mark(line('M-25,-60 l-1,-20 q12,-3 12,5 q0,7 -11,6 l12,8 M-1,-82 l1,20 M14,-63 l-1,-20 q13,-3 13,5 q0,7 -12,6', INK, 5));
    l.mark(rivets([-43, -66, 3], [44, -76, 3]));
    l.add('M-26,-112 C-28,-128 -14,-136 0,-136 C16,-136 28,-128 26,-112 C10,-118 -10,-118 -26,-112 Z', '#86aca5', { T, lx: -4, ly: -4 });
    l.add('M-32,-108 C-10,-118 10,-118 32,-110 L31,-102 C10,-110 -10,-110 -31,-100 Z', '#c4622c', { T });
    l.add('M-32,3 C-24,-18 -8,-16 0,-18 C14,-20 28,-12 34,3 Z', '#a9633a', { lx: -3, ly: -5 });
  },
  Stone: l => {
    l.add('M-44,0 L-42,-74 C-40,-112 -20,-122 2,-122 C28,-122 42,-108 44,-72 L46,0 Z', '#8d97a0', { lx: -9, ly: -6 });
    l.add('M-28,-12 L-27,-72 C-25,-98 -14,-104 2,-104 C20,-104 28,-96 29,-70 L30,-12 Z', '#77828c', { lx: 4, ly: 5 });
    l.mark(
      line('M-19,-82 l11,11 m0,-11 l-11,11 M9,-82 l11,11 m0,-11 l-11,11', INK, 5) +
        line('M-12,-54 Q1,-63 14,-54', INK, 4.5) +
        line('M-12,-36 h26 M-18,-25 h38', '#4c5761', 4.5) +
        line('M44,-92 L28,-84 L34,-72 L20,-62', '#4d5861', 4),
    );
    l.add('M-52,3 C-46,-18 -34,-14 -28,-8 C-20,-24 -8,-18 -4,-8 C6,-18 16,-14 20,-6 C30,-24 42,-14 44,-8 C52,-10 56,-4 56,3 Z', '#6fae3c', { lx: -3, ly: -5 });
    l.add('M-43,-80 C-36,-90 -24,-84 -26,-72 C-24,-62 -32,-58 -33,-66 C-38,-52 -44,-58 -43,-80 Z', '#6fae3c', { lx: -2, ly: -4 });
  },
  Gold: l => {
    l.add('M-50,0 L-46,-20 L46,-20 L50,0 Z', '#8a4b1c');
    l.add('M-34,-20 L-30,-38 L30,-38 L34,-20 Z', '#c9821e');
    l.add('M-9,-36 L-8,-52 L8,-52 L9,-36 Z', '#d08a1f');
    l.add('M-26,-78 C-40,-100 -56,-104 -74,-102 C-66,-84 -50,-70 -28,-66 Z', '#f3b92f');
    l.add('M26,-78 C40,-100 56,-104 74,-102 C66,-84 50,-70 28,-66 Z', '#dca028');
    l.add(oval(0, -80, 36, 33), '#f3b92f', { lx: -8, ly: -7 });
    l.mark(
      `<ellipse cx="-12" cy="-84" rx="8" ry="9" fill="${INK}"/><ellipse cx="14" cy="-84" rx="8" ry="9" fill="${INK}"/><path d="M-18,-66 Q2,-56 22,-67 Q16,-50 1,-51 Q-13,-51 -18,-66 Z" fill="#fff1cf" stroke="${INK}" stroke-width="3.5" stroke-linejoin="round"/>`,
    );
    l.add('M-1,-84 C9,-82 12,-72 4,-70 C-4,-69 -7,-74 -1,-84 Z', '#ffe07a', { lx: -2, ly: -2 });
    l.add('M-24,-104 L-30,-130 L-13,-118 L1,-138 L14,-118 L31,-130 L25,-104 C10,-112 -10,-112 -24,-104 Z', '#ffd85c', { lx: -4, ly: -4 });
    l.mark(sparkle(58, -64, 15) + sparkle(-52, -50, 10) + line('M-27,-88 C-25,-98 -18,-104 -12,-106', '#fffbe0', 5));
    l.mark('<rect x="-20" y="-15" width="40" height="10" rx="2" fill="#f3b92f"/>');
  },
};

const coin = l => {
  l.add(oval(6, 4, 56, 58), '#a9621a', { lx: -4, ly: -4 });
  l.add(oval(0, 0, 56, 58), '#f3b92f', { lx: -7, ly: -6 });
  l.add(oval(0, 0, 42, 44), '#dc9a26', { lx: 5, ly: 6 });
  l.add('M-38,-16 C-28,-22 -18,-20 -12,-12 C-6,-22 8,-22 13,-12 C20,-20 30,-22 39,-16 C36,0 26,8 18,8 C14,24 7,28 0,28 C-7,28 -14,24 -18,8 C-26,8 -35,0 -38,-16 Z', '#ffe07a', { lx: -4, ly: -4 });
  l.mark(
    `<ellipse cx="-7" cy="0" rx="4" ry="5" fill="${INK}"/><ellipse cx="8" cy="0" rx="4" ry="5" fill="${INK}"/>` +
      line('M-6,14 Q1,19 8,13', INK, 3.5) +
      line('M-44,-24 C-38,-38 -26,-46 -12,-49', '#fffbe0', 6),
  );
};
const padlock = l => {
  l.add('M-24,-4 L-24,-22 C-24,-54 24,-54 24,-22 L24,-4 L13,-4 L13,-22 C13,-40 -13,-40 -13,-22 L-13,-4 Z', '#b9c6c2');
  l.add('M-36,-8 L36,-10 L38,40 L-35,42 Z', '#e6b23a', { lx: -6, ly: -6 });
  l.mark(`<path d="M-7,12 A8,8 0 1 1 9,12 L6,30 L-4,30 Z" fill="${INK}"/>` + rivets([-28, 0], [29, -2], [-27, 34], [30, 33]));
};

const figure = (hero, skin) => {
  const { back, body, gear, arm } = DRAW[hero]({}, skin && dress(skin, hero));
  return [back, body, gear, arm].map(layer => layer.render()).join('');
};

/** [file, viewBox, markup], 128 px square. */
export const ICONS = [
  ['Coins', '-64 -64 134 134', drawn(coin)],
  ['SkinRust', '50 -14 176 176', figure('Tinkerer', 'Rust')],
  ['SkinMoss', '48 14 184 184', figure('Digger', 'Moss')],
  ['SkinGold', '62 22 176 176', figure('Bruiser', 'Gold')],
  ...Object.entries({ Goggles: '-66 -53 138 138', Helmet: '-80 -92 160 160', Crown: '-66 -78 132 132' }).map(([name, box]) => [`Hat${name}`, box, drawn(HATS[name])]),
  ...Object.entries(GRAVESTONES).map(([name, draw]) => [`Grave${name}`, '-80 -149 160 160', drawn(draw)]),
];

const PLATE = 'M20,10 L236,6 L250,22 L247,300 L232,314 L22,312 L7,296 L9,24 Z';
const CARD_COLORS = { Bruiser: ['#f0a23c', '#c9602a'], Tinkerer: ['#6fd0c4', '#2d8a96'], Sneak: ['#b79ae0', '#6a4ba0'], Digger: ['#f5cf57', '#bd7d24'] };
const rays = color =>
  Array.from({ length: 8 }, (_, i) => {
    const edge = angle => `${128 + Math.cos(angle) * 300},${176 + Math.sin(angle) * 300}`,
      start = (i * Math.PI) / 4 + 0.2;
    return `<path d="M128,176 L${edge(start)} L${edge(start + 0.39)} Z" fill="${color}"/>`;
  }).join('');

/** 256 x 320. A locked card shows only the silhouette. */
export function card(hero, locked) {
  const [light, dark] = locked ? ['#7c7688', '#4b4557'] : CARD_COLORS[hero];
  const goblin = `<g ${locked ? 'filter="url(#silhouette)" ' : ''}transform="translate(128 296) scale(1.04) translate(-124 -249)">${figure(hero)}</g>`;
  return [
    `<clipPath id="plate"><path d="${PLATE}"/></clipPath>`,
    '<filter id="silhouette" x="-50%" y="-50%" width="200%" height="200%" color-interpolation-filters="sRGB"><feColorMatrix values="0 0 0 0 .17 0 0 0 0 .13 0 0 0 0 .21 0 0 0 1 0"/></filter>',
    `<path d="${PLATE}" fill="${INK}" stroke="${INK}" stroke-width="8" stroke-linejoin="round"/>`,
    `<g clip-path="url(#plate)"><rect width="256" height="320" fill="${dark}"/>${rays(light)}<ellipse cx="128" cy="296" rx="92" ry="13" fill="#2a1830" opacity=".35"/>${goblin}</g>`,
    `<path d="${PLATE}" fill="none" stroke="${locked ? '#9aa5a5' : '#86aca5'}" stroke-width="11" stroke-linejoin="round"/>`,
    `<path d="${PLATE}" fill="none" stroke="${INK}" stroke-width="3" transform="translate(128 160) scale(.945 .955) translate(-128 -160)"/>`,
    rivets([20, 22, 4], [236, 20, 4], [234, 298, 4], [21, 298, 4]),
    locked ? `<g transform="translate(128 182)">${drawn(padlock)}</g>` : '',
  ].join('');
}
export const hat = name => drawn(HATS[name]);
export const gravestone = name => drawn(GRAVESTONES[name]);
