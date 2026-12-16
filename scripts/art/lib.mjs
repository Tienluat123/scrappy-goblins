// Shared drawing helpers. Every shape gets the same dark outline so all art reads as one set.
export const INK = '#2a1f2b';
// Team accents are drawn twice: as this dark neutral in the body atlas, and as white in the accent atlas Unity tints.
export const ACCENT_BASE = '#6d6672';
const ACCENT_SHADE = '#a8a8a8';

export const r = n => Math.round(n * 100) / 100;

/**
 * One drawing, several layers. 'scene' has everything, 'body' leaves the headgear out, 'mask' is white on headgear only.
 * 'accent' and 'gearAccent' keep just the team accents of the body or the headgear; the rest is black, so a filter can cut them out.
 */
export class Pen {
  constructor(mode = 'scene') { this.mode = mode; this.inGear = false; }

  /** Marks shapes as headgear, which a shop hat replaces. */
  gear(draw) {
    if (this.mode === 'body' || this.mode === 'accent') return '';
    this.inGear = true;
    const art = draw();
    this.inGear = false;
    return art;
  }

  color(c) {
    if (c === 'none') return 'none';
    const team = c === 'TEAM' || c === 'TEAM_SHADE';
    if (this.mode === 'scene' || this.mode === 'body') return team ? (c === 'TEAM' ? ACCENT_BASE : '#4d4753') : c;
    if (this.mode === 'mask') return this.inGear ? '#ffffff' : '#000000';
    if (!team || this.inGear !== (this.mode === 'gearAccent')) return '#000000';
    return c === 'TEAM' ? '#ffffff' : ACCENT_SHADE;
  }

  path(d, fill, width = 2.6, stroke = INK) {
    const line = width > 0 ? ` stroke="${this.color(stroke)}" stroke-width="${width}" stroke-linejoin="round" stroke-linecap="round"` : '';
    return `<path d="${d}" fill="${this.color(fill)}"${line}/>`;
  }

  ellipse(x, y, rx, ry, fill, width = 2.6, rot = 0) {
    const line = width > 0 ? ` stroke="${this.color(INK)}" stroke-width="${width}"` : '';
    const turn = rot ? ` transform="rotate(${r(rot)} ${r(x)} ${r(y)})"` : '';
    return `<ellipse cx="${r(x)}" cy="${r(y)}" rx="${r(rx)}" ry="${r(ry)}" fill="${this.color(fill)}"${line}${turn}/>`;
  }

  rect(x, y, w, h, fill, round = 2, width = 2.6) {
    const line = width > 0 ? ` stroke="${this.color(INK)}" stroke-width="${width}"` : '';
    return `<rect x="${r(x)}" y="${r(y)}" width="${r(w)}" height="${r(h)}" rx="${round}" fill="${this.color(fill)}"${line}/>`;
  }

  line(d, color = INK, width = 2) {
    return `<path d="${d}" fill="none" stroke="${this.color(color)}" stroke-width="${width}" stroke-linecap="round" stroke-linejoin="round"/>`;
  }

  /** An outlined tube: limbs, hoses, handles. */
  tube(d, color, width, outline = 2.6) {
    return this.line(d, INK, width + outline * 2) + this.line(d, color, width);
  }
}

export const group = (content, transform, extra = '') => `<g transform="${transform}"${extra}>${content}</g>`;

export const svg = (w, h, content, defs = '', viewBox = `0 0 ${w} ${h}`) =>
  `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="${viewBox}">${defs ? `<defs>${defs}</defs>` : ''}${content}</svg>`;

/** Alpha = red + alpha - 1: white accents stay, black art and transparent pixels drop out. */
export const ACCENT_FILTER = `<filter id="accent" x="0" y="0" width="100%" height="100%" filterUnits="userSpaceOnUse" color-interpolation-filters="sRGB"><feColorMatrix type="matrix" values="0 0 0 0 1  0 0 0 0 1  0 0 0 0 1  1 0 0 1 -1"/></filter>`;

/** Undoes the double antialiasing of an edge that is cut by a mask drawn from the same shape. */
export const MASK_EDGE_FILTER = '<filter id="edge" x="0" y="0" width="100%" height="100%" filterUnits="userSpaceOnUse"><feComponentTransfer><feFuncA type="gamma" amplitude="1" exponent="0.5" offset="0"/></feComponentTransfer></filter>';

const DEG = Math.PI / 180;
const times = ([a, b, c, d, e, f], [g, h, i, j, k, l]) => [a * g + c * h, b * g + d * h, a * i + c * j, b * i + d * j, a * k + c * l + e, b * k + d * l + f];
const matrices = {
  translate: (x, y) => [1, 0, 0, 1, x, y],
  scale: (x, y) => [x, 0, 0, y, 0, 0],
  rotate: (deg, x = 0, y = 0) => times(times([1, 0, 0, 1, x, y], [Math.cos(deg * DEG), Math.sin(deg * DEG), -Math.sin(deg * DEG), Math.cos(deg * DEG), 0, 0]), [1, 0, 0, 1, -x, -y]),
};
/** Steps like ['rotate', 10, 0, 12], usable both as an SVG transform and to find where a point ends up. */
export const attribute = steps => steps.map(([name, ...args]) => `${name}(${args.map(r).join(' ')})`).join(' ');
export const place = (steps, [x, y]) => {
  const [a, b, c, d, e, f] = steps.map(([name, ...args]) => matrices[name](...args)).reduce(times);
  return { x: a * x + c * y + e, y: b * x + d * y + f, deg: Math.atan2(b, a) / DEG };
};
