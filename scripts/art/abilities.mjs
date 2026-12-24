// What the abilities and the arena events put into the world, and the ability icons.
// Each object is the tool its hero carries on the back, unfolded. 128 units are one Unity unit, like the heroes.
import { DRAW } from './heroes.mjs';
import { INK, Layer, chain, line, mix, move, oval, rivets, turn } from './rig.mjs';

const ST = '#86aca5',
  IRON = '#5b6a72',
  RU = '#c4622c',
  YE = '#e6b23a',
  DARK = '#4a3534',
  WOOD = '#a8703f',
  CYAN = '#54cfdb',
  STRAW = '#e0b95a';

/** Sneak's eyes in the rest pose. */
const EYES = [[142, 130], [177, 128]];

const drawn = (draw, ...rest) => {
  const layer = new Layer();
  draw(layer, ...rest);
  return layer.render();
};
const star = (x, y, r, color = '#ffffff') => {
  const a = r * 0.16;
  return `<path d="M${x},${y - r} Q${x + a},${y - a} ${x + r},${y} Q${x + a},${y + a} ${x},${y + r} Q${x - a},${y + a} ${x - r},${y} Q${x - a},${y - a} ${x},${y - r} Z" fill="${color}"/>`;
};
const around = (n, fn) => Array.from({ length: n }, (_, i) => fn((i * Math.PI * 2) / n, i));
const at = (a, d) => [Math.cos(a) * d, Math.sin(a) * d];

/** The Bruiser's shield planted in the ground, seen almost edge-on: 0.4 x 2.5 units. Feet at (0, 0), front to the right. */
function wall(l, broken) {
  l.add('M-14,-214 L-2,-206 L-52,0 L-70,0 Z', IRON, { lx: -3, ly: -3 });
  l.add('M-78,-12 L-40,-12 L-38,2 L-80,2 Z', DARK, { lx: -3, ly: -3 });
  l.add('M-24,-4 C-30,-110 -28,-230 -8,-318 C12,-326 30,-314 34,-296 C42,-200 40,-90 28,2 L-20,4 Z', ST, { lx: -9, ly: -6 });
  const id = broken ? 'wallB' : 'wallA';
  l.mark(
    `<clipPath id="${id}"><path d="M-24,-4 C-30,-110 -28,-230 -8,-318 C12,-326 30,-314 34,-296 C42,-200 40,-90 28,2 L-20,4 Z"/></clipPath><g clip-path="url(#${id})">` +
      `<path d="M-40,-262 L50,-282 L50,-206 L-40,-186 Z" fill="${YE}"/><path d="M-34,-186 L-12,-268 L6,-272 L-14,-190 Z M4,-196 L26,-277 L46,-282 L24,-200 Z" fill="${DARK}"/>` +
      `<path d="M-40,-262 L50,-282 M-40,-186 L50,-206 M-40,-92 L50,-98" stroke="#4a5d5c" stroke-width="5"/>` +
      `<path d="M-40,-60 L10,-66 L16,10 L-40,10 Z" fill="${RU}"/><path d="M-22,0 C-28,-110 -26,-230 -6,-316" fill="none" stroke="#d3e2d6" stroke-width="13"/></g>` +
      rivets([4, -300, 4], [22, -176, 4], [22, -116, 4], [20, -78, 4], [-4, -116, 4], [-4, -172, 4]),
  );
  if (!broken) return;
  l.mark(
    `<path d="M36,-250 L16,-236 L26,-222 L6,-206 L20,-196 L40,-210 Z" fill="${INK}"/><path d="M32,-74 L12,-62 L22,-46 L10,-30 L32,-24 Z" fill="${INK}"/>` +
      line('M14,-238 L-4,-226 L2,-212 M12,-62 L-6,-54 M10,-150 L-8,-138 L4,-128 L-10,-112', INK, 4.5),
  );
}

/** The box from the Tinkerer's back on three legs. The gun is its own sprite and turns about (0, 0). */
function turretBody(l) {
  l.add('M-14,-44 L-2,-40 L-40,0 L-58,0 Z', '#4e4450', { lx: -3, ly: -3 });
  l.add('M14,-44 L2,-40 L40,0 L58,0 Z', '#4e4450', { lx: -3, ly: -3 });
  l.add('M-8,-46 L8,-46 L9,0 L-9,0 Z', IRON, { lx: -3, ly: -3 });
  l.add('M-40,-92 L38,-96 L42,-38 L-38,-36 Z', ST, { lx: -7, ly: -7 });
  l.mark(`<path d="M-38,-56 L41,-60 L41.5,-44 L-38,-41 Z" fill="${YE}"/><path d="M-26,-42 l9,-15 h11 l-9,15z M2,-43 l9,-15 h11 l-9,15z" fill="${DARK}"/>${rivets([-30, -82], [30, -85])}`);
  l.add('M-16,-108 L16,-109 L20,-92 L-20,-91 Z', IRON, { lx: -3, ly: -3 });
}
function turretGun(l) {
  l.add('M-44,-12 L-20,-16 L-20,14 L-42,12 Z', RU, { lx: -3, ly: -3 });
  l.add('M8,-11 L70,-9 L70,10 L8,12 Z', IRON, { lx: -3, ly: -5 });
  l.add('M64,-16 L84,-17 L84,17 L64,16 Z', ST, { lx: -4, ly: -5 });
  l.mark(line('M76,-7 L76,8', INK, 6));
  l.add('M-30,-22 L18,-24 L24,20 L-28,22 Z', ST, { lx: -6, ly: -6 });
  l.add(oval(-2, -2, 15), '#d99a35', { lx: -3, ly: -3 });
  l.add(oval(-2, -2, 9), CYAN, { lx: -2, ly: -2 });
  l.mark('<circle cx="-5" cy="-5" r="3" fill="#ffffff"/>');
}

/** A scrap nut. */
function bolt(l) {
  l.add(`${around(6, (a, i) => `${i ? 'L' : 'M'}${at(a + 0.2, 42).join(',')}`).join(' ')} Z`, '#d99a35', { lx: -6, ly: -7 });
  l.mark(`<circle cx="0" cy="0" r="16" fill="${INK}"/>` + line('M-24,-18 L-8,-30', '#fff3c4', 6));
}

/** Sneak's own drawing, so it fools people at a glance: a stake, straw and button eyes give it away. Feet at (124, 249). */
function decoy(mode) {
  const { body, arm } = DRAW.Sneak({});
  const stake = new Layer(),
    front = new Layer();
  stake.add('M112,200 L134,200 L132,262 L124,274 L115,262 Z', WOOD, { lx: -4, ly: -4 });
  const [left, right] = EYES;
  front.mark(
    `<circle cx="${left[0]}" cy="${left[1]}" r="12" fill="#e8d6a8" stroke="${INK}" stroke-width="3.5"/><circle cx="${right[0]}" cy="${right[1]}" r="11" fill="#d98a4a" stroke="${INK}" stroke-width="3.5"/>` +
      EYES.map(([x, y]) => line(`M${x - 4.5},${y - 4.5} l9,9 m0,-9 l-9,9`, INK, 3)).join('') +
      line('M96,92 l9,7 M106,84 l7,9 M117,79 l5,10 M129,76 l3,10', '#e8d6a8', 4),
  );
  const stalks = 'M0,0 L-9,15 M0,0 L0,19 M0,0 L9,14';
  for (const [x, y, deg] of [[62, 228, 25], [150, 222, -10], [228, 196, -75]]) front.mark(line(stalks, INK, 9) + line(stalks, STRAW, 4.5), chain(move(x, y), turn(deg)));
  return [stake, body, arm, front].map(layer => layer.render(mode)).join('');
}

/** Falls downwards; the simulation turns it along its path. */
function meteor(l) {
  l.add('M-58,-4 C-74,-70 -40,-96 -52,-150 C-26,-134 -18,-112 -18,-92 C-8,-130 8,-150 2,-190 C34,-160 36,-126 32,-98 C42,-112 48,-124 46,-140 C72,-104 74,-52 58,-4 Z', '#e8542c', { lx: -5, ly: -2 });
  l.mark('<path d="M-42,-8 C-52,-60 -26,-80 -34,-112 C-12,-92 -10,-74 -8,-62 C0,-92 14,-108 12,-138 C30,-108 26,-78 24,-64 C34,-74 38,-84 38,-96 C54,-66 52,-34 42,-8 Z" fill="#ffa12e"/><path d="M-26,-14 C-32,-46 -16,-56 -18,-74 C-4,-62 0,-50 2,-42 C8,-58 14,-68 14,-82 C28,-58 30,-36 26,-14 Z" fill="#ffe07a"/>');
  l.add('M-60,2 L-46,-38 L-8,-54 L34,-46 L60,-12 L56,30 L24,58 L-20,56 L-52,36 Z', '#5a4652', { lx: -7, ly: -8 });
  l.mark(
    `<path d="M-34,-20 L-14,-34 L2,-22 L-8,-4 L-30,-4 Z" fill="#7b6470"/>` +
      line('M-50,18 L-26,12 L-10,30 L12,20 L30,36 M-10,30 L-14,50 M12,20 L10,-2 L30,-18 L52,-12 M10,-2 L-2,-10', '#a92f1f', 12) +
      line('M-50,18 L-26,12 L-10,30 L12,20 L30,36 M-10,30 L-14,50 M12,20 L10,-2 L30,-18 L52,-12 M10,-2 L-2,-10', '#ffc23d', 5.5),
  );
}

/** The hole has a radius of 0.75 units, the size shots are tested against. */
function ring(l) {
  const R = 96,
    pod = new Layer();
  const circle = r => `M${-r},0 A${r},${r} 0 1 0 ${r},0 A${r},${r} 0 1 0 ${-r},0 Z`;
  l.mark(`<path d="${circle(R + 13)}" fill="none" stroke="${INK}" stroke-width="34"/><path d="${circle(R + 13)}" fill="none" stroke="${IRON}" stroke-width="26"/><path d="${circle(R + 5)}" fill="none" stroke="#1d8fa8" stroke-width="10"/><path d="${circle(R + 5)}" fill="none" stroke="#8df3ff" stroke-width="5"/>`);
  l.mark(around(16, a => line(`M${at(a, R + 14).join(',')} L${at(a, R + 24).join(',')}`, '#3f4c54', 4)).join(''));
  for (const a of [0, 90, 180, 270]) {
    const T = chain(turn(a + 45), move(0, -(R + 16)));
    pod.add('M-26,-18 L26,-18 L20,15 L-20,15 Z', ST, { T, lx: -4, ly: -4 });
    pod.add('M-8,-12 L8,-12 L6,9 L-6,9 Z', YE, { T, lx: -2, ly: -2 });
  }
  l.mark(pod.render());
}
const shine = `<circle r="92" fill="#8df3ff" opacity=".12"/>${star(-40, -34, 13)}${star(46, 22, 10)}${star(14, -58, 7)}`;

export const OBJECTS = {
  wall: drawn(wall, false), wallBroken: drawn(wall, true), turretBody: drawn(turretBody), turretGun: drawn(turretGun),
  bolt: drawn(bolt), decoy: decoy(), meteor: drawn(meteor), ring: drawn(ring) + shine,
};

/** [file, viewBox, markup, accent]. 2 units are one pixel; the pivot of each sprite is (0, 0), or the feet of the Decoy. */
export const ABILITY_ART = [
  ['Characters/Bruiser/ShieldWall', '-96 -352 192 384', OBJECTS.wall],
  ['Characters/Bruiser/ShieldWall_Broken', '-96 -352 192 384', OBJECTS.wallBroken],
  ['Characters/Tinkerer/ScrapTurret', '-64 -120 128 128', OBJECTS.turretBody],
  ['Characters/Tinkerer/ScrapTurret_Gun', '-96 -96 192 192', OBJECTS.turretGun],
  ['Characters/Tinkerer/Turret_Projectile', '-48 -48 96 96', OBJECTS.bolt],
  ['Characters/Sneak/Decoy', '-4 24 256 256', OBJECTS.decoy],
  ['Characters/Sneak/Decoy_TeamAccent', '-4 24 256 256', decoy('accent'), true],
  ['Environment/Meteor/Meteor', '-80 -200 160 272', OBJECTS.meteor],
  ['Environment/PowerRing/PowerRing', '-144 -144 288 288', OBJECTS.ring],
];

// Icons: a square plate for an active ability, a round one for a passive, in the colours of the hero's card.
const COLORS = { Bruiser: ['#f0a23c', '#c9602a'], Tinkerer: ['#6fd0c4', '#2d8a96'], Sneak: ['#b79ae0', '#6a4ba0'], Digger: ['#f5cf57', '#bd7d24'] };
const SQUARE = 'M-58,-52 L-50,-60 L54,-58 L60,-48 L58,52 L50,60 L-52,58 L-60,50 Z';
const placed = (markup, x, y, s, deg = 0) => `<g transform="translate(${x} ${y}) rotate(${deg}) scale(${s})">${markup}</g>`;
const hero = (name, x, y, s) => {
  const { back, body, gear, arm } = DRAW[name]({});
  return placed([back, body, gear, arm].map(l => l.render()).join(''), x, y, s);
};
const arrows = color => [-1, 1].map(side => line(`M${side * 50},-8 L${side * 37},6 L${side * 50},20`, INK, 13) + line(`M${side * 50},-8 L${side * 37},6 L${side * 50},20`, color, 6.5)).join('');
const magnet = l => {
  l.add('M-34,22 L-34,-8 C-34,-46 34,-46 34,-8 L34,22 L13,22 L13,-6 C13,-20 -13,-20 -13,-6 L-13,22 Z', '#d8402f', { lx: -5, ly: -5 });
  l.add('M-35,20 L-12,20 L-12,38 L-35,38 Z', '#e9efe6', { lx: -3, ly: -3 });
  l.add('M12,20 L35,20 L35,38 L12,38 Z', '#e9efe6', { lx: -3, ly: -3 });
};
const scrap = l => {
  l.add('M-22,6 L-12,-18 L10,-20 L22,0 L8,20 L-14,18 Z', '#b9c6c2', { lx: -4, ly: -5 });
  l.mark('<circle cx="1" cy="0" r="6" fill="#33202a"/>');
};
const drill = l => {
  l.add('M-50,-24 L-14,-28 L-12,28 L-50,24 Z', ST, { lx: -5, ly: -6 });
  l.mark(`<path d="M-38,-25 L-27,-26 L-26,27 L-37,25 Z" fill="${YE}"/>${rivets([-44, -14], [-44, 14], [-19, -16], [-19, 16])}`);
  l.add('M-16,-36 L-4,-38 C22,-26 38,-12 52,0 C38,12 22,26 -4,38 L-16,36 C-11,14 -11,-14 -16,-36 Z', '#d5dfdc', { lx: -3, ly: -8 });
  l.mark(line('M2,-32 Q14,0 2,32 M20,-22 Q29,0 20,22 M36,-10 Q40,0 36,10', IRON, 5));
};
/** Only the eyes stay. */
const ghost = () =>
  `<circle r="70" fill="#3d2a66" opacity=".55"/><g opacity=".5">${hero('Sneak', -97, -98, 0.66)}</g>` +
  EYES.map(([x, y]) => `<ellipse cx="${x * 0.66 - 97}" cy="${y * 0.66 - 98}" rx="8" ry="6" fill="#ffe86a" stroke="${INK}" stroke-width="3"/>`).join('');

const ART = {
  ShieldWall: ['Bruiser', true, placed(OBJECTS.wall, 2, 50, 0.32, 4) + line('M34,-34 l12,-8 M38,-8 h14 M34,18 l12,8', INK, 10) + line('M34,-34 l12,-8 M38,-8 h14 M34,18 l12,8', '#fff3c4', 5)],
  HeavyBody: ['Bruiser', false, hero('Bruiser', -51, -50, 0.4) + arrows('#fff3c4')],
  ScrapTurret: ['Tinkerer', true, placed(OBJECTS.turretBody, -9, 46, 0.68) + placed(OBJECTS.turretGun, -9, -28, 0.56, -14)],
  MagneticCollector: ['Tinkerer', false, placed(drawn(magnet), 0, -14, 0.84) + placed(drawn(scrap), -20, 34, 0.44, -10) + placed(drawn(scrap), 20, 33, 0.44, 30)],
  Vanish: ['Sneak', true, ghost() + star(-38, -34, 15) + star(40, 30, 12) + star(36, -40, 8)],
  Decoy: ['Sneak', false, placed(OBJECTS.decoy, -86, -92, 0.62)],
  DrillRush: ['Digger', true, placed(drawn(drill), 8, -4, 0.92, -24) + line('M-52,18 L-34,10 M-44,40 L-22,28 M-18,48 L-4,38', INK, 11) + line('M-52,18 L-34,10 M-44,40 L-22,28 M-18,48 L-4,38', '#fff3c4', 5)],
  HiddenTreasure: ['Digger', false, `<path d="M-60,12 Q-30,2 0,12 T60,12 L60,60 L-60,60 Z" fill="#8a5733"/>` + placed(drawn(scrap), 0, 4, 1.25, -12) + star(-30, -32, 13) + star(30, -28, 16) + star(0, -46, 8)],
};

export const ABILITY_ICONS = Object.entries(ART).map(([name, [owner, active, art]]) => {
  const [light, dark] = COLORS[owner],
    plate = active ? SQUARE : oval(0, 0, 60),
    id = `plate${name}`;
  return [
    name,
    `<clipPath id="${id}"><path d="${plate}"/></clipPath><path d="${plate}" fill="${dark}" stroke="${INK}" stroke-width="7" stroke-linejoin="round"/>` +
      `<g clip-path="url(#${id})"><circle cx="-14" cy="-18" r="56" fill="${mix(light, dark, 0.35)}"/><circle cx="-14" cy="-18" r="36" fill="${light}"/>${art}</g>` +
      `<path d="${plate}" fill="none" stroke="${INK}" stroke-width="7" stroke-linejoin="round"/><path d="${plate}" fill="none" stroke="${mix(light, '#ffffff', 0.35)}" stroke-width="3.5" transform="scale(.93)" stroke-linejoin="round"/>`,
  ];
});
