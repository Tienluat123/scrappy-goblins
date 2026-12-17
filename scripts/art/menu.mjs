// The logo, the button and panel plates, and the heroes of the main menu. The letters are strokes, so no font is needed.
import { readFileSync } from 'node:fs';
import { DRAW } from './heroes.mjs';
import { INK, rivets } from './rig.mjs';

const LETTERS = {
  S: 'M34,10 C24,0 4,2 4,17 C4,34 34,28 34,48 C34,64 10,64 2,54',
  C: 'M34,12 C22,-2 2,6 2,32 C2,60 24,64 35,50',
  R: 'M4,62 L4,4 L20,4 C40,4 40,32 20,33 L4,33 M20,33 L36,62',
  A: 'M2,62 L19,3 L36,62 M9,42 L29,42',
  P: 'M4,62 L4,4 L20,4 C42,4 42,36 20,37 L4,37',
  Y: 'M2,4 L19,32 L36,4 M19,32 L19,62',
  G: 'M35,14 C24,-2 2,4 2,32 C2,62 30,66 36,50 L36,36 L22,36',
  O: 'M19,3 C-4,3 -4,62 19,62 C42,62 42,3 19,3 Z',
  B: 'M4,62 L4,4 L18,4 C36,4 36,30 18,31 L4,31 M18,31 C40,31 40,62 18,62 L4,62',
  L: 'M5,4 L5,62 L34,62',
  I: 'M8,4 L8,62',
  N: 'M4,62 L4,4 L34,62 L34,4',
};
const ADVANCE = { I: 34, L: 45 };
const TILT = [-4, 3, -2, 4, -3, 2, -4];
const DROP = [0, 5, -3, 4, -2, 5, 0];

function word(text, x, y, size, [light, color, dark]) {
  let outline = '';
  let face = '';
  let left = x;
  [...text].forEach((letter, i) => {
    const stroke = (tone, width, dx = 0, dy = 0) =>
      `<path d="${LETTERS[letter]}" transform="translate(${dx} ${dy})" fill="none" stroke="${tone}" stroke-width="${width}" stroke-linecap="round" stroke-linejoin="round"/>`;
    const place = markup => `<g transform="translate(${left} ${y + DROP[i] * size}) rotate(${TILT[i]}) scale(${size})">${markup}</g>`;
    outline += place(stroke(INK, 27, 0, 3));
    face += place(stroke(dark, 17) + stroke(color, 12, -1.5, -2) + stroke(light, 3, -3.5, -5));
    left += (ADVANCE[letter] ?? 55) * size;
  });
  return outline + face;
}

const logo = `<g transform="rotate(-3)">${word('SCRAPPY', 0, 0, 1.75, ['#ffffff', '#d7e4dc', '#86aca5'])}${word('GOBLINS', 62, 128, 1.75, ['#e6f5a8', '#a3cc55', '#5c8a2e'])}</g>`;

const plate = (w, h) => `M10,2 L${w - 8},0 L${w},10 L${w - 2},${h - 9} L${w - 11},${h} L9,${h - 2} L0,${h - 11} L2,11 Z`;

/** A riveted plate. Stretch it as a nine-slice, so the rivets and corners keep their size. */
const button = ([face, edge]) =>
  `<path d="${plate(144, 64)}" transform="translate(0 6)" fill="${INK}" stroke="${INK}" stroke-width="7"/>` +
  `<path d="${plate(144, 64)}" fill="${edge}" stroke="${INK}" stroke-width="7" stroke-linejoin="round"/>` +
  `<path d="${plate(136, 51)}" transform="translate(3 3)" fill="${face}"/>${rivets([15, 15, 3], [128, 14, 3], [14, 47, 3], [127, 47, 3])}`;

const BUTTONS = {
  Green: ['#a3cc55', '#5c8a2e'],
  Teal: ['#6fd0c4', '#2d8a96'],
  Yellow: ['#f3b92f', '#a9621a'],
  Steel: ['#b9c6c2', '#6f8784'],
  Red: ['#e58a62', '#a5452f'],
  Disabled: ['#8f8a94', '#615c69'],
};

const panel = `<path d="${plate(152, 152)}" fill="#33263d" fill-opacity=".93" stroke="${INK}" stroke-width="7"/><path d="${plate(138, 138)}" transform="translate(7 7)" fill="none" stroke="#86aca5" stroke-width="3"/>`;

const hero = (name, x, y, size) => {
  const { back, body, gear, arm } = DRAW[name]({});
  return `<g transform="translate(${x} ${y}) scale(${size})">${[back, body, gear, arm].map(layer => layer.render()).join('')}</g>`;
};
const heroes =
  `<path d="M560,920 C640,800 760,770 900,760 C1120,742 1400,742 1620,780 L1620,920 Z" fill="#b4713f" stroke="#5b3021" stroke-width="7"/>` +
  `<path d="M590,885 C660,812 770,786 900,776 C1120,758 1400,758 1620,799" fill="none" stroke="#f3c878" stroke-width="11"/>` +
  hero('Sneak', 1130, 502, 1.1) + hero('Digger', 1310, 482, 1.2) + hero('Tinkerer', 600, 508, 1.25) + hero('Bruiser', 835, 414, 1.42);

/** A level card of the offline setup: the sky, one far layer and the terrain of the level itself. */
const levelCard = (level, far, farY) => {
  const layer = (file, x, y, w, h) => {
    const png = readFileSync(new URL(`../../ScrappyGoblins/Assets/_Game/Content/Arenas/${level}/${file}.png`, import.meta.url));
    return `<image x="${x}" y="${y}" width="${w}" height="${h}" preserveAspectRatio="none" href="data:image/png;base64,${png.toString('base64')}"/>`;
  };
  return (
    layer(`Background_${level}_Sky`, 0, -40, 880, 472) +
    layer(`Background_${level}_${far}`, -120, farY, 1120, 360) +
    layer(`TerrainColors_${level}`, -220, -24, 1320, 372)
  );
};

/** [path, "minX minY width height", markup], one pixel per unit. */
export const MENU_ART = [
  ['GameLogo', '-24 -60 712 324', logo],
  ...Object.entries(BUTTONS).map(([name, colors]) => [`Button_${name}`, '-8 -8 160 88', button(colors)]),
  ['Panel', '-4 -4 160 160', panel],
  ['MenuHeroes', '544 404 1056 496', heroes],
  ['Level_Desert', '0 0 880 392', levelCard('Desert', 'Mesas', 100)],
  ['Level_Sea', '0 0 880 392', levelCard('Sea', 'Horizon', 20)],
  ['Level_Volcano', '0 0 880 392', levelCard('Volcano', 'Cones', 20)],
];
