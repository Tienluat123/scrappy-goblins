// Drawing helpers shared by the levels. World units, y up; `pt` flips y for SVG.
import { execFileSync } from 'node:child_process';

export const n = v => +v.toFixed(3);
export const pt = (x, y) => `${n(x)},${n(-y)}`;
export const line = points => `M${points.map(([x, y]) => pt(x, y)).join('L')}`;
export const area = points => `${line(points)}Z`;
export function random(seed) { let s = seed >>> 0; return () => { s = (s + 0x6d2b79f5) >>> 0; let t = Math.imul(s ^ (s >>> 15), 1 | s); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 2 ** 32; }; }
/** Smooth curve through [x, y] knots without overshoot, so a slope never gets steeper than its knots suggest by much. */
export function curve(knots) {
  return x => {
    if (x <= knots[0][0]) return knots[0][1];
    for (let i = 1; i < knots.length; i++) if (x <= knots[i][0]) { const [a, p] = knots[i - 1], [b, q] = knots[i], t = (x - a) / (b - a); return p + (q - p) * t * t * (3 - 2 * t); }
    return knots.at(-1)[1];
  };
}
export const sample = (from, to, step, f) => { const out = [], count = Math.round((to - from) / step); for (let i = 0; i <= count; i++) { const x = from + (to - from) * i / count; out.push([x, f(x)]); } return out; };
/** Rounded closed outline through the points. */
export function blob(points) {
  const mid = (a, b) => [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2];
  let d = `M${pt(...mid(points.at(-1), points[0]))}`;
  points.forEach((p, i) => { d += `Q${pt(...p)} ${pt(...mid(p, points[(i + 1) % points.length]))}`; });
  return `${d}Z`;
}
/** Dense closed outline through all points (Catmull-Rom) with a little roughness, so cliffs look eroded. */
export function smooth(points) {
  const out = [], at = i => points[(i + points.length) % points.length];
  for (let i = 0; i < points.length; i++) for (let k = 0; k < 12; k++) {
    const t = k / 12, [a, b, c, d] = [at(i - 1), at(i), at(i + 1), at(i + 2)];
    const [x, y] = [0, 1].map(j => 0.5 * (2 * b[j] + (c[j] - a[j]) * t + (2 * a[j] - 5 * b[j] + 4 * c[j] - d[j]) * t * t + (3 * b[j] - a[j] - 3 * c[j] + d[j]) * t ** 3));
    out.push([x + 0.06 * Math.sin(y * 5.3) + 0.04 * Math.sin(y * 11), y + 0.05 * Math.sin(x * 4.1)]);
  }
  return out;
}
export const svg = ([x, top, width, height], ppu, body, defs = '') => `<svg xmlns="http://www.w3.org/2000/svg" width="${width * ppu}" height="${height * ppu}" viewBox="${x} ${-top} ${width} ${height}"><defs>${defs}</defs>${body}</svg>`;
export const render = (text, file) => execFileSync('rsvg-convert', ['--unlimited', '-o', file], { input: text, maxBuffer: 1 << 28 });
