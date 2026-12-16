// Draws the ART-002 art. See README.md.
import { execFileSync } from 'node:child_process';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { ACCENT_FILTER, svg } from './lib.mjs';
import { DRAW } from './heroes.mjs';
import { CLIPS } from './hero-clips.mjs';
import { WEAPONS, PROJECTILES, MATERIALS, LOOT } from './props.mjs';
import { BOSSES } from './bosses.mjs';

const content = join(dirname(fileURLToPath(import.meta.url)), '../../ScrappyGoblins/Assets/_Game/Content');

function png(path, markup) {
  const file = join(content, path);
  mkdirSync(dirname(file), { recursive: true });
  execFileSync('rsvg-convert', ['--unlimited', '-o', file], { input: markup, maxBuffer: 1 << 28 });
  console.log(path);
}

const cell = (markup, i, columns, size) =>
  `<svg x="${(i % columns) * size}" y="${Math.floor(i / columns) * size}" width="${size}" height="${size}" viewBox="0 0 ${size} ${size}">${markup}</svg>`;

// Heroes: 61 frames in cells of 160 px (2.5 units), feet near the bottom centre. Every layer is cut the same way.
const HERO_CELL = 160, HERO_COLUMNS = 8, HERO_SHEET = HERO_CELL * HERO_COLUMNS;
const heroCell = (markup, i) =>
  `<svg x="${(i % HERO_COLUMNS) * HERO_CELL}" y="${Math.floor(i / HERO_COLUMNS) * HERO_CELL}" width="${HERO_CELL}" height="${HERO_CELL}" viewBox="-32 -64 320 320">${markup}</svg>`;

const anchors = {};
for (const [name, draw] of Object.entries(DRAW)) {
  const clips = CLIPS[name].map(clip => ({ name: clip.name, frames: clip.frames.map(draw) }));
  const frames = clips.flatMap(clip => clip.frames);
  const sheet = (layer, mode) => frames.map((frame, i) => heroCell(frame[layer].render(mode), i)).join('');
  const art = (file, layer) => png(`Characters/${name}/${name}_${file}.png`, svg(HERO_SHEET, HERO_SHEET, sheet(layer)));
  const accent = (file, layer) => png(`Characters/${name}/${name}_${file}.png`, svg(HERO_SHEET, HERO_SHEET, `<g filter="url(#accent)">${sheet(layer, 'accent')}</g>`, ACCENT_FILTER));
  art('Back', 'back');
  art('Atlas', 'body');
  accent('TeamAccent', 'body');
  art('Headgear', 'gear');
  accent('HeadgearAccent', 'gear');
  art('FrontArm', 'arm');
  anchors[name] = Object.fromEntries(clips.map(clip => [clip.name, clip.frames.map(({ hat, grip }) => ({ hat, grip }))]));
  const { back, body, gear, arm } = draw({});
  png(`Characters/${name}/${name}_Portrait.png`, svg(256, 256, [back, body, gear, arm].map(layer => layer.render()).join(''), '', '-4 0 256 256'));
}

// The HatAnchor and WeaponGrip curves in the clips come from here.
writeFileSync(join(dirname(fileURLToPath(import.meta.url)), 'anchors.json'), `${JSON.stringify(anchors, null, 1)}\n`);

// Props are drawn around (0, 0) in a +-32 box, so one drawing serves the held sprite, the icon and the projectile.
const centred = (size, box, markup) => svg(size, size, markup, '', `${-box / 2} ${-box / 2} ${box} ${box}`);
for (const w of WEAPONS) {
  png(`Weapons/${w.folder}/Weapon_${w.name}.png`, centred(128, 128, w.draw()));
  png(`UI/Icons/Icon_${w.name}.png`, centred(64, 66, w.draw()));
}
for (const [path, draw] of PROJECTILES) png(`Weapons/${path}.png`, centred(32, 70, draw()));
for (const [path, draw] of [...MATERIALS, ...LOOT]) png(`Items/${path}.png`, centred(64, 64, draw()));

for (const [name, boss] of Object.entries(BOSSES)) {
  const frames = Object.values(boss.clips).flatMap(c => Array.from({ length: c.frames }, (_, i) => c.draw(i)));
  png(`Environment/Boss/${name}.png`, svg(boss.columns * boss.size, Math.ceil(frames.length / boss.columns) * boss.size, frames.map((f, i) => cell(f, i, boss.columns, boss.size)).join('')));
}
