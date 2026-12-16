// Level 3, Volcano: the lair of the robot dragon. On the left one large massif with many peaks, full of lava tubes on
// three levels; on the right a lower ridge. The spine of an older dragon bridges the lava lake between them, and rock
// islands hang over it on chains.
import { area, band, fills, line, n, path, pt, random, sample, smooth, svg, terraces } from './lib.mjs';

export const VIEW = [-48, 13.5, 96, 27]; // left, top, width, height in world units: the arena bounds
export const BEDROCK = 'rgb(48,44,56)';

const LANDS = [
  terraces([[-46.8, -45.4, -3.2], [-45.1, -43.6, -1.8], [-43.3, -41.4, -0.5], [-41.1, -38.2, -1.9, -2], [-37.9, -36.8, -0.6], [-36.5, -35.5, 0.8], [-35.2, -34.3, 2.2], [-34, -32.3, 3.6, 3.7], [-32, -30.9, 2.2], [-30.6, -26.5, 0.9, 0.8],
    [-26.2, -25.3, 2.2], [-25, -24.2, 3.6], [-23.9, -23, 5], [-22.7, -21.9, 6.4], [-21.6, -20.1, 7.8], [-19.8, -18.8, 6.4], [-18.5, -17.5, 5], [-17.2, -14.9, 3.6, 3.5], [-14.6, -13.6, 2.2], [-13.3, -10.6, 0.9],
    [-10.3, -9.3, 2.3], [-9, -7.6, 3.5], [-7.3, -6.3, 2.2], [-6, -5, 0.8], [-4.7, -3.6, -0.6], [-3.3, -2, 0.7], [-1.7, 1.4, -0.7, -0.8], [1.7, 2.8, -2.2], [3.1, 4.6, -3.6]],
  [[-46, -16], [-46.8, -10.6], [-45.6, -8], [-47, -5]], [[4.8, -5], [5.6, -6.6], [4.8, -9], [6.2, -11.6], [6, -16]], 4),
  terraces([[22.4, 24, -5], [24.3, 25.4, -3.7], [25.7, 26.8, -2.3], [27.1, 28.7, -1], [29, 32.4, -2.4, -2.3], [32.7, 33.7, -1], [34, 34.9, 0.4], [35.2, 36.1, 1.8], [36.4, 37.8, 3.1], [38.1, 39, 1.8], [39.3, 42.2, 0.6, 0.5], [42.5, 43.4, 1.9], [43.7, 44.6, 3.3], [44.9, 46.4, 4.6]],
    [[21.4, -16], [22, -11.8], [20.9, -9], [22.4, -7]], [[47, 2.6], [46.2, 0], [47.1, -3], [46, -6.6], [46.8, -10.6], [46.2, -16]], 9),
];
/** Islands on chains: [x, y, half width, depth]. Together they climb from the bone bridge to the top. */
const ISLANDS = [[20.5, -1.9, 1.3, 0.7], [15.6, -0.5, 1.8, 0.6], [19.9, 0.9, 1.5, 0.9], [24.4, 2.3, 2.2, 1.8], [15.4, 2.3, 1.8, 1.2], [11.2, 3.7, 1.5, 1.2]];
const island = ([x, y, half, depth], i) => smooth([[-1, -0.1], [-0.5, 0.05], [0.2, 0.08], [1, -0.12], [0.85, -0.45], [0.5, -0.6], [0.35, -0.95], [0.05 - 0.2 * (i % 2), -1.1], [-0.2, -0.7], [-0.5, -0.85], [-0.8, -0.45]].map(([u, v]) => [x + u * half, y + (v > -0.2 ? v : v * depth)]));
const ROCKS = ISLANDS.map((isle, i) => island(isle, i));
const CAVES = [
  [[-48.6, -5.8], [-43, -5.2], [-38, -6.2], [-32, -5.2], [-26, -6.2], [-20, -5.4], [-14, -6.2], [-8, -5.2], [-2, -5.4], [6.4, -6.9]], // Through the whole massif.
  [[-26.9, 1.9], [-25, -0.4], [-21.6, -1.3], [-17.6, -1.1], [-14.6, 0.3], [-12.2, 1.9]], // Under the main peak, from valley to valley.
  [[-21.8, -1.3], [-25, -3.4], [-28.6, -5.6]],
  [[-38, -6.2], [-35, -8.6], [-29, -9.6], [-22, -9.4], [-17, -8.4], [-13.4, -6.2]], // The deepest tube, just above the lava.
  [[-17, -6], [-13.6, -4.6], [-10.4, -2.6], [-7.6, -1.2]],
  [[-43, -5.2], [-40, -3.4], [-36.6, -2.6], [-33.6, -1.4]],
  [[20.4, -8.6], [25.5, -7.4], [31, -8.6], [36.5, -7], [42, -7.8], [48.4, -6.4]],
  [[30.4, -1.6], [33, -3.6], [36.6, -4], [40, -3], [43.4, -1.6]],
  [[33.6, -3.8], [31, -5.6], [28, -7.6]],
  [[39.6, -3.2], [42.6, -5], [45.2, -6.8]],
].map(knots => band(path(knots), 1.15, 1.15, 0.12));
const SPINE = path([[3.6, -4.4], [8, -3.2], [13, -2.9], [18, -3.9], [23.4, -5.9]]);
/** The bone bridge cannot be destroyed, so the two sides always stay connected. */
const BRIDGE = band(SPINE, 0.5, 0.42);
const bedrock = x => -11.2 + 0.25 * Math.sin(x * 0.7) + 0.15 * Math.sin(x * 2.3 + 1);
const FLOOR = area([...sample(-48, 48, 1 / 8, bedrock), [48, -15], [-48, -15]]);

const all = 'x="-48" y="-13.5" width="96" height="27"', box = `maskUnits="userSpaceOnUse" ${all}`;
const shape = `<g id="shape">${fills(LANDS, '#fff')}${fills(CAVES, '#000')}${fills(ROCKS, '#fff')}</g>`;
const masks = `${shape}<mask id="land" ${box}><use href="#shape"/></mask>`;

/** The rules: flat colours, one pixel per cell, no smoothing. */
export const mask = () => svg(VIEW, 16, `<g shape-rendering="crispEdges"><g mask="url(#land)"><rect ${all} fill="rgb(96,72,84)"/><path d="${FLOOR}" fill="${BEDROCK}"/></g><path d="${area(BRIDGE)}" fill="${BEDROCK}"/></g>`, masks);

/** What the player sees on the same shape. The mask cuts the outline, so the paint may run over it. */
export function colors() {
  const rnd = random(23), tones = ['#5b4a5e', '#524258', '#63505f', '#4a3b51', '#584557']; let columns = '', veins = '', bits = '';
  for (let x = -48.5; x < 48.5;) { // Basalt: upright columns, broken at different heights.
    const width = 0.55 + rnd() * 0.5; let y = 9;
    while (y > -14) { const height = 1 + rnd() * 2.6, tone = tones[Math.floor(rnd() * 5)]; columns += `<rect x="${n(x)}" y="${n(-y)}" width="${n(width + 0.02)}" height="${n(height)}" fill="${tone}"/><path d="M${n(x + 0.07)} ${n(-y + 0.08)}v${n(height - 0.16)}" stroke="#8b7184" stroke-opacity=".55" stroke-width=".07"/><path d="M${n(x)} ${n(-y)}h${n(width)}" stroke="#2c2233" stroke-width=".1"/>`; y -= height; }
    columns += `<path d="M${n(x)} -10V15" stroke="#2c2233" stroke-width=".08"/>`; x += width;
  }
  for (let i = 0; i < 46; i++) { // Glowing cracks, more of them near the lava.
    let x = -47 + rnd() * 94, y = -11 + rnd() ** 1.8 * 13; const points = [[x, y]];
    for (let k = 0; k < 4 + rnd() * 4; k++) { x += (rnd() - 0.5) * 1.3; y += 0.25 + rnd() * 0.6; points.push([x, y]); }
    const d = line(points); veins += `<path d="${d}" stroke="#ff5a1f" stroke-opacity=".28" stroke-width=".5"/><path d="${d}" stroke="#ff8a2b" stroke-width=".15"/><path d="${d}" stroke="#ffe08a" stroke-width=".05"/>`;
  }
  for (let i = 0; i < 70; i++) { const x = -47 + rnd() * 94, y = 6 - rnd() * 16, r = 0.14 + rnd() * 0.26; bits += `<path d="${area([[x, y + r * 1.5], [x + r * 0.7, y], [x, y - r * 1.1], [x - r * 0.7, y]])}" fill="${i % 3 ? '#d8573a' : '#f2a541'}" stroke="#2c2233" stroke-width=".05"/><path d="${line([[x, y + r * 1.5], [x - r * 0.15, y], [x, y - r * 1.1]])}" stroke="#fff" stroke-opacity=".4" stroke-width=".05" fill="none"/>`; }
  let floor = ''; for (let x = -48; x < 48; x += 1.3) for (let row = 0; row < 2; row++) { const at = x + row * 0.65, y = bedrock(at) - 0.6 - row * 1.1; floor += `<path d="${area([[at - 0.7, y - 0.3], [at - 0.4, y + 0.5], [at + 0.3, y + 0.55], [at + 0.7, y - 0.1], [at + 0.2, y - 0.6], [at - 0.4, y - 0.6]])}" fill="${rnd() > 0.5 ? '#3b3040' : '#322838'}" stroke="#17111c" stroke-width=".1"/>`; }
  const lower = (id, dy) => `<mask id="${id}" ${box}><use href="#shape" transform="translate(0 ${dy})"/></mask>`;
  const layer = (id, fill) => `<g mask="url(#${id})"><rect ${all} fill="${fill}"/></g>`;
  const bones = SPINE.filter((_, i) => i % 3 === 1).map(([x, y]) => `<g transform="translate(${n(x)} ${n(-y)})"><rect x="-.5" y="-.52" width="1" height="1.02" rx=".26" fill="#e6dabd" stroke="#6b5a4c" stroke-width=".09"/><path d="M-.28 -.3H.28" stroke="#fffaf0" stroke-width=".12"/><path d="M-.3 .22H.3" stroke="#b09c80" stroke-width=".1"/></g>`).join('');
  return svg(VIEW, 48, `<rect ${all} fill="#524258"/><g mask="url(#land)"><rect ${all} fill="#f0b08a"/>${layer('s1', '#b4705f')}${layer('s2', '#7a4a52')}${layer('s3', '#33263a')}<g mask="url(#s4)">${columns}<rect ${all} fill="url(#heat)"/><g fill="none" stroke-linecap="round" stroke-linejoin="round">${veins}</g>${bits}<path d="${FLOOR}" fill="#2a2130"/>${floor}</g></g><path d="${area(BRIDGE)}" fill="#8d7b68"/>${bones}`,
    `${masks}${lower('s1', 0.08)}${lower('s2', 0.22)}${lower('s3', 0.42)}${lower('s4', 0.54)}<linearGradient id="heat" x1="0" y1="0" x2="0" y2="1"><stop offset=".5" stop-color="#ff5a1f" stop-opacity="0"/><stop offset="1" stop-color="#ff5a1f" stop-opacity=".4"/></linearGradient>`);
}

/** Background layers, far to near: [name, world view, pixels per unit, body, defs]. */
export function backgrounds() {
  const smoke = '<g fill="#3a2430"><ellipse rx="3.5" ry=".75"/><ellipse cx="-1.2" cy="-.6" rx="1.5" ry=".95"/><ellipse cx="1" cy="-.7" rx="1.6" ry="1"/></g><path d="M-3 .25Q0 .95 3 .25" stroke="#a4483a" stroke-opacity=".8" stroke-width=".2" fill="none"/>';
  const cone = (x, w, h, tone, lit) => `<path d="${area([[x - w, -12], [x - w * 0.6, h * 0.25 - 4], [x - w * 0.38, h * 0.6 - 4], [x - w * 0.16, h - 4], [x - w * 0.06, h - 4.6], [x + w * 0.07, h - 4.5], [x + w * 0.15, h - 4.1], [x + w * 0.4, h * 0.55 - 4], [x + w * 0.66, h * 0.2 - 4], [x + w, -12]])}" fill="${tone}"/><path d="M${pt(x - w * 0.04, h - 4.5)}L${pt(x - w * 0.1, h * 0.7 - 4)}L${pt(x + w * 0.02, h * 0.5 - 4)}L${pt(x - w * 0.08, h * 0.2 - 4)}L${pt(x + w * 0.04, -7)}" fill="none" stroke="${lit}" stroke-width="${n(w * 0.035)}" stroke-linejoin="round"/>`;
  const far = `<circle cx="-12" cy="-9.4" r="11" fill="url(#crater)"/>${cone(-12, 21, 13, '#5f2c3c', '#ff8a3a')}${cone(-48, 15, 8.5, '#6d3341', '#e8703a')}${cone(27, 17, 9.5, '#6d3341', '#e8703a')}${cone(55, 15, 11, '#5f2c3c', '#ff8a3a')}<path d="${area([...sample(-70, 70, 0.5, x => -5 + 0.9 * Math.sin(x * 0.4) + 0.5 * Math.abs(Math.sin(x * 1.3))), [70, -30], [-70, -30]])}" fill="#532737"/>`;
  // The lair: a gate and cranes that the robot dragon came from, in front of black needles of rock.
  const needle = (x, h, w) => `<path d="${area([[x - w, -12], [x - w * 0.5, h * 0.5 - 6], [x - w * 0.2, h - 6], [x + w * 0.1, h - 5.4], [x + w * 0.3, h * 0.6 - 6], [x + w * 0.5, h * 0.64 - 6], [x + w, -12]])}" fill="#3a1d2e"/>`;
  const crane = (x, s) => `<g transform="translate(${x} 6) scale(${s} 1)" fill="none" stroke="#40202f"><path d="M-1 4V-12M1 4V-12M-6 -10H11M0 -14L-6 -10M0 -14L11 -10M0 -14V-10" stroke-width=".4"/><path d="M-1 2L1 0L-1 -2L1 -4L-1 -6L1 -8L-1 -10" stroke-width=".22"/><path d="M9 -10V-4.4" stroke-width=".14"/><path d="M8.4 -4.4H9.6V-3.4Q9.4 -2.6 8.6 -3" stroke-width=".3"/></g><circle cx="${x}" cy="-8.2" r=".24" fill="#ff5a3a"/>`;
  const lair = `${[[-60, 9, 4], [-46, 6, 3], [-31, 10, 4.4], [-22, 5, 2.6], [-2, 7, 3], [16, 5, 3], [24, 9, 4], [38, 6, 3], [47, 10, 4], [62, 7, 4]].map(a => needle(...a)).join('')}${crane(-40, 1)}${crane(33, -1)}<path d="M-13 8V-3.4Q-13 -8.6 -7.4 -8.6T-1.8 -3.4V8Z" fill="#40202f"/><path d="M-11.6 8V-3Q-11.6 -7 -7.4 -7T-3.2 -3V8Z" fill="url(#gate)"/><path d="M-11.6 -2H-3.2M-11.6 1H-3.2M-9 -6.6V8M-5.8 -6.6V8" stroke="#40202f" stroke-width=".35"/><path d="${area([...sample(-70, 70, 0.5, x => -7 + 0.9 * Math.sin(x * 0.3 + 1) + 0.5 * Math.abs(Math.sin(x * 1.1))), [70, -30], [-70, -30]])}" fill="#2f1828"/>`;
  const chain = (x, from) => Array.from({ length: Math.ceil((25 - from) / 0.62) }, (_, i) => i % 2 ? `<rect x="${n(x - 0.08)}" y="${n(-from - i * 0.62 - 0.42)}" width=".16" height=".84" rx=".08" fill="#6f6674" stroke="#241b2b" stroke-width=".06"/>` : `<rect x="${n(x - 0.24)}" y="${n(-from - i * 0.62 - 0.42)}" width=".48" height=".84" rx=".24" fill="none" stroke="#241b2b" stroke-width=".26"/><rect x="${n(x - 0.24)}" y="${n(-from - i * 0.62 - 0.42)}" width=".48" height=".84" rx=".24" fill="none" stroke="#857b8a" stroke-width=".14"/>`).join('');
  const rib = ([x, y], i) => `<path d="M${pt(x, y - 0.2)}Q${pt(x - 1.8, y - 2.6)} ${pt(x - 0.3, y - 5 + (i % 3) * 0.5)}" fill="none" stroke="#5d4c48" stroke-width=".62" stroke-linecap="round"/><path d="M${pt(x, y - 0.2)}Q${pt(x - 1.8, y - 2.6)} ${pt(x - 0.3, y - 5 + (i % 3) * 0.5)}" fill="none" stroke="#b3a288" stroke-width=".4" stroke-linecap="round"/>`;
  const scenery = `<g clip-path="url(#hill)"><g clip-path="url(#caves)"><rect x="-48" y="-25" width="96" height="40" fill="#2a1622"/><rect x="-48" y="-25" width="96" height="40" fill="url(#under)"/></g></g>${ISLANDS.map(([x, y, half]) => chain(x - half * 0.55, y) + chain(x + half * 0.55, y)).join('')}${SPINE.filter((_, i) => i % 6 === 4).map((knot, i) => rib(knot, i)).join('')}`;
  const top = x => -12.1 + 0.12 * Math.sin(x * 0.7) + 0.06 * Math.sin(x * 2.1);
  const lava = `<path d="${area([...sample(-70, 70, 0.25, top), [70, -44], [-70, -44]])}" fill="url(#hot)"/>${[1, 2, 3].map(i => `<path d="${line(sample(-70, 70, 0.25, x => top(x * 0.7 + i * 5) - i * 0.55))}" fill="none" stroke="#ffd56b" stroke-opacity=".5" stroke-width=".1"/>`).join('')}<path d="${line(sample(-70, 70, 0.25, top))}" fill="none" stroke="#fff0a6" stroke-width=".2"/>${Array.from({ length: 26 }, (_, i) => { const x = -68 + i * 5.4 + (i % 3), y = -12.9 - (i % 4) * 0.3; return `<path d="${area([[x - 1, y], [x - 0.4, y + 0.2], [x + 0.7, y + 0.16], [x + 1.2, y - 0.05], [x + 0.3, y - 0.22], [x - 0.6, y - 0.18]])}" fill="#8a2f1d"/>`; }).join('')}`;
  return [
    ['Sky', [-66, 34, 132, 68], 8, '<rect x="-66" y="-34" width="132" height="68" fill="url(#sky)"/>', '<linearGradient id="sky" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#24152d"/><stop offset=".35" stop-color="#5a2438"/><stop offset=".6" stop-color="#c4533a"/><stop offset="1" stop-color="#f09a4a"/></linearGradient>'],
    ['Smoke', [-4, 2, 8, 3.4], 32, smoke],
    ['Cones', [-70, 22, 140, 52], 16, far, '<radialGradient id="crater"><stop offset="0" stop-color="#ffb45a" stop-opacity=".8"/><stop offset="1" stop-color="#ff7a2a" stop-opacity="0"/></radialGradient>'],
    ['Lair', [-70, 12, 140, 42], 16, lair, '<linearGradient id="gate" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#a33a2c"/><stop offset="1" stop-color="#ffb04a"/></linearGradient>'],
    ['Scenery', [-48, 25, 96, 39], 24, scenery, `<linearGradient id="under" gradientUnits="userSpaceOnUse" x1="0" y1="-2" x2="0" y2="13"><stop offset="0" stop-color="#ff6a2a" stop-opacity="0"/><stop offset="1" stop-color="#ff6a2a" stop-opacity=".55"/></linearGradient><clipPath id="hill"><path d="${LANDS.map(area).join('')}"/></clipPath><clipPath id="caves">${CAVES.map(points => `<path d="${area(points)}"/>`).join('')}</clipPath>`],
    ['Glow', [-70, -2, 140, 14], 8, '<rect x="-70" y="2" width="140" height="14" fill="url(#glow)"/>', '<linearGradient id="glow" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ff7a2a" stop-opacity="0"/><stop offset="1" stop-color="#ffb04a" stop-opacity=".55"/></linearGradient>'],
    ['Lava', [-70, -11, 140, 30], 20, lava, '<linearGradient id="hot" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#ffc24a"/><stop offset=".12" stop-color="#ff7a24"/><stop offset=".6" stop-color="#c93a1c"/><stop offset="1" stop-color="#6e1c1a"/></linearGradient>'],
  ];
}
