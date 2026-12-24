// Draws the goblins, props, bosses and shop art. See README.md.
import { execFileSync } from 'node:child_process';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { ACCENT_FILTER, svg } from './lib.mjs';
import { DRAW } from './heroes.mjs';
import { CLIPS } from './hero-clips.mjs';
import { SKINS, dress } from './skins.mjs';
import { GRAVESTONES, HATS, ICONS, card, gravestone, hat } from './cosmetics.mjs';
import { WEAPONS, PROJECTILES, MATERIALS, LOOT } from './props.mjs';
import { BOSSES } from './bosses.mjs';
import { ABILITY_ART, ABILITY_ICONS } from './abilities.mjs';
import { EFFECTS } from './effects.mjs';
import { MENU_ART } from './menu.mjs';
import { MARKS } from './marks.mjs';
import { HUD_BARS, HUD_ICONS, HUD_SLOTS } from './hud.mjs';

const content = join(dirname(fileURLToPath(import.meta.url)), '../../ScrappyGoblins/Assets/_Game/Content');

function png(path, markup) {
  const file = join(content, path);
  mkdirSync(dirname(file), { recursive: true });
  execFileSync('rsvg-convert', ['-o', file], { input: markup, maxBuffer: 1 << 28 });
  console.log(path);
}

const cell = (markup, i, columns, width, height = width) =>
  `<svg x="${(i % columns) * width}" y="${Math.floor(i / columns) * height}" width="${width}" height="${height}" viewBox="0 0 ${width} ${height}">${markup}</svg>`;

// Heroes: 61 frames in cells of 160 px (2.5 units), feet near the bottom centre. Every layer is cut the same way.
const HERO_CELL = 160, HERO_COLUMNS = 8, HERO_SHEET = HERO_CELL * HERO_COLUMNS;
const heroCell = (markup, i) =>
  `<svg x="${(i % HERO_COLUMNS) * HERO_CELL}" y="${Math.floor(i / HERO_COLUMNS) * HERO_CELL}" width="${HERO_CELL}" height="${HERO_CELL}" viewBox="-32 -64 320 320">${markup}</svg>`;

const LAYERS = [['Back', 'back'], ['Atlas', 'body'], ['TeamAccent', 'body', 'accent'], ['Headgear', 'gear'], ['HeadgearAccent', 'gear', 'accent'], ['FrontArm', 'arm']];
/** One sheet per layer, all cut the same way, so a skin sheet can stand in for the hero's own. */
function heroSheets(prefix, frames, layers = LAYERS) {
  for (const [file, layer, mode] of layers) {
    const cells = frames.map((frame, i) => heroCell(frame[layer].render(mode), i)).join('');
    const markup = mode === 'accent' ? `<g filter="url(#accent)">${cells}</g>` : cells;
    png(`${prefix}_${file}.png`, svg(HERO_SHEET, HERO_SHEET, markup, mode === 'accent' ? ACCENT_FILTER : ''));
  }
}

const anchors = {};
for (const [name, draw] of Object.entries(DRAW)) {
  const clips = CLIPS[name].map(clip => ({ name: clip.name, frames: clip.frames.map(pose => draw(pose)) }));
  heroSheets(`Characters/${name}/${name}`, clips.flatMap(clip => clip.frames));
  anchors[name] = Object.fromEntries(clips.map(clip => [clip.name, clip.frames.map(({ hat: top, grip }) => ({ hat: top, grip }))]));
  const { back, body, gear, arm } = draw({});
  png(`Characters/${name}/${name}_Portrait.png`, svg(256, 256, [back, body, gear, arm].map(layer => layer.render()).join(''), '', '-4 0 256 256'));
  // Sneak's hood is part of the body, so a skin has no headgear for him.
  const layers = LAYERS.filter(([, layer]) => name !== 'Sneak' || layer !== 'gear');
  for (const skin of Object.keys(SKINS)) {
    heroSheets(`Characters/${name}/Skins/${name}_${skin}`, CLIPS[name].flatMap(clip => clip.frames.map(pose => draw(pose, dress(skin, name)))), layers);
  }
}

// The HatAnchor and WeaponGrip curves in the clips come from here.
writeFileSync(join(dirname(fileURLToPath(import.meta.url)), 'anchors.json'), `${JSON.stringify(anchors, null, 1)}\n`);

// Props are drawn around (0, 0) in a +-32 box, so one drawing serves the held sprite, the icon and the projectile.
const centred = (size, box, markup) => svg(size, size, markup, '', `${-box / 2} ${-box / 2} ${box} ${box}`);
for (const w of WEAPONS) {
  png(`Weapons/${w.folder}/Weapon_${w.name}.png`, centred(128, 128, w.draw()));
  png(`UI/Icons/Icon_${w.name}.png`, centred(64, 66, w.draw()));
}
// Projectiles wear a pale rim, so they stand out from any ground or sky behind them.
const RIM = '<filter id="rim" x="-39" y="-39" width="78" height="78" filterUnits="userSpaceOnUse" color-interpolation-filters="sRGB"><feMorphology in="SourceAlpha" operator="dilate" radius="4"/><feComposite in2="SourceAlpha" operator="over" result="shape"/><feFlood flood-color="#fff6d0"/><feComposite in2="shape" operator="in"/><feMerge><feMergeNode/><feMergeNode in="SourceGraphic"/></feMerge></filter>';
for (const [path, draw] of PROJECTILES) png(`Weapons/${path}.png`, svg(64, 64, `<g filter="url(#rim)">${draw()}</g>`, RIM, '-39 -39 78 78'));
for (const [path, draw] of [...MATERIALS, ...LOOT]) png(`Items/${path}.png`, centred(64, 64, draw()));

for (const [name, boss] of Object.entries(BOSSES)) {
  const frames = Object.values(boss.clips).flatMap(c => Array.from({ length: c.frames }, (_, i) => c.draw(i)));
  const { size, height = size, columns } = boss;
  png(`Environment/Boss/${name}.png`, svg(columns * size, Math.ceil(frames.length / columns) * height, frames.map((f, i) => cell(f, i, columns, size, height)).join('')));
}

// Shop: hats turn about the centre of their cell, gravestones stand like the heroes, 7 units above its bottom edge.
for (const name of Object.keys(HATS)) png(`Cosmetics/Hats/Hat_${name}.png`, svg(96, 96, hat(name), '', '-96 -96 192 192'));
for (const name of Object.keys(GRAVESTONES)) png(`Cosmetics/Gravestones/Grave_${name}.png`, svg(96, 96, `<g transform="scale(.9)">${gravestone(name)}</g>`, '', '-96 -185 192 192'));
for (const [name, box, markup] of ICONS) png(`UI/Icons/Icon_${name}.png`, svg(128, 128, markup, '', box));
for (const name of Object.keys(DRAW)) {
  png(`UI/Cards/Card_${name}.png`, svg(256, 320, card(name, false)));
  png(`UI/Cards/Card_${name}_Locked.png`, svg(256, 320, card(name, true)));
}

for (const [path, box, markup, accent] of ABILITY_ART) {
  const [w, h] = box.split(' ').slice(2).map(Number);
  png(`${path}.png`, svg(w / 2, h / 2, accent ? `<g filter="url(#accent)">${markup}</g>` : markup, accent ? ACCENT_FILTER.replace('x="0" y="0" width="100%" height="100%"', `x="${box.split(' ')[0]}" y="${box.split(' ')[1]}" width="${w}" height="${h}"`) : '', box));
}
for (const [name, markup] of ABILITY_ICONS) png(`UI/Icons/Icon_${name}.png`, svg(128, 128, markup, '', '-66 -66 132 132'));

// Effects: one sheet each, cells cut left to right, then top to bottom.
for (const [name, columns, box, frames] of EFFECTS) {
  const [w, h] = box.split(' ').slice(2).map(v => v / 2);
  const cells = frames.map((markup, i) => `<svg x="${(i % columns) * w}" y="${Math.floor(i / columns) * h}" width="${w}" height="${h}" viewBox="${box}">${markup}</svg>`).join('');
  png(`VFX/Textures/${name}.png`, svg(columns * w, Math.ceil(frames.length / columns) * h, cells));
}
for (const [name, box, markup, defs = ''] of MARKS) {
  const [w, h] = box.split(' ').slice(2).map(Number);
  png(`VFX/Resources/ScrappyGoblins/Marks/${name}.png`, svg(w, h, markup, defs, box));
}
for (const [name, box, markup] of MENU_ART) {
  const [w, h] = box.split(' ').slice(2).map(Number);
  png(`UI/Textures/${name}.png`, svg(w, h, markup, '', box));
}
for (const [name, markup] of HUD_ICONS) png(`UI/Icons/Icon_${name}.png`, centred(96, 66, markup));
for (const [name, markup] of HUD_SLOTS) png(`UI/Textures/${name}.png`, svg(64, 64, markup));
for (const [name, w, h, markup] of HUD_BARS) png(`UI/Textures/${name}.png`, svg(w, h, markup));
