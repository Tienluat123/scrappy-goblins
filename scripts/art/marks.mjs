// World marks: where something will strike, how far a turret shoots, the key to press, the Power Ring and falling rock.
import { INK, Pen, r } from './lib.mjs';
import { OBJECTS } from './abilities.mjs';

const p = new Pen();
const dashes = (radius, count, fill, width, color, opacity = 1) => Array.from({ length: count }, (_, i) => {
  const a = (i / count) * Math.PI * 2, b = a + (fill / count) * Math.PI * 2;
  const at = t => `${r(Math.cos(t) * radius)},${r(Math.sin(t) * radius)}`;
  return `<path d="M${at(a)} A${radius},${radius} 0 0 1 ${at(b)}" fill="none" stroke="${color}" stroke-width="${width}" stroke-linecap="round" opacity="${opacity}"/>`;
}).join('');
const stop = ([at, color, alpha]) => `<stop offset="${at}" stop-color="${color}" stop-opacity="${alpha}"/>`;
const glow = (id, stops) => `<radialGradient id="${id}" gradientUnits="userSpaceOnUse" cx="0" cy="0" r="250">${stops.map(stop).join('')}</radialGradient>`;
const disc = id => `<circle r="250" fill="url(#${id})"/>`;

/** [file, box, markup, defs]; drawn one pixel per unit. */
export const MARKS = [
  // Heat that gathers at the rim, inside a chunky broken edge.
  ['Danger', '-256 -256 512 512', disc('heat') + dashes(236, 14, 0.5, 20, INK, 0.45) + dashes(236, 14, 0.5, 11, '#ff6a3d', 0.95),
    glow('heat', [[0, '#ff3b1f', 0.05], [0.6, '#ff3b1f', 0.1], [0.9, '#ff4a22', 0.34], [0.95, '#ff4a22', 0.2], [1, '#ff4a22', 0]])],
  ['Ripple', '-256 -256 512 512', disc('wave'), glow('wave', [[0, '#ffb066', 0], [0.78, '#ff8a4a', 0], [0.93, '#ffb066', 0.75], [1, '#ffb066', 0]])],
  ['Sign', '-64 -64 128 128', p.path('M0,-44 Q7,-44 11,-37 L47,27 Q53,40 39,42 L-39,42 Q-53,40 -47,27 L-11,-37 Q-7,-44 0,-44 Z', '#ffc531', 7)
    + p.path('M0,-31 L36,31 L-36,31 Z', '#ffe07a', 0) + p.path('M-6,-16 L6,-16 L3.5,11 L-3.5,11 Z', INK, 3) + p.ellipse(0, 22, 5.6, 5.6, INK, 0)],
  // The keycap under the letter of the key to press: 9-slice, so long key names fit. A pale rim lifts it off any ground.
  ['Key', '-48 -48 96 96', p.rect(-47, -47, 94, 94, '#fff6d0', 25, 0) + p.rect(-40, -40, 80, 80, '#c9781f', 18, 6)
    + p.rect(-37, -37, 74, 62, '#ffc531', 15, 0) + p.rect(-29, -32, 58, 6, '#ffe9a0', 3, 0)],
  ['Range', '-512 -512 1024 1024', dashes(500, 44, 0.34, 7, '#ffffff', 0.9)],
  ['PowerRing', '-144 -144 288 288', OBJECTS.ring],
  ['Rubble1', '-32 -32 64 64', p.path('M-22,-6 L-9,-22 L12,-20 L24,-3 L15,18 L-10,21 Z', '#c9783f', 4) + p.path('M-17,-6 L-7,-17 L10,-15 L2,-3 Z', '#f0c274', 0)],
  ['Rubble2', '-32 -32 64 64', p.path('M-24,3 L-14,-15 L8,-18 L22,2 L8,17 L-15,15 Z', '#a8542f', 4) + p.path('M-18,2 L-11,-10 L5,-13 L-2,1 Z', '#cf8048', 0)],
  ['Rubble3', '-32 -32 64 64', p.path('M-16,-12 L3,-20 L19,-7 L15,13 L-6,18 L-20,5 Z', '#7d3a26', 4) + p.path('M-11,-9 L2,-14 L11,-6 L-2,0 Z', '#a8542f', 0)],
];
