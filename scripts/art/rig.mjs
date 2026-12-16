// Joints, limbs and layers shared by the four heroes.
// Drawing units: 128 per world unit. The goblin faces right, its feet stand on (128, 249); y grows downwards, angles turn clockwise.
import { ACCENT_BASE } from './lib.mjs';

export const INK = '#33202a';
/** Cool shadow tint, for parts on the far side. */
export const SHADE = '#3b2348';
const BOUNCE = '#f09a4a';
const DEG = Math.PI / 180;
const round = v => Math.round(v * 100) / 100;
const rgb = hex => [1, 3, 5].map(i => Number.parseInt(hex.slice(i, i + 2), 16));
export const mix = (a, b, t) =>
  '#' +
  rgb(a)
    .map((v, i) =>
      Math.round(v + (rgb(b)[i] - v) * t)
        .toString(16)
        .padStart(2, '0'),
    )
    .join('');

// 2D transforms as SVG matrices
const times = ([a, b, c, d, e, f], [g, h, i, j, k, l]) => [a * g + c * h, b * g + d * h, a * i + c * j, b * i + d * j, a * k + c * l + e, b * k + d * l + f];
export const chain = (...steps) => steps.reduce((all, step) => times(all, step), [1, 0, 0, 1, 0, 0]);
export const move = (x, y) => [1, 0, 0, 1, x, y];
export const turn = (deg, x = 0, y = 0) => chain(move(x, y), [Math.cos(deg * DEG), Math.sin(deg * DEG), -Math.sin(deg * DEG), Math.cos(deg * DEG), 0, 0], move(-x, -y));
export const scale = (sx, sy, x = 0, y = 0) => chain(move(x, y), [sx, 0, 0, sy, 0, 0], move(-x, -y));
/** Slides everything sideways by its height above y: cloth and hair. */
export const skew = (k, y) => chain(move(0, y), [1, 0, k, 1, 0, 0], move(0, -y));
const on = ([a, b, c, d, e, f], [x, y]) => [a * x + c * y + e, b * x + d * y + f];

// small shapes
export const oval = (x, y, rx, ry = rx) => `M${round(x - rx)},${round(y)} A${rx},${ry} 0 1 1 ${round(x + rx)},${round(y)} A${rx},${ry} 0 1 1 ${round(x - rx)},${round(y)} Z`;
export const line = (d, color, width = 3) => `<path d="${d}" fill="none" stroke="${color}" stroke-width="${width}" stroke-linecap="round" stroke-linejoin="round"/>`;
const rivet = ([x, y, q = 3]) => `<circle cx="${x}" cy="${y}" r="${q}"/>`;
export const rivets = (...spots) => `<g fill="#dfeee4" stroke="#4a5d5c" stroke-width="2">${spots.map(spot => rivet(spot)).join('')}</g>`;

const bezier = (a, c, b, t) => [(1 - t) ** 2 * a[0] + 2 * t * (1 - t) * c[0] + t * t * b[0], (1 - t) ** 2 * a[1] + 2 * t * (1 - t) * c[1] + t * t * b[1]];

/** A limb of changing thickness along a bent line; also returns a point and direction on it. */
function limb(a, b, bend, w) {
  const m = [(a[0] + b[0]) / 2 + bend[0], (a[1] + b[1]) / 2 + bend[1]],
    L = [],
    R = [];
  const dir = t => {
    const p = bezier(a, m, b, Math.max(0, t - 0.02)),
      q = bezier(a, m, b, Math.min(1, t + 0.02)),
      l = Math.hypot(q[0] - p[0], q[1] - p[1]) || 1;
    return [(q[0] - p[0]) / l, (q[1] - p[1]) / l];
  };
  const wd = t => (t < 0.5 ? w[0] + (w[1] - w[0]) * t * 2 : w[1] + (w[2] - w[1]) * (t - 0.5) * 2);
  for (let i = 0; i <= 10; i++) {
    const t = i / 10,
      p = bezier(a, m, b, t),
      d = dir(t),
      h = wd(t) / 2;
    L.push([p[0] + d[1] * h, p[1] - d[0] * h]);
    R.unshift([p[0] - d[1] * h, p[1] + d[0] * h]);
  }
  const s = p => p.map(round).join(',');
  return {
    d:
      `M${s(L[0])} ` +
      L.slice(1)
        .map(p => 'L' + s(p))
        .join(' ') +
      ` A${round(w[2] / 2)},${round(w[2] / 2)} 0 0 1 ${s(R[0])} ` +
      R.slice(1)
        .map(p => 'L' + s(p))
        .join(' ') +
      ` A${round(w[0] / 2)},${round(w[0] / 2)} 0 0 1 ${s(L[0])} Z`,
    /** A cuff around part of the limb. */
    band: (t0, t1, x = 2) => {
      const q = t => {
          const p = bezier(a, m, b, t),
            d = dir(t),
            h = wd(t) / 2 + x;
          return [
            [p[0] + d[1] * h, p[1] - d[0] * h],
            [p[0] - d[1] * h, p[1] + d[0] * h],
          ];
        },
        [A, B] = q(t0),
        [C, F] = q(t1);
      return `M${s(A)} L${s(C)} L${s(F)} L${s(B)} Z`;
    },
  };
}

/** Light, shadow and bounce tone of a colour. 'TEAM' parts are neutral in the art and white in the accent sheet that Unity tints. */
function tones(color, mode) {
  if (mode === 'accent') return color === 'TEAM' ? ['#ffffff', '#a8a8a8', '#c4c4c4', '#000000'] : ['#000000', '#000000', '#000000', '#000000'];
  const light = color === 'TEAM' ? ACCENT_BASE : color,
    dark = mix(light, SHADE, 0.42);
  return [light, dark, mix(dark, BOUNCE, 0.5), mix(light, INK, 0.68)];
}

let clips = 0;
/** One sprite layer: flat shapes in two tones, with a single outline around the whole silhouette. */
export class Layer {
  outline = [];
  art = [];
  look = null;

  static placed(matrix, markup) {
    return matrix ? `<g transform="matrix(${matrix.map(v => Math.round(v * 1e4) / 1e4).join(' ')})">${markup}</g>` : markup;
  }

  /** lx, ly: how far the light tone is pushed off the shape; whatever it uncovers is shadow. part names what a shop skin may replace. */
  add(d, color, options = {}) {
    if (this.look?.replaces(this, options.part, d, color, options)) return;
    this.shape(d, this.look?.color(color, this) ?? color, options);
  }

  shape(d, color, { T, lx = -6, ly = -7, seam = true, flat = false, outlined = true, outlineOn = this }) {
    if (outlined) outlineOn.outline.push(Layer.placed(T, `<path d="${d}"/>`));
    this.art.push(mode => {
      const [light, dark, bounce, edge] = tones(color, mode),
        id = `shape${clips++}`;
      const shadow = flat ? '' : `<path d="${d}" fill="${bounce}"/><path d="${d}" fill="${dark}" transform="translate(-2.2 -2.6)"/>`;
      const push = flat ? '' : ` transform="translate(${lx} ${ly})"`;
      return Layer.placed(
        T,
        (seam ? `<path d="${d}" fill="none" stroke="${edge}" stroke-width="3" stroke-linejoin="round"/>` : '') +
          `<clipPath id="${id}"><path d="${d}"/></clipPath><g clip-path="url(#${id})">${shadow}<path d="${d}" fill="${light}"${push}/></g>`,
      );
    });
  }

  /** Ready-made markup on top: rivets, eyes, stitches. */
  mark(source, T, part) {
    if (this.look?.replacesMark(this, part)) return;
    const markup = this.look?.markup(source, this) ?? source;
    this.art.push(mode => Layer.placed(T, mode === 'accent' ? markup.replace(/#[0-9a-f]{6}/g, '#000000') : markup));
  }

  render(mode = 'art') {
    const outline = mode === 'art' && this.outline.length ? `<g fill="${INK}" stroke="${INK}" stroke-width="8" stroke-linejoin="round">${this.outline.join('')}</g>` : '';
    return outline + this.art.map(draw => draw(mode)).join('');
  }
}

/** Unity units from the feet, counter-clockwise degrees. The pivot is the bottom centre of the cell. */
const anchor = (x, y, deg) => ({ x: Math.round(((x - 128) / 128) * 1000) / 1000, y: Math.round(((256 - y) / 128) * 1000) / 1000, deg: Math.round(-deg * 100) / 100 + 0 });

/** A pose is offsets from this. x, y, drop move, lean and roll turn the figure; h* is the head, pk* the gear on the back; near and far are the hands, fa and fb2 the feet as [x, height, angle]. */
const BASE = {
  x: 0,
  y: 0,
  lean: 0,
  sq: 1,
  hx: 0,
  hy: 0,
  hr: 0,
  ear: 0,
  jaw: 0,
  eyes: 'open',
  brow: 0,
  look: 0,
  pack: true,
  pk: 0,
  pky: 0,
  pkx: 0,
  sway: 0,
  nrot: 0,
  roll: 0,
  drop: 0,
  grip: null,
  spin: 0,
  mag: 0,
  nb: [-8, 4],
  fb: [6, 4],
};

/** Puts a pose on a hero's joints. look is the shop skin, if any (skins.mjs). Returns drawing helpers for each part, and the four layers with their anchors. */
export function rig(pose, R, look) {
  const p = { ...BASE, ...R, ...pose },
    L = { back: new Layer(), body: new Layer(), gear: new Layer(), arm: new Layer() };
  const W = chain(move(p.x, 0), scale(0.88, 0.88, 128, 249), move(0, p.drop), turn(p.roll, 118, 232)),
    U = chain(W, move(0, p.y), turn(p.lean, ...R.hip), scale(2 - p.sq, p.sq, 128, 222)),
    H = chain(U, move(p.hx, p.hy), turn(p.hr - p.lean * 0.5, ...R.neck));
  for (const layer of Object.values(L)) layer.look = look;
  look?.wear(p, L, U, H);
  const at = q => on(W, q),
    in_ =
      (l, M) =>
      (d, c, o = {}) =>
        L[l].add(d, c, { ...o, T: o.T ? chain(M, o.T) : M }),
    mk = (l, M) => (s, T, part) => L[l].mark(s, T ? chain(M, T) : M, part);

  const leg = (hip, f, sole, w, c, bc) => {
    const ft = [f[0], 249 + f[1]],
      h = on(U, hip),
      a = at([ft[0] - 4, ft[1] - 12]);
    const l = limb(h, a, [3 + Math.max(0, -f[1] * 0.35), 0], w);
    L.body.add(l.d, c, { lx: -4, ly: -4 });
    look?.limb(L.body, l, 'leg');
    L.body.add(boot(...sole), bc, { part: 'boot', sole, T: chain(W, move(...ft), turn(f[2])), lx: -4, ly: -5 });
  };
  const far = (sh, w, c, hand) => {
    const a = on(U, sh),
      b = at(p.far),
      l = limb(
        a,
        b,
        p.fb.map(v => v * 0.9),
        w,
      );
    L.body.add(l.d, c, { lx: -3, ly: -4 });
    look?.limb(L.body, l, 'arm');
    hand(chain(W, move(...p.far)));
  };
  // The near arm is its own layer in front of the weapon. Its outline belongs to the body, so it never frames the weapon.
  const near = (sh, w, c, cuff, hc, r = 14) => {
    const a = on(U, sh),
      b = at(p.near),
      l = limb(a, b, p.nb, w),
      o = { outlineOn: L.body };
    L.arm.add(l.d, c, { ...o, lx: -5, ly: -4 });
    if (cuff) L.arm.add(l.band(0.68, 0.84, 1.5), cuff, { ...o, lx: -3, ly: -3 });
    look?.limb(L.arm, l, 'arm', o);
    const F = chain(W, move(...p.near), turn(p.nrot), scale(r / 24, r / 24, 0, 0));
    L.arm.add('M-27,-4 C-27,-20 -12,-25 4,-24 C22,-23 30,-12 29,3 C28,18 14,24 -3,23 C-19,22 -28,12 -27,-4 Z', hc, { ...o, part: 'hand', T: F, lx: -5, ly: -6 });
    L.arm.mark(line('M-11,5 l0,12 M3,6 l0,13 M15,4 l0,11', mix(hc, INK, 0.6), 5), F, 'hand');
  };
  const eye = (x, y, q, ball = () => '') =>
    (
      ({
        shut: () => line(`M${x - q},${y} Q${x},${y + q * 0.8} ${x + q},${y}`, INK, 4),
        hurt: () => line(`M${x - q},${y - q * 0.8} L${x + q * 0.7},${y + 1} L${x - q},${y + q * 0.9}`, INK, 4),
        dead: () => line(`M${x - q * 0.8},${y - q * 0.8} L${x + q * 0.8},${y + q * 0.8} M${x + q * 0.8},${y - q * 0.8} L${x - q * 0.8},${y + q * 0.8}`, INK, 4.4),
      })[p.eyes] ?? (() => ball(x, y, q) + `<circle cx="${x + 2.6}" cy="${y + 1 + p.look}" r="${q * 0.42}" fill="${INK}"/>`)
    )();
  return {
    p,
    L,
    W,
    U,
    H,
    at,
    leg,
    far,
    near,
    eye,
    t: in_('body', U),
    tm: mk('body', U),
    h: in_('body', H),
    hm: mk('body', H),
    b: in_('back', U),
    bm: mk('back', U),
    g: in_('gear', H),
    gm: mk('gear', H),
    e1: (x, y) => turn(-p.ear, x, y),
    e2: (x, y) => turn(p.ear, x, y),
    out: () => {
      look?.finish();
      return { ...L, hat: anchor(...on(H, R.hat), Math.atan2(H[1], H[0]) / DEG), grip: anchor(at(p.near)[0], at(p.near)[1] + (p.gy ?? 0), p.grip ?? -14) };
    },
  };
}
export const boot = (a, b, h = -13) => `M${-a},0 L${-a + 1},${h + 2} C${-a + 8},${h - 6} 2,${h - 6} 8,${h} C${b - 4},${h + 1} ${b},${h / 2} ${b - 1},0 Z`;
