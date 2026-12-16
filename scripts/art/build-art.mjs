// Draws the ART-002 art. See README.md.
import { execFileSync } from 'node:child_process';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { ACCENT_FILTER, MASK_EDGE_FILTER, svg } from './lib.mjs';
import { drawGoblin, hatAnchor, FRAMES, HEROES, CLIPS } from './goblins.mjs';
import { WEAPONS, PROJECTILES, MATERIALS, LOOT } from './props.mjs';
import { BOSSES } from './bosses.mjs';

const content = join(dirname(fileURLToPath(import.meta.url)), '../../ScrappyGoblins/Assets/_Game/Content');

function png(path, markup) {
  const file = join(content, path);
  mkdirSync(dirname(file), { recursive: true });
  execFileSync('rsvg-convert', ['-o', file], { input: markup, maxBuffer: 1 << 28 });
  console.log(path);
}

const cell = (markup, i, columns, size) =>
  `<svg x="${(i % columns) * size}" y="${Math.floor(i / columns) * size}" width="${size}" height="${size}" viewBox="0 0 ${size} ${size}">${markup}</svg>`;

const anchors = {};
for (const name of Object.keys(HEROES)) {
  const sheet = mode => FRAMES.map((f, i) => cell(drawGoblin(name, f.pose, mode), i, 8, 128)).join('');
  png(`Characters/${name}/${name}_Atlas.png`, svg(1024, 1024, sheet('body')));
  png(`Characters/${name}/${name}_TeamAccent.png`, svg(1024, 1024, `<g filter="url(#accent)">${sheet('accent')}</g>`, ACCENT_FILTER));
  png(`Characters/${name}/${name}_Headgear.png`, svg(1024, 1024, `<g filter="url(#edge)"><g mask="url(#gear)">${sheet('scene')}</g></g>`, `${MASK_EDGE_FILTER}<mask id="gear" maskUnits="userSpaceOnUse" x="0" y="0" width="1024" height="1024">${sheet('mask')}</mask>`));
  png(`Characters/${name}/${name}_HeadgearAccent.png`, svg(1024, 1024, `<g filter="url(#accent)">${sheet('gearAccent')}</g>`, ACCENT_FILTER));
  anchors[name] = Object.fromEntries(Object.keys(CLIPS).map(clip => [clip, FRAMES.filter(f => f.clip === clip).map(f => hatAnchor(name, f.pose))]));
  png(`Characters/${name}/${name}_Portrait.png`, svg(256, 256, drawGoblin(name, { ...CLIPS.Idle.pose(0), y: 0, handF: [13, 12] }), '', '20 25 88 88'));
}

// The HatAnchor curves in the clips come from here.
writeFileSync(join(dirname(fileURLToPath(import.meta.url)), 'hat-anchors.json'), `${JSON.stringify(anchors, null, 1)}\n`);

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
