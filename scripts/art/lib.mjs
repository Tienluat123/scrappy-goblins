// Drawing helpers for bosses, weapons and items. The heroes have their own in rig.mjs.
export const INK = '#2a1f2b';
// Team accents are drawn twice: as this dark neutral in the body atlas, and as white in the accent atlas Unity tints.
export const ACCENT_BASE = '#6d6672';

export const r = n => Math.round(n * 100) / 100;

/** Outlined shapes for bosses, weapons and items. */
export class Pen {
  color(c) {
    return { TEAM: ACCENT_BASE, TEAM_SHADE: '#4d4753' }[c] ?? c;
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
