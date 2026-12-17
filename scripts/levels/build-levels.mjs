// Draws the levels. See README.md.
import { mkdirSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import * as desert from './desert.mjs';
import * as sea from './sea.mjs';
import * as training from './training.mjs';
import * as volcano from './volcano.mjs';
import { render, svg } from './lib.mjs';

const arenas = join(dirname(fileURLToPath(import.meta.url)), '../../ScrappyGoblins/Assets/_Game/Content/Arenas');
for (const [name, level] of Object.entries({ Desert: desert, Sea: sea, Volcano: volcano, Training: training })) {
  const folder = join(arenas, name);
  mkdirSync(folder, { recursive: true });
  render(level.mask(), join(folder, `TerrainShape_${name}.png`));
  render(level.colors(), join(folder, `TerrainColors_${name}.png`));
  for (const [layer, view, ppu, body, defs] of level.backgrounds()) render(svg(view, ppu, body, defs), join(folder, `Background_${name}_${layer}.png`));
  console.log(name);
}
