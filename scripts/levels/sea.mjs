// Level 2, Sea: a giant kraken holds a ship that it broke in two. Three coral reefs with many peaks stand in the water,
// hollow with branching tunnels. The tide floods the low ones. Bow, stern and tentacles are the ways between the reefs.
import { area, band, fills, line, n, path, place, pt, random, sample, smooth, svg, terraces } from './lib.mjs';

export const VIEW = [-48, 13.5, 96, 27]; // left, top, width, height in world units: the arena bounds
export const BEDROCK = 'rgb(48,44,56)';

const LANDS = [
  terraces([[-46.4, -44.9, -1.5], [-44.6, -43.2, -0.1], [-42.9, -41.6, 1.3], [-41.4, -40, 2.7], [-39.8, -38.7, 1.4], [-38.4, -35.6, 0.1, 0], [-35.3, -34.2, 1.5], [-33.9, -32.8, 2.9], [-32.5, -31.4, 4.3], [-31.1, -29.5, 5.7, 5.8],
    [-29.2, -28.1, 4.4], [-27.8, -26.7, 3], [-26.5, -24.4, 1.5, 1.3], [-24.1, -23, -0.1], [-22.8, -21.6, -1.6]], [[-46, -16], [-46.4, -10], [-45.4, -7], [-46.8, -4]], [[-21.2, -3], [-21.7, -4.4], [-22.2, -7.4], [-21.4, -10.5], [-21.8, -16]], 3),
  terraces([[-10.2, -8.7, -4.3], [-8.4, -7, -2.9], [-6.7, -5.4, -1.4], [-5.1, -3.5, 0], [-3.2, -2, -1.2], [-1.7, 1.3, -2.4, -2.3], [1.6, 2.7, -1], [3, 4, 0.4], [4.2, 5.8, 1.8], [6.1, 7.2, 0.4], [7.4, 8.4, -1], [8.6, 9.6, -2.4]],
    [[-9.6, -16], [-10, -10.6], [-9, -8.4], [-10.6, -6]], [[9.8, -3.6], [9.2, -5.4], [9.9, -8], [9.2, -11], [9.6, -16]], 8),
  terraces([[21.7, 23.2, -2], [23.5, 24.7, -0.6], [25, 26.8, 0.8], [27.1, 28.2, -0.6], [28.5, 32, -2, -2.1], [32.3, 33.4, -0.7], [33.7, 34.8, 0.7], [35.1, 36.6, 2.1], [36.9, 37.9, 0.8], [38.2, 40.7, -0.4], [41, 42, 1], [42.3, 43.3, 2.4], [43.6, 44.6, 3.8], [44.9, 46.3, 5.1]],
    [[22.2, -16], [21.8, -10.4], [23, -8], [21.9, -6], [21.6, -3.6]], [[46.8, 3.2], [46, 0.6], [47, -2], [45.8, -6], [46.6, -10], [46, -16]], 5),
];
const CAVES = [
  [[-39.6, 1.9], [-37, -0.5], [-33.4, -3], [-29.6, -4.4], [-26, -4.6], [-20.4, -5.3]],
  [[-33.4, -3], [-37, -5.6], [-41, -6.3], [-44, -4.8], [-48, -4]],
  [[-41, -6.3], [-36.4, -8.6], [-30.4, -8.4], [-26, -5]],
  [[-33.6, -3], [-31, -0.6], [-29.2, 0.6]],
  [[-11.6, -6.6], [-7, -5.8], [-2, -6.3], [3, -5], [6.2, -4.4], [11, -4.9]],
  [[-7, -6], [-3.8, -8.7], [1, -9], [4.4, -7.2], [6.4, -4.6]],
  [[20.5, -4.9], [25, -5.3], [28.6, -6.4], [33, -4.9], [37, -3.2], [41, -3.6], [48.4, -2.8]],
  [[28.4, -6.4], [33, -9], [38.4, -8.8], [43, -6.6], [48.4, -5.6]],
  [[36.4, -3.4], [39.6, -1.3], [42, 0]],
  [[33.2, -4.9], [31, -3.4], [28.8, -1.5]],
].map(knots => band(path(knots), 1.08, 1.08, 0.1));

// The ship, in its own frame: along the deck from the break, up from the deck.
const BOW = [[-20.9, -3.1], 21], STERN = [[10, -3.3], 6];
const rect = (a, b, low, high) => [[a, low], [b, low], [b, high], [a, high]];
const WOOD = [
  place([[0, 0], [5, 0], [10.4, 0.1], [11.2, 0.3], [12.3, 0.3], [11.6, -0.9], [9.9, -2.5], [7.6, -3.3], [0.4, -3.35], [-0.4, -2.95], [0.1, -2.6], [0.1, -0.8], [-0.4, -0.4]], ...BOW),
  place([[-0.2, 0], [6.9, 0], [6.9, 2.1], [6.7, 2.6], [11.1, 2.7], [11, 0], [11.2, -1], [10.5, -2.5], [8.5, -3.3], [0.2, -3.35], [-0.5, -3], [0.1, -2.6], [0.1, -0.8], [-0.5, -0.4]], ...STERN),
];
const HOLDS = [
  place([[-1, -0.42], [8.4, -0.42], [9, -0.9], [13, -0.9], [13, -2.8], [-1, -2.85]], ...BOW), place(rect(3.9, 6.9, -0.7, 0.4), ...BOW),
  place([[-1, -0.42], [9.8, -0.42], [12, -0.5], [12, -2.2], [9.8, -2.3], [8.3, -2.8], [-1, -2.85]], ...STERN), place(rect(1.8, 4, -0.7, 0.4), ...STERN),
  place(rect(7.2, 10.8, 0, 2.15), ...STERN), place(rect(6.4, 11.6, 0, 1.65), ...STERN),
];
const CRATES = [place(rect(4.5, 5.6, -2.9, -1.65), ...BOW), place(rect(3, 4.2, -2.9, -1.65), ...STERN), place(rect(4.7, 5.7, -0.05, 1.25), ...STERN)];
/** Iron, so nobody can cut a team off from the rest of the map. */
const KEELS = [place(rect(0.1, 8, -3.3, -2.85), ...BOW), place(rect(0.1, 8.6, -3.3, -2.85), ...STERN)];
/** Kraken arms: the whole curve, and from which knot on they are in front and solid. They cannot be destroyed. */
const ARMS = [
  { knots: [[-14, -18], [-11.4, -8], [-9.4, -1], [-9.2, 3.8], [-11.4, 6.1], [-15, 6.3], [-18.8, 4.8], [-22.8, 2.6]], solid: 3, from: 1.5, to: 0.42 },
  { knots: [[7, -18], [10.4, -8], [12.6, -1], [12.4, 3.2], [10.2, 5.4], [6.8, 5.7], [4, 4], [1.6, 2.1], [-0.2, 1.1], [-1.3, 1.1]], solid: 3, from: 1.5, to: 0.4 },
  { knots: [[34, -18], [31, -6], [29.4, 1], [29.6, 5], [32, 7.6], [35.4, 8.2], [38.8, 7.2], [42.4, 5.4]], solid: 3, from: 1.5, to: 0.45 },
].map(arm => {
  const all = path(arm.knots), start = arm.solid * 12, at = arm.from + (arm.to - arm.from) * start / (all.length - 1);
  return { all, whole: band(all, arm.from, arm.to), solid: band(all.slice(start), at, arm.to), front: all.slice(start), at, to: arm.to, from: arm.from };
});
const bedrock = x => -10.9 + 0.35 * Math.sin(x * 0.8) + 0.2 * Math.sin(x * 2.1 + 1);
const FLOOR = area([...sample(-48, 48, 1 / 8, bedrock), [48, -15], [-48, -15]]);

const all = 'x="-48" y="-13.5" width="96" height="27"', box = `maskUnits="userSpaceOnUse" ${all}`;
const shape = `<g id="shape">${fills(LANDS, '#fff')}${fills(CAVES, '#000')}</g><g id="wood">${fills(WOOD, '#fff')}${fills(HOLDS, '#000')}${fills(CRATES, '#fff')}</g>`;
const masks = `${shape}<mask id="land" ${box}><use href="#shape"/></mask><mask id="ship" ${box}><use href="#wood"/></mask>`;

/** The rules: flat colours, one pixel per cell, no smoothing. */
export const mask = () => svg(VIEW, 16, `<g shape-rendering="crispEdges"><g mask="url(#land)"><rect ${all} fill="rgb(70,150,140)"/><path d="${FLOOR}" fill="${BEDROCK}"/></g><g mask="url(#ship)"><rect ${all} fill="rgb(140,92,60)"/></g>${fills(KEELS, BEDROCK)}${fills(ARMS.map(arm => arm.solid), BEDROCK)}</g>`, masks);

const suckers = (points, from, to, colour) => points.filter((_, i) => i % 5 === 2).map(([x, y], i, list) => { const r = (from + (to - from) * i / list.length) * 0.36; return `<circle cx="${n(x)}" cy="${n(-y)}" r="${n(r)}" fill="${colour}"/><circle cx="${n(x)}" cy="${n(-y)}" r="${n(r * 0.5)}" fill="#5c2243"/>`; }).join('');

/** What the player sees on the same shape. The mask cuts the outline, so the paint may run over it. */
export function colors() {
  const rnd = random(11); let strata = '', bits = '';
  ['#58b3a0', '#3f9a90', '#4aa596', '#328480', '#3a8f88', '#2b7477', '#31807e', '#24656d', '#2a6f74', '#1f5662'].forEach((tone, i) => {
    const edge = sample(-48, 48, 0.25, x => 7 - i * 2 + 0.7 * Math.sin(x * 0.35 + i * 1.7) + 0.3 * Math.sin(x * 1.1 + i));
    strata += `<path d="${area([...edge, [48, -15], [-48, -15]])}" fill="${tone}"/><path d="${line(edge)}" fill="none" stroke="#9fe0c4" stroke-opacity=".22" stroke-width=".09"/>`;
  });
  const tints = ['#ff8d7a', '#ffb36b', '#e36f9c', '#f6d36f', '#b98be0'];
  for (let i = 0; i < 260; i++) { // Coral heads, starfish and shells grown into the rock.
    const x = -47 + rnd() * 94, y = 6 - rnd() * 16, r = 0.16 + rnd() * 0.34, tint = tints[Math.floor(rnd() * 5)], kind = i % 4;
    if (kind === 0) bits += `<g transform="translate(${n(x)} ${n(-y)}) scale(${n(r * 2.4)})" fill="none" stroke="${tint}" stroke-width=".22" stroke-linecap="round"><path d="M0 .7V-.6M0 .2L-.5 -.3V-.7M0 0L.5 -.5M-.5 -.3L-.85 -.4"/></g>`;
    else if (kind === 1) bits += `<circle cx="${n(x)}" cy="${n(-y)}" r="${n(r)}" fill="${tint}" fill-opacity=".85"/><path d="M${n(x - r * 0.7)} ${n(-y)}q${n(r * 0.35)} ${n(-r * 0.6)} ${n(r * 0.7)} 0t${n(r * 0.7)} 0" fill="none" stroke="#fff" stroke-opacity=".5" stroke-width=".05"/>`;
    else if (kind === 2) bits += `<path d="${area(Array.from({ length: 10 }, (_, k) => [x + Math.cos(k * Math.PI / 5 + i) * r * (k % 2 ? 0.42 : 1), y + Math.sin(k * Math.PI / 5 + i) * r * (k % 2 ? 0.42 : 1)]))}" fill="${tint}"/>`;
    else bits += `<circle cx="${n(x)}" cy="${n(-y)}" r="${n(r * 0.8)}" fill="#123f4c" fill-opacity=".45"/>`;
  }
  let floor = ''; for (let x = -48; x < 48; x += 1.2) for (let row = 0; row < 3; row++) { const at = x + row * 0.6, y = bedrock(at) - 0.5 - row; floor += `<circle cx="${n(at)}" cy="${n(-y)}" r=".68" fill="${rnd() > 0.5 ? '#3d4a63' : '#334058'}" stroke="#1d2638" stroke-width=".1"/>`; }
  const planks = ([at, angle], length, top) => `<g transform="translate(${at[0]} ${-at[1]}) rotate(${-angle})"><rect x="-1" y="${-top}" width="${length + 2}" height="${top + 4}" fill="#8b5a39"/>${Array.from({ length: 12 }, (_, i) => `<path d="M-1 ${n(-top + i * 0.55)}H${length + 2}" stroke="#573321" stroke-width=".09"/><path d="M-1 ${n(-top + i * 0.55 + 0.1)}H${length + 2}" stroke="#b98352" stroke-opacity=".6" stroke-width=".06"/>`).join('')}${Array.from({ length: 30 }, () => { const u = rnd() * length, v = Math.floor(rnd() * 11) * 0.55 - top; return `<path d="M${n(u)} ${n(v)}v.55" stroke="#573321" stroke-width=".08"/><circle cx="${n(u + 0.14)}" cy="${n(v + 0.27)}" r=".05" fill="#3c2317"/>`; }).join('')}<path d="M-1 .14H${length + 2}" stroke="#d8a468" stroke-width=".28"/></g>`;
  const crate = points => `<path d="${area(points)}" fill="#c08a4c" stroke="#57361f" stroke-width=".14"/><path d="${line([points[0], points[2]])}${line([points[1], points[3]])}" stroke="#57361f" stroke-width=".1"/>`;
  const lower = (id, dy) => `<mask id="${id}" ${box}><use href="#shape" transform="translate(0 ${dy})"/></mask>`;
  const layer = (id, fill) => `<g mask="url(#${id})"><rect ${all} fill="${fill}"/></g>`;
  const arm = ({ solid, front, at, to }, i) => `<path d="${line(solid)}" fill="url(#arm${i})" stroke="#4a1533" stroke-width=".26"/><path d="${line(front.map(([x, y]) => [x, y + 0.3 * at]))}" fill="none" stroke="#f08aa6" stroke-opacity=".4" stroke-width=".22"/>${suckers(front.slice(8), at * 0.95, to, '#f3b1bd')}`;
  return svg(VIEW, 48, `<rect ${all} fill="#3a8f88"/><g mask="url(#land)"><rect ${all} fill="#fff2cf"/>${layer('s1', '#f2d29a')}${layer('s2', '#8fd0a8')}${layer('s3', '#23666c')}<g mask="url(#s4)">${strata}${bits}<path d="${FLOOR}" fill="#2a3349"/>${floor}</g></g>
    <g mask="url(#ship)">${planks(BOW, 13, 1)}<g clip-path="url(#right)">${planks(STERN, 12, 3)}</g>${CRATES.map(crate).join('')}<path d="${WOOD.map(area).join('')}${HOLDS.map(area).join('')}" fill="none" stroke="#472817" stroke-width=".2"/></g>${KEELS.map(points => `<path d="${area(points)}" fill="#5c6b78" stroke="#232d38" stroke-width=".1"/>`).join('')}${ARMS.map((a, i) => arm(a, i)).join('')}`,
  `${masks}${lower('s1', 0.08)}${lower('s2', 0.26)}${lower('s3', 0.5)}${lower('s4', 0.62)}<clipPath id="right"><rect x="9" y="-14" width="14" height="28"/></clipPath>${ARMS.map(({ front }, i) => `<linearGradient id="arm${i}" gradientUnits="userSpaceOnUse" x1="${front[0][0]}" y1="${-front[0][1]}" x2="${front[10][0]}" y2="${-front[10][1]}"><stop offset="0" stop-color="#6a3358"/><stop offset="1" stop-color="#b03c66"/></linearGradient>`).join('')}`);
}

/** Background layers, far to near: [name, world view, pixels per unit, body, defs]. */
export function backgrounds() {
  const cloud = `<g fill="#3d4f68"><ellipse rx="3.6" ry=".7"/><ellipse cx="-1.4" cy="-.55" rx="1.5" ry=".9"/><ellipse cx=".6" cy="-.75" rx="1.7" ry="1.05"/><ellipse cx="2.2" cy="-.3" rx="1.1" ry=".65"/></g><path d="M-3 .1Q0 .75 3 .1" stroke="#5d7490" stroke-width=".2" fill="none"/>`;
  const swell = (y, height, phase) => x => y + height * Math.sin(x * 0.42 + phase) + height * 0.4 * Math.sin(x * 1.05 + phase * 2);
  const sheet = (wave, fill, foam) => `<path d="${area([...sample(-70, 70, 0.4, wave), [70, -32], [-70, -32]])}" fill="${fill}"/><path d="${line(sample(-70, 70, 0.4, x => wave(x) - 0.06))}" fill="none" stroke="${foam}" stroke-width=".16"/>`;
  const wreck = (x, y, s, turn) => `<g transform="translate(${x} ${n(-y)}) rotate(${turn}) scale(${s})" fill="none" stroke="#51697f" stroke-linecap="round"><path d="M-6 0Q-5 3.4 0 3.6T7 -.8L5.6 -.4H-4.6Z" fill="#51697f"/><path d="M-2 0V-8.4M2.4 0V-6.6" stroke-width=".4"/><path d="M-4.2 -6.4H.4M-3.8 -4H0M.8 -4.8H4.2" stroke-width=".24"/><path d="M-2 -8.2L-6 0M-2 -8.2L2.4 -6.4L6.4 -.6" stroke-width=".09"/><path d="M-3.9 -6.2Q-3.2 -5 -3.6 -4.2L-.4 -4.4Q-.9 -5.4 .1 -6.2Z" fill="#6d859a" stroke="none"/></g>`;
  const rocks = [[-58, 5], [-39, 3.4], [-6, 2.8], [33, 4.6], [57, 3.6]].map(([x, h]) => `<path d="${area([[x - 4.4, -6], [x - 2.6, h * 0.3 - 4], [x - 1.8, h * 0.8 - 4], [x - 0.6, h - 3.4], [x + 0.6, h * 0.7 - 4], [x + 1.6, h * 0.8 - 4], [x + 3, h * 0.1 - 4], [x + 5, -6]])}" fill="#4a6279"/>`).join('');
  const tower = `<path d="M15.2 3.2L16.2 -8.4H18.8L19.8 3.2Z" fill="#7d93a5"/><path d="M15.6 -1.2L15.9 -4H19.1L19.4 -1.2ZM16.1 -6.4L16.3 -8.4H18.7L18.9 -6.4Z" fill="#9c5560"/><rect x="15.8" y="-9" width="3.4" height=".6" fill="#33475c"/><rect x="16.6" y="-10.6" width="1.8" height="1.7" fill="#ffe9a0"/><path d="M16.2 -10.6L17.5 -12L18.8 -10.6Z" fill="#33475c"/><path d="${area([[10, -7], [13, -3.2], [17.5, -2.6], [22, -3.4], [26, -7]])}" fill="#405870"/>`;
  // Behind the terrain: cave walls, masts and the far parts of the arms.
  const mast = ([at, angle], u, height, yard) => { const [[x, y], [a, b], [c, d], [e, f]] = place([[u, 0], [u, height], [u - yard, height * 0.72], [u + yard, height * 0.72]], at, angle); return `<path d="M${pt(x, y)}L${pt(a, b)}" stroke="#5b3b2a" stroke-width=".46"/><path d="M${pt(c, d)}L${pt(e, f)}" stroke="#5b3b2a" stroke-width=".3"/><path d="M${pt(a, b)}L${pt(...place([[u - 4, 0]], at, angle)[0])}M${pt(a, b)}L${pt(...place([[u + 4, 0]], at, angle)[0])}" stroke="#3a2a26" stroke-width=".08"/><path d="M${pt(c, d)}Q${pt((c + e) / 2, d - 1.8)} ${pt((c + 2 * e) / 3, f - 3.4)}L${pt(c + 0.5, d - 2.6)}Z" fill="#a9b3a8" fill-opacity=".85"/>`; };
  const scenery = `<g clip-path="url(#hill)"><g clip-path="url(#caves)"><rect x="-48" y="-14" width="96" height="30" fill="#143843"/><path d="${line(sample(-48, 48, 0.5, x => -5 + Math.sin(x)))}" fill="none" stroke="#1d4c57" stroke-width="3"/></g></g><path d="${HOLDS.slice(0, 5).map(area).join('')}" fill="#3a2419"/><g stroke-linecap="round">${mast(BOW, 7.4, 8.6, 2.6)}${mast(STERN, 1.2, 9.4, 2.8)}</g>${ARMS.map(a => `<path d="${area(a.whole)}" fill="#6a3358" stroke="#3b1731" stroke-width=".26"/>${suckers(a.all, a.from, a.to, '#a86a86')}`).join('')}`;
  const tide = swell(-11.9, 0.16, 0.4);
  const water = `<path d="${area([...sample(-70, 70, 0.25, tide), [70, -44], [-70, -44]])}" fill="url(#deep)"/><path d="${line(sample(-70, 70, 0.25, x => tide(x) - 0.06))}" fill="none" stroke="#d9fbf4" stroke-width=".15"/>${[1, 2, 3].map(i => `<path d="${line(sample(-70, 70, 0.25, x => tide(x * 0.8 + i * 4) - i * 0.8))}" fill="none" stroke="#a5e6e6" stroke-opacity=".3" stroke-width=".09"/>`).join('')}`;
  return [
    ['Sky', [-66, 34, 132, 68], 8, '<rect x="-66" y="-34" width="132" height="68" fill="url(#sky)"/>', '<linearGradient id="sky" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#263a54"/><stop offset=".4" stop-color="#4c7089"/><stop offset=".62" stop-color="#a9c9b8"/><stop offset="1" stop-color="#6fa3a6"/></linearGradient>'],
    ['Cloud', [-4, 2, 8, 3], 32, cloud],
    ['Beam', [-40, 6, 80, 12], 12, `<path d="M0 0L40 -5V5ZM0 0L-40 -5V5Z" fill="url(#beam)"/>`, '<radialGradient id="beam" gradientUnits="userSpaceOnUse" cx="0" cy="0" r="40"><stop offset="0" stop-color="#fff0b0" stop-opacity=".7"/><stop offset=".5" stop-color="#fff0b0" stop-opacity=".22"/><stop offset=".95" stop-color="#fff0b0" stop-opacity="0"/></radialGradient>'],
    ['Horizon', [-66, 14, 132, 42], 20, `${rocks}${tower}${wreck(-25, -1.6, 0.8, -8)}${wreck(44, -2.2, 0.65, 12)}`],
    ['FarWaves', [-70, 0, 140, 32], 16, `${sheet(swell(-4.4, 0.3, 0), '#4d8193', '#9cc9cc')}`],
    ['NearWaves', [-70, -4, 140, 28], 16, `${sheet(swell(-7.4, 0.45, 2), '#2f6a80', '#8fd0d2')}`],
    ['Scenery', [-48, 13.5, 96, 32], 24, scenery, `<clipPath id="hill"><path d="${LANDS.map(area).join('')}"/></clipPath><clipPath id="caves">${CAVES.map(points => `<path d="${area(points)}"/>`).join('')}</clipPath>`],
    ['Water', [-70, -11, 140, 30], 20, water, '<linearGradient id="deep" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#3fa9b8" stop-opacity=".78"/><stop offset=".25" stop-color="#1d6f8c" stop-opacity=".93"/><stop offset="1" stop-color="#0d3550"/></linearGradient>'],
  ];
}
