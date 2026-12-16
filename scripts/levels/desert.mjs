// Level 1, Desert: a giant robot lies buried in quicksand. Its hand, head and rib cage are the ways between three blocks
// of sandstone with stepped peaks and branching tunnels. The steel cannot be destroyed.
// Not symmetric: the validator compares how far each team has to go instead.
import { area, band, blob, curve, fills, line, n, path, pt, random, sample, smooth, svg, terraces } from './lib.mjs';

export const VIEW = [-48, 13.5, 96, 27]; // left, top, width, height in world units: the arena bounds
export const BEDROCK = 'rgb(48,44,56)';

const LANDS = [
  terraces([[-46.9, -44.6, -2.4, -2.3], [-44.3, -42.8, -0.8], [-42.5, -39.6, 0.7, 0.6], [-39.3, -38.2, 2.1], [-37.9, -36.9, 3.6], [-36.6, -35.7, 5], [-35.4, -32.4, 6.4, 6.5], [-32.1, -31.2, 5], [-30.9, -29.4, 3.6], [-29.1, -28.2, 2.1], [-27.9, -27, 0.7], [-26.7, -23.4, -0.8, -0.9]],
    [[-45.6, -16], [-46, -10.6], [-45, -7.6], [-47, -4.4]], [[-23.1, -2.4], [-24.7, -4.6], [-23.8, -7.6], [-24.8, -10.6], [-24.4, -16]], 6),
  terraces([[-10.6, -9.3, -3.4], [-9, -7.9, -2], [-7.6, -6.2, -0.6], [-5.9, -4.6, -2.2], [-4, 5, -3.6], [6.4, 8.2, -3.1], [8.5, 10.3, -4.4]], [[-9.8, -16], [-9.4, -11], [-10.9, -8], [-9.8, -5.4]], [[10.6, -5.6], [9.6, -8], [10.6, -11], [10, -16]], 2),
  terraces([[25, 28.9, -2.5], [29.2, 30, -1.1], [30.3, 31.4, 0.4], [31.6, 32.4, -1], [32.7, 35.4, -2.4, -2.3], [35.7, 36.7, -0.9], [37, 38, 0.5], [38.3, 39.2, 1.9], [39.5, 40.4, 3.3], [40.7, 43.4, 4.7, 4.6], [43.7, 44.6, 3.2], [44.9, 46.8, 1.8]],
    [[25.6, -16], [26, -11], [24.8, -8.4], [25.8, -5]], [[47, 0.4], [45.6, -1.6], [46.8, -4], [45.6, -8], [46.4, -11], [45.8, -16]], 7),
];
const CAVES = [
  [[-48.5, -5.6], [-43, -4.7], [-38, -5.8], [-32, -4.7], [-27, -5.4], [-22.6, -5.8]],
  [[-42.6, 1.9], [-39.6, -0.3], [-35.4, -1.4], [-31.4, -0.9], [-27.6, 1.7]],
  [[-36, -1.4], [-32.6, -3], [-29, -5]],
  [[-43, -4.8], [-39.4, -7.4], [-34, -8.9], [-29.6, -8], [-26, -5.6]],
  [[-12, -6.7], [-6.6, -7.6], [-1, -9.3], [4.8, -9.4], [8.4, -7.6], [11.6, -6.6]],
  [[23.6, -6.6], [29, -5.6], [34, -6.4], [40, -5.4], [48.4, -5.8]],
  [[28.6, -5.8], [33, -8.8], [38.6, -8.8], [43, -5.8]],
  [[33.2, -1.9], [36, -3.7], [39.4, -5.2]],
  [[38, -4.8], [41, -2.4], [43.6, -0.4], [47, 1.6]],
].map(knots => band(path(knots), 1.12, 1.12, 0.1));
/** Floating islands: [x, y, half width, depth]. */
const ISLANDS = [[-13, 1.7, 1.8, 0.9], [9.6, -0.6, 1.5, 0.9], [13.7, 0.9, 1.6, 0.6], [19.2, 2.3, 2, 1.2]];
const island = ([x, y, half, depth], i) => smooth([[-1, -0.1], [-0.55, 0.06], [0.1, 0.1], [0.6, 0.02], [1, -0.14], [0.8, -0.55], [0.4, -0.75 - 0.1 * (i % 3)], [0.1 - 0.2 * (i % 2), -1], [-0.35, -0.8], [-0.75, -0.5]].map(([u, v]) => [x + u * half, y + (v > 0.15 ? v : v > -0.2 ? v * 1.4 : v * depth)]));
const ISLES = ISLANDS.map((isle, i) => island(isle, i));
/** Steel, so nobody can cut a team off: [x, y] of both ends on top. This one is the floor of the rib cage. */
const GIRDERS = [[[10.2, -7.5], [25.6, -7.5]]];
const SPINE = path([[10, -4.6], [13.4, -2.4], [17.8, -1.5], [22, -1.9], [25.5, -2.98]]);
const RIBS = [12.6, 15.2, 17.8, 20.4, 23];
// The hand: a wrist out of the sand, four fingers as steps and the thumb as a bridge.
const FINGERS = [[-21, -0.7], [-19.5, 0.7], [-18, 1.6], [-16.5, 0.1]];
const THUMB = path([[-16, -2.2], [-13.6, -1.8], [-10.2, -3.7]]);
const HAND = [[[-21.2, -2], [-15.8, -2], [-15.6, -3.8], [-17, -5], [-17.2, -16], [-20.2, -16], [-20.2, -5], [-21.4, -4]], ...FINGERS.map(([x, y]) => [[x - 0.66, -2.6], [x - 0.7, y - 0.25], [x - 0.45, y], [x + 0.45, y], [x + 0.7, y - 0.25], [x + 0.66, -2.6]])];
const STEEL = [...HAND, band(THUMB, 0.5, 0.36), band(SPINE, 0.42)];
const girder = ([[a, p], [b, q]]) => area([[a, p], [b, q], [b, q - 0.5], [a, p - 0.5]]);
const bedrock = x => -10.7 + 0.45 * Math.sin(x * 0.7) + 0.25 * Math.sin(x * 1.9 + 1);
const FLOOR = area([...sample(-48, 48, 1 / 8, bedrock), [48, -15], [-48, -15]]);
const HEAD = 4.7, crown = curve([[0, -3.3], [5.2, -5.75]]), TILT = 'translate(1.2 3) rotate(9) scale(1.35) translate(0 -5.8)';
const SKULL = area([...sample(-HEAD, HEAD, 1 / 16, x => crown(Math.abs(x))), [4.75, -6.4], [4.3, -7.9], [3.1, -9.1], [-3.1, -9.1], [-4.3, -7.9], [-4.75, -6.4]]);

const box = 'maskUnits="userSpaceOnUse" x="-48" y="-13.5" width="96" height="27"';
const shape = `<g id="shape">${LANDS.map(l => `<path d="${area(l)}" fill="#fff"/>`).join('')}${CAVES.map(c => `<path d="${area(c)}" fill="#000"/>`).join('')}${fills(ISLES, '#fff')}</g>`;
const land = `${shape}<mask id="land" ${box}><use href="#shape"/></mask>`;

/** The rules: flat colours, one pixel per cell, no smoothing. */
export const mask = () => svg(VIEW, 16, `<g shape-rendering="crispEdges"><g mask="url(#land)"><rect x="-48" y="-13.5" width="96" height="27" fill="rgb(214,164,96)"/><path d="${FLOOR}" fill="${BEDROCK}"/></g><path d="${SKULL}" transform="${TILT}" fill="${BEDROCK}"/>${GIRDERS.map(g => `<path d="${girder(g)}" fill="${BEDROCK}"/>`).join('')}${fills(STEEL, BEDROCK)}</g>`, land);

const gear = (x, y, r, teeth, fill, hole = 0.4) => {
  let d = ''; for (let i = 0; i < teeth * 4; i++) { const a = i / (teeth * 4) * Math.PI * 2 + 0.2, q = i % 4 < 2 ? r : r * 0.78; d += `${i ? 'L' : 'M'}${pt(x + Math.cos(a) * q, y + Math.sin(a) * q)}`; }
  return `<path d="${d}Z" fill="${fill}" stroke="#4d2c22" stroke-width=".07"/><circle cx="${n(x)}" cy="${n(-y)}" r="${n(r * hole)}" fill="#6d3f2a"/>`;
};
const bone = (x, y, a, s) => `<g transform="translate(${n(x)} ${n(-y)}) rotate(${a}) scale(${s})" fill="#f2e2bd" stroke="#a5764a" stroke-width=".07"><path d="M-.8 -.12Q-1.15 -.45 -1.2 -.08Q-1.45 .1 -1.15 .25Q-1 .5 -.75 .13L.75 .13Q1 .5 1.15 .25Q1.45 .1 1.2 -.08Q1.15 -.45 .8 -.12Z"/></g>`;

/** What the player sees on the same shape. The mask cuts the outline, so the paint may run over it. */
export function colors() {
  const rnd = random(7), all = 'x="-48" y="-13.5" width="96" height="27"'; let strata = '', bits = '', grains = '';
  const tones = ['#ecbb6e', '#dd9d55', '#e9b465', '#d6914d', '#e2a35a', '#c67b42', '#d98f50', '#b5683b', '#c87945', '#9f5835', '#b3643c', '#8d4b31', '#9f5835', '#7d4029'];
  tones.forEach((tone, i) => {
    const wave = x => 7.5 - i * 1.5 + 0.5 * Math.sin(x * 0.3 + i * 1.9) + 0.16 * Math.sin(x * 1.3 + i) - 0.03 * x;
    const edge = sample(-48, 48, 0.25, wave);
    strata += `<path d="${area([...edge, [48, -15], [-48, -15]])}" fill="${tone}"/><path d="${line(edge)}" fill="none" stroke="${i % 2 ? '#f6cd85' : '#7d4029'}" stroke-opacity=".35" stroke-width="${i % 3 ? 0.06 : 0.11}"/>`;
  });
  for (let i = 0; i < 520; i++) {
    const x = -47 + rnd() * 94, y = 6 - rnd() * 17, r = 0.08 + rnd() * 0.22;
    grains += `<path d="${blob([[x - r, y], [x - r * 0.4, y + r * 0.8], [x + r * 0.9, y + r * 0.5], [x + r, y - r * 0.5], [x - r * 0.2, y - r * 0.8]])}" fill="${rnd() > 0.5 ? '#f3c781' : '#8a4a30'}" fill-opacity=".55"/>`;
  }
  for (const [x, y, r, t, c] of [[-33.6, 4, 1.3, 11, '#b98a5c'], [-35.4, 0.2, 0.7, 8, '#8f9a94'], [-42.3, -8, 1.35, 11, '#8f9a94'], [-34.5, -7.6, 1.5, 12, '#b98a5c'], [-29, -5, 0.9, 9, '#c9743f'], [-5, -1.2, 0.8, 9, '#8f9a94'], [-7, -6.6, 1.3, 11, '#c9743f'], [29.6, -4.2, 0.9, 9, '#b98a5c'], [37.6, 0.6, 1.2, 10, '#8f9a94'], [43.7, 0.5, 0.7, 8, '#c9743f'], [36.6, -7.4, 1.3, 11, '#b98a5c'], [42.6, -6.6, 1, 9, '#8f9a94']]) bits += gear(x, y, r, t, c);
  for (const [x, y, a, s] of [[-38.8, 5, -12, 0.8], [-44.2, -0.6, 70, 0.7], [-38.5, -7.4, 24, 0.9], [-29.2, -8.9, -15, 0.9], [-8.4, -3.9, 20, 0.6], [6.6, -5.2, -12, 0.6], [-5, -9.4, 14, 0.8], [29.4, -8.6, -18, 0.9], [35.9, 3.2, 15, 0.7], [40.4, -5.6, -20, 0.8], [43.8, -9, 30, 0.7]]) bits += bone(x, y, a, s);
  const pipe = (d, colour) => `<path d="${d}" stroke="#4d2c22" stroke-width=".62"/><path d="${d}" stroke="${colour}" stroke-width=".42"/>`;
  bits += `<g fill="none" stroke-linecap="round">${pipe('M-41 9.2h3.2v-1.6h2', '#6f8f8a')}${pipe('M30.6 7.2h3v2.2h2.2', '#b4653c')}</g>`;

  const plates = `<path d="${SKULL}" fill="url(#metal)"/><g clip-path="url(#skull)"><path d="M-5 5.1Q0 2.2 5 5.1L5 5.75Q0 2.85 -5 5.75Z" fill="#e2a63c"/><path d="M-5 5.1Q0 2.2 5 5.1M-5 5.75Q0 2.85 5 5.75" fill="none" stroke="#2c3a3e" stroke-width=".1"/>
    <path d="M0 3V9.4M-3.1 4.6L-2.8 9.2M3.1 4.6L2.8 9.2" stroke="#2c3a3e" stroke-width=".09" fill="none"/>
    ${[-1.75, 1.75].map(x => `<circle cx="${x}" cy="6.35" r="1.02" fill="#23292e"/><circle cx="${x}" cy="6.35" r=".82" fill="#7a2f1c"/><circle cx="${x}" cy="6.35" r=".6" fill="url(#eye)"/><circle cx="${x - 0.2}" cy="6.12" r=".15" fill="#fff6d2"/>`).join('')}
    <rect x="-1.9" y="7.85" width="3.8" height=".85" rx=".2" fill="#23292e"/>${[-1.5, -0.9, -0.3, 0.3, 0.9, 1.5].map(x => `<rect x="${x - 0.2}" y="7.95" width=".4" height=".65" fill="#8aa19c"/>`).join('')}
    <path d="M-4.9 7.2Q-3.9 6.4 -3.5 7.6T-2.4 8.8V10H-5ZM4.9 7Q4.1 6.6 3.6 7.7T2.6 8.9V10H5Z" fill="#b5552c" fill-opacity=".75"/>
    ${[[-4.1, 5.4], [-2.2, 4.2], [0, 3.72], [2.2, 4.2], [4.1, 5.4], [-3.6, 6.4], [3.6, 6.4], [-2.4, 8.9], [2.4, 8.9]].map(([x, y]) => `<circle cx="${x}" cy="${y}" r=".11" fill="#d7e4dc" stroke="#2c3a3e" stroke-width=".05"/>`).join('')}
    <path d="${line(sample(-HEAD, HEAD, 1 / 8, x => crown(Math.abs(x)) - 0.1))}" fill="none" stroke="#d9efe6" stroke-width=".2" stroke-opacity=".8"/></g><path d="${SKULL}" fill="none" stroke="#1f2a2e" stroke-width=".16"/>`;
  const beam = ([[a, p], [b, q]]) => {
    const length = Math.hypot(b - a, q - p), count = Math.round(length / 0.62), step = length / count;
    return `<g transform="translate(${a} ${n(-p)}) rotate(${n(Math.atan2(p - q, b - a) * 180 / Math.PI)})"><rect width="${n(length)}" height=".5" fill="#39464d"/><path d="${Array.from({ length: count }, (_, i) => `M${n(i * step)} .44L${n((i + 0.5) * step)} .08L${n((i + 1) * step)} .44`).join('')}" fill="none" stroke="#e2a63c" stroke-width=".09"/><path d="M0 .07H${n(length)}M0 .44H${n(length)}" stroke="#f0bd55" stroke-width=".13"/><rect width="${n(length)}" height=".5" fill="none" stroke="#1f2a2e" stroke-width=".07"/>${[0.2, length - 0.2].map(x => `<rect x="${n(x - 0.2)}" width=".4" height=".5" fill="#b5552c" stroke="#1f2a2e" stroke-width=".05"/><circle cx="${n(x)}" cy=".25" r=".08" fill="#f2d9a0"/>`).join('')}</g>`;
  };
  const bolt = (x, y, r = 0.1) => `<circle cx="${n(x)}" cy="${n(-y)}" r="${r}" fill="#d7e4dc" stroke="#2c3a3e" stroke-width=".05"/>`;
  const edge = 'stroke="#1f2a2e" stroke-width=".16"';
  const robot = `<path d="${area(HAND[0])}" fill="url(#steel)" ${edge}/><path d="${area([[-20.2, -6], [-17.1, -6], [-17.1, -7], [-20.2, -7]])}" fill="#e2a63c" ${edge}/>${FINGERS.map(([x, y], i) => `<path d="${area(HAND[i + 1])}" fill="url(#steel)" ${edge}/><path d="M${n(x - 0.66)} ${n(-y + 1.1)}h1.32M${n(x - 0.66)} ${n(-y + 1.3)}h1.32" stroke="#2c3a3e" stroke-width=".1"/><path d="M${n(x - 0.4)} ${n(-y + 0.14)}h.8" stroke="#d9efe6" stroke-width=".14"/>${bolt(x, y - 0.65)}`).join('')}<path d="${area(STEEL[5])}" fill="url(#steel)" ${edge}/>${bolt(-15, -2.4)}${bolt(-12, -2.7)}<circle cx="-18.6" cy="3.4" r=".8" fill="#23292e"/><circle cx="-18.6" cy="3.4" r=".5" fill="url(#eye)"/>
    <path d="${area(STEEL[6])}" fill="#39464d" ${edge}/>${SPINE.filter((_, i) => i % 4 === 2).map(([x, y]) => `<rect x="${n(x - 0.5)}" y="${n(-y - 0.44)}" width="1" height=".86" rx=".2" fill="#86aaa3" ${edge}/><path d="M${n(x - 0.3)} ${n(-y - 0.22)}h.6" stroke="#d9efe6" stroke-width=".12"/>`).join('')}`;
  const stones = random(21); let floor = '';
  for (let x = -48; x < 48; x += 1.1) for (let row = 0; row < 3; row++) { const at = x + row * 0.5, y = bedrock(at) - 0.45 - row * 0.95; floor += `<path d="${blob([[at - 0.7, y], [at - 0.5, y + 0.6 + stones() * 0.2], [at + 0.35, y + 0.65], [at + 0.75, y + 0.2], [at + 0.2, y - 0.6], [at - 0.5, y - 0.5]])}" fill="${stones() > 0.5 ? '#5b5468' : '#4a4457'}" stroke="#2a2634" stroke-width=".09"/>`; }

  // Sand lies wherever the ground faces up: each layer is the ground itself, moved down a little.
  const lower = (id, dy, wavy) => `<mask id="${id}" ${box}><use href="#shape" transform="translate(0 ${dy})"${wavy ? ' filter="url(#drip)"' : ''}/></mask>`;
  const layer = (id, fill) => `<g mask="url(#${id})"><rect ${all} fill="${fill}"/></g>`;
  const ground = `${strata}${grains}${bits}<path d="${FLOOR}" fill="#3a3545"/>${floor}`;
  return svg(VIEW, 48, `<rect ${all} fill="#c67b42"/><g mask="url(#land)"><rect ${all} fill="#fffbe0"/>${layer('s1', '#ffe7ae')}${layer('s2', '#f3c878')}${layer('s3', '#a65f39')}<g mask="url(#s4)">${ground}</g></g><g transform="${TILT}">${plates}</g>${GIRDERS.map(beam).join('')}${robot}<rect ${all} filter="url(#grain)" opacity=".16"/>`,
    `${land}${lower('s1', 0.07)}${lower('s2', 0.22)}${lower('s3', 0.55, true)}${lower('s4', 0.7, true)}<clipPath id="skull"><path d="${SKULL}"/></clipPath>
    <linearGradient id="steel" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stop-color="#a5c8be"/><stop offset=".55" stop-color="#628c86"/><stop offset="1" stop-color="#3b565a"/></linearGradient><linearGradient id="metal" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#9cc0b6"/><stop offset=".5" stop-color="#5f8983"/><stop offset="1" stop-color="#3b565a"/></linearGradient>
    <radialGradient id="eye"><stop offset="0" stop-color="#ffe98a"/><stop offset="1" stop-color="#ff8a2b"/></radialGradient>
    <filter id="drip" filterUnits="userSpaceOnUse" x="-48" y="-13.5" width="96" height="27"><feTurbulence type="fractalNoise" baseFrequency="1.1 .01" numOctaves="2" seed="3"/><feDisplacementMap in="SourceGraphic" scale="1.1" xChannelSelector="A" yChannelSelector="R"/></filter>
    <filter id="grain" x="0" y="0" width="1" height="1"><feTurbulence type="fractalNoise" baseFrequency="3.2" numOctaves="2" seed="4"/><feColorMatrix values="0 0 0 0 .3  0 0 0 0 .15  0 0 0 0 .08  0 0 0 2.2 -1"/></filter>`);
}

/** Background layers, far to near: [name, world size, pixels per unit, body, defs]. */
export function backgrounds() {
  const cloud = (x, y, s) => `<g transform="translate(${x} ${y}) scale(${s})" fill="#fff8e6"><ellipse cx="0" cy="0" rx="3.4" ry=".62"/><ellipse cx="-1.1" cy="-.5" rx="1.3" ry=".8"/><ellipse cx=".7" cy="-.65" rx="1.5" ry="1"/><ellipse cx="2" cy="-.25" rx="1" ry=".6"/></g>`;
  const sky = `<rect x="-66" y="-34" width="132" height="68" fill="url(#sky)"/>`;
  const sun = '<circle r="11" fill="url(#halo)"/><circle r="2.5" fill="#fffbe2"/>';
  const mesa = (x, w, h, tone, dark) => `<path d="${area([[x - w * 0.72, -10], [x - w * 0.56, h * 0.3 - 3], [x - w * 0.46, h * 0.36 - 3], [x - w * 0.42, h - 3.3], [x - w * 0.3, h - 3], [x + w * 0.2, h - 3.1], [x + w * 0.38, h - 3.6], [x + w * 0.44, h * 0.42 - 3], [x + w * 0.6, h * 0.3 - 3], [x + w * 0.8, -10]])}" fill="${tone}"/><path d="${area([[x + w * 0.05, h - 3.05], [x + w * 0.38, h - 3.6], [x + w * 0.44, h * 0.42 - 3], [x + w * 0.6, h * 0.3 - 3], [x + w * 0.8, -10], [x + w * 0.2, -10]])}" fill="${dark}"/><path d="M${pt(x - w * 0.42, h * 0.8 - 3)}L${pt(x + w * 0.42, h * 0.74 - 3)}M${pt(x - w * 0.44, h * 0.58 - 3)}L${pt(x + w * 0.43, h * 0.54 - 3)}" stroke="#fff0cf" stroke-opacity=".35" stroke-width=".25"/>`;
  const far = `${mesa(-28, 7, 6.5, '#dcc4c4', '#cfb3b8')}${mesa(-9, 4.5, 4, '#e3cdca', '#d6bcbf')}${mesa(10, 7.5, 5.5, '#dcc4c4', '#cfb3b8')}${mesa(26, 5, 8, '#e0c9c7', '#d3b8bc')}${mesa(-17, 3, 8.5, '#d8bec0', '#cbadb4')}${mesa(17, 3, 4, '#e3cdca', '#d6bcbf')}${mesa(-39, 4, 4.5, '#e3cdca', '#d6bcbf')}${mesa(-46, 6, 7.5, '#dcc4c4', '#cfb3b8')}${mesa(36, 6.5, 5, '#e3cdca', '#d6bcbf')}${mesa(46, 4.5, 7, '#dcc4c4', '#cfb3b8')}${mesa(-57, 5, 5.5, '#e3cdca', '#d6bcbf')}${mesa(57, 7, 5.5, '#dcc4c4', '#cfb3b8')}<path d="${area([...sample(-66, 66, 0.5, x => -4.2 + 0.8 * Math.sin(x * 0.2) + 0.3 * Math.sin(x * 0.55)), [66, -29], [-66, -29]])}" fill="#f3d6b6"/>`;
  // Scrap towers stand around the robot.
  const metal = '#a9a3b4', deep = '#8f8aa0';
  const tower = (x, h) => `<path d="M${pt(x - 1.3, -9)}L${pt(x - 0.5, h)}L${pt(x + 0.5, h)}L${pt(x + 1.3, -9)}" fill="none" stroke="${deep}" stroke-width=".3"/>${Array.from({ length: 6 }, (_, i) => { const a = -7 + i * (h + 7) / 6, w = 1.2 - i * 0.13; return `<path d="M${pt(x - w, a)}L${pt(x + w - 0.1, a + 1.7)}M${pt(x + w, a)}L${pt(x - w + 0.1, a + 1.7)}" stroke="${deep}" stroke-width=".16"/>`; }).join('')}<rect x="${n(x - 1.4)}" y="${n(-h - 1.3)}" width="2.8" height="1.4" rx=".3" fill="${metal}"/><path d="M${pt(x, h + 1.2)}v-1.8" stroke="${deep}" stroke-width=".14"/><circle cx="${x}" cy="${n(-h - 3.1)}" r=".22" fill="#e2705a"/>`;
  const ruins = `<g transform="translate(0 1.9) scale(.68)">${tower(-36, 4.5)}${tower(37, 2.5)}${tower(4, 1)}${tower(-56, 2)}${tower(58, 5)}${tower(-80, 4)}${tower(82, 2)}</g><path d="${area([...sample(-66, 66, 0.5, x => -5.6 + 1.1 * Math.sin(x * 0.28 + 1) + 0.5 * Math.sin(x * 0.7)), [66, -29], [-66, -29]])}" fill="#efc594"/><path d="${line(sample(-66, 66, 0.5, x => -5.7 + 1.1 * Math.sin(x * 0.28 + 1) + 0.5 * Math.sin(x * 0.7)))}" fill="none" stroke="#f9d7a0" stroke-width=".3"/>`;
  const cactus = (x, y, s) => `<g transform="translate(${x} ${n(-y)}) scale(${s})" fill="none" stroke-linecap="round" stroke-linejoin="round"><path d="M0 .6V-3.4M0 -1.2H-1.1V-2.4M0 -.7H1V-2" stroke="#7c9a6c" stroke-width=".72"/><path d="M-.12 .4V-3.3M-1.2 -1.4V-2.3M.9 -1V-1.9" stroke="#a9c08a" stroke-width=".16"/></g>`;
  const ridge = x => -8.2 + 1.3 * Math.sin(x * 0.22 + 2.2) + 0.45 * Math.sin(x * 0.63);
  const dunes = `${[[-25, 1], [-19.5, 0.75], [-4, 0.9], [5.5, 0.7], [17, 1.05], [23, 0.75], [-41, 0.9], [-35, 0.7], [33, 0.8], [43, 1], [-52, 1], [54, 0.8]].map(([x, s]) => cactus(x, ridge(x) + 0.2, s)).join('')}<path d="${area([...sample(-66, 66, 0.5, ridge), [66, -29], [-66, -29]])}" fill="#e0a262"/><path d="${line(sample(-66, 66, 0.5, x => ridge(x) - 0.1))}" fill="none" stroke="#f6cf91" stroke-width=".35"/>${[1, 2, 3, 4].map(i => `<path d="${line(sample(-66, 66, 0.5, x => ridge(x + i) - i * 1.5))}" fill="none" stroke="#c98850" stroke-opacity=".5" stroke-width=".16"/>`).join('')}`;
  // In front of everything: the quicksand that swallows goblins. The land stands in it, so its foot is never seen.
  const tide = x => -11.9 + 0.14 * Math.sin(x * 0.9) + 0.07 * Math.sin(x * 2.3 + 1);
  const eddy = (x, y, r) => [1, 0.66, 0.33].map(k => `<ellipse cx="${x}" cy="${n(-y)}" rx="${n(r * k)}" ry="${n(r * k * 0.24)}" fill="none" stroke="#a8663a" stroke-opacity=".55" stroke-width=".07"/>`).join('');
  const quicksand = `<path d="${area([...sample(-66, 66, 0.25, tide), [66, -29], [-66, -29]])}" fill="url(#quick)"/><path d="${line(sample(-66, 66, 0.25, x => tide(x) - 0.05))}" fill="none" stroke="#ffe9b4" stroke-width=".13"/>${[1, 2, 3, 4].map(i => `<path d="${line(sample(-66, 66, 0.25, x => tide(x * 0.8 + i * 3) - i * 0.5))}" fill="none" stroke="#b9743f" stroke-opacity=".4" stroke-width=".08"/>`).join('')}${[[-11.7, -12.7, 1.5], [11.8, -12.8, 1.5], [-17.5, -12.9, 1.8], [18, -12.8, 1.8], [-47, -12.6, 1.2], [47.2, -12.7, 1.2], [-36, -13, 1.3], [36, -13, 1.3], [1, -13, 1.4]].map(e => eddy(...e)).join('')}`;
  const spineAt = x => SPINE.reduce((a, b) => Math.abs(b[0] - x) < Math.abs(a[0] - x) ? b : a, SPINE[0])[1];
  const cage = RIBS.map((x, i) => { const y = spineAt(x), d = `M${pt(x, y)}C${pt(x - 2, y - 1.4)} ${pt(x - 2.2, -6)} ${pt(x - 0.6, -7.6)}`; return `<path d="${d}" stroke="#4b4038" stroke-width=".95"/><path d="${d}" stroke="#8d8a7c" stroke-width=".66"/><path d="${d}" stroke="#b9b7a4" stroke-width=".16" transform="translate(-.12 0)"/>`; }).join('');
  const scenery = `<g clip-path="url(#hill)"><g clip-path="url(#caves)"><rect x="-48" y="-14" width="96" height="30" fill="#5f3526"/><path d="${[0, 1, 2, 3, 4, 5].map(i => line(sample(-48, 48, 0.5, x => 2 - i * 2.2 + 0.4 * Math.sin(x * 0.4 + i)))).join('')}" fill="none" stroke="#7a4630" stroke-width=".5"/></g></g><g fill="none" stroke-linecap="round">${cage}</g><circle cx="17.6" cy="4.5" r="1.1" fill="#4b4038"/><circle cx="17.6" cy="4.5" r=".75" fill="#ff8a2b"/><circle cx="17.6" cy="4.5" r=".4" fill="#ffe98a"/>`;
  return [
    ['Scenery', [-48, 13.5, 96, 32], 24, scenery, `<clipPath id="hill"><path d="${LANDS.map(area).join('')}"/></clipPath><clipPath id="caves">${CAVES.map(points => `<path d="${area(points)}"/>`).join('')}</clipPath>`],
    ['Sky', [-66, 34, 132, 68], 8, sky, '<linearGradient id="sky" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#4fb4d8"/><stop offset=".45" stop-color="#a5dbe0"/><stop offset=".68" stop-color="#fbe6bd"/><stop offset="1" stop-color="#f6cf98"/></linearGradient>'],
    // The sun and the clouds are their own pictures because SkyDrift moves them.
    ['Sun', [-11, 11, 22, 22], 16, sun, '<radialGradient id="halo"><stop offset=".2" stop-color="#fff3bf" stop-opacity=".8"/><stop offset="1" stop-color="#fff3bf" stop-opacity="0"/></radialGradient>'],
    ['Cloud', [-4, 2, 8, 3], 32, cloud(0, 0, 1)],
    ['Mesas', [-66, 12, 132, 40], 20, far],
    ['Ruins', [-66, 12, 132, 40], 20, ruins],
    ['Dunes', [-66, 2, 132, 32], 20, dunes],
    ['Quicksand', [-66, -11, 132, 18], 24, quicksand, '<linearGradient id="quick" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#eebd72"/><stop offset=".35" stop-color="#cf8f4e"/><stop offset="1" stop-color="#8d5230"/></linearGradient>'],
  ];
}
