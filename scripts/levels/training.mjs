// Tutorial yard (UI-006): one room, played from left to right. Steps to jump, open ground to shoot over, a wall of
// earth to dig through and a mound for the training goblin. Only the wall and the mound can be dug, so nobody gets stuck.
import { area, fills, line, random, sample, svg } from './lib.mjs';

export const VIEW = [-28, 13, 56, 24];
const FLOOR = -3;
const box = (a, b, low, high) => [[a, low], [a, high], [b, high], [b, low]];
const STEEL = [
  box(-28, 28, -11, FLOOR), box(-28, -26.5, -11, 13), box(26.5, 28, -11, 13),
  box(-18, -15.5, FLOOR, FLOOR + 1.3), box(-15.5, -11.5, FLOOR, FLOOR + 2.6), box(-11.5, -9, FLOOR, FLOOR + 1.3),
];
const EARTH = [
  [[5.6, FLOOR], [5.9, 0], [6.1, 2.6], [6.7, 3.4], [8.4, 3.5], [9.1, 2.7], [9.3, 0], [9.6, FLOOR]],
  [[16.6, FLOOR], [18.4, FLOOR + 0.9], [19.4, FLOOR + 1.2], [22.4, FLOOR + 1.2], [23.4, FLOOR + 0.9], [25.2, FLOOR]],
];

export const mask = () => svg(VIEW, 16, `<g shape-rendering="crispEdges">${fills(EARTH, '#b4713f')}${fills(STEEL, '#302c38')}</g>`);

const steps = (from, to, step) => Array.from({ length: Math.max(0, Math.ceil((to - from) / step)) }, (_, i) => from + i * step);
const rivet = (x, y) => `<circle cx="${x}" cy="${-y}" r=".1" fill="#d7e4dc" stroke="#2c3a3e" stroke-width=".05"/>`;

function plate([[a, low], [, high], [b]]) {
  const rivets = steps(a + 1, b - 0.3, 2).flatMap(x => steps(0, high - 0.55 - low, 2).map(down => rivet(x, high - 0.55 - down)));
  return `<path d="${area(box(a, b, low, high))}" fill="url(#steel)" stroke="#1f2a2e" stroke-width=".14"/><path d="${line([[a + 0.1, high - 0.12], [b - 0.1, high - 0.12]])}" stroke="#d9efe6" stroke-width=".16" stroke-opacity=".7"/>${rivets.join('')}`;
}

/** Yellow stripes on the edge of a step. */
const stripes = ([a, b, y]) => steps(a + 0.1, b - 0.4, 0.8).map(x => `<path d="${area([[x, y - 0.42], [x + 0.3, y - 0.12], [x + 0.65, y - 0.12], [x + 0.35, y - 0.42]])}" fill="#e2a63c"/>`).join('');

export function colors() {
  const rnd = random(5);
  let stones = '';
  for (let i = 0; i < 150; i++) {
    const x = 5 + rnd() * 21, y = FLOOR + rnd() * 6.6, r = 0.08 + rnd() * 0.2;
    stones += `<ellipse cx="${x.toFixed(2)}" cy="${(-y).toFixed(2)}" rx="${r.toFixed(2)}" ry="${(r * 0.7).toFixed(2)}" fill="${rnd() > 0.5 ? '#d99a5c' : '#7d4029'}" fill-opacity=".6"/>`;
  }
  const strata = [2.4, 1.2, 0, -1.2, -2.3].map((y, i) => `<path d="${line(sample(4, 27, 0.25, x => y + 0.2 * Math.sin(x * 1.1 + i)))}" fill="none" stroke="#8a4a30" stroke-opacity=".5" stroke-width=".14"/>`).join('');
  const plates = STEEL.map(plate).join(''), hazard = [[-18, -15.5, -1.7], [-15.5, -11.5, -0.4], [-11.5, -9, -1.7]].map(stripes).join('');
  const earth = EARTH.map(area).join('');
  return svg(VIEW, 48, `<path d="${earth}" fill="#b4713f"/><g clip-path="url(#earth)">${strata}${stones}<path d="${earth}" fill="none" stroke="#f3c878" stroke-width=".5"/></g><path d="${earth}" fill="none" stroke="#5b3021" stroke-width=".12"/>${plates}${hazard}`,
    `<clipPath id="earth"><path d="${earth}"/></clipPath><linearGradient id="steel" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#8fb3aa"/><stop offset=".5" stop-color="#5c827d"/><stop offset="1" stop-color="#3b565a"/></linearGradient>`);
}

/** The yard borrows the desert's background; it only adds the arrow over the next goal. */
export const backgrounds = () => [
  ['Marker', [-1, 1, 2, 2], 64, '<path d="M-.36 -.85H.36V-.05H.8L0 .85L-.8 -.05H-.36Z" fill="#ffc94d" stroke="#3a2a1c" stroke-width=".13" stroke-linejoin="round"/><path d="M-.2 -.7V.05" stroke="#fff3c4" stroke-width=".13" stroke-linecap="round"/>'],
];
