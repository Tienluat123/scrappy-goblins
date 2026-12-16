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
/** Open curve through all knots, for tunnels, tentacles and bones. */
export function path(knots, parts = 12) {
  const out = [], at = i => knots[Math.max(0, Math.min(knots.length - 1, i))];
  for (let i = 0; i < knots.length - 1; i++) for (let k = 0; k < parts; k++) {
    const t = k / parts, [a, b, c, d] = [at(i - 1), at(i), at(i + 1), at(i + 2)];
    out.push([0, 1].map(j => 0.5 * (2 * b[j] + (c[j] - a[j]) * t + (2 * a[j] - 5 * b[j] + 4 * c[j] - d[j]) * t * t + (3 * b[j] - a[j] - 3 * c[j] + d[j]) * t ** 3)));
  }
  return [...out, knots.at(-1)];
}
/** Outline around a dense path, from half width `from` to `to`; `rough` makes the walls uneven. */
export function band(points, from, to = from, rough = 0) {
  const left = [], right = [];
  points.forEach(([x, y], i) => {
    const a = points[Math.max(0, i - 1)], b = points[Math.min(points.length - 1, i + 1)], length = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1;
    const nx = (a[1] - b[1]) / length, ny = (b[0] - a[0]) / length, half = from + (to - from) * i / (points.length - 1);
    const up = half + rough * (Math.sin(i * 0.5) + 0.6 * Math.sin(i * 1.3 + 1)), down = half + rough * 0.4 * Math.sin(i * 0.4 + 2);
    left.push([x + nx * up, y + ny * up]); right.push([x - nx * down, y - ny * down]);
  });
  const end = points.at(-1), back = points.at(-2), angle = Math.atan2(end[1] - back[1], end[0] - back[0]); // A round tip.
  const tip = [0.3, 0, -0.3].map(turn => [end[0] + Math.cos(angle + turn * Math.PI) * to, end[1] + Math.sin(angle + turn * Math.PI) * to]);
  return [...left, ...tip, ...right.reverse()];
}
/** Mountain outline from its ledges [from x, to x, height, height at the far end], with the points of its foot around it. */
export function terraces(ledges, before, after, seed) {
  const rnd = random(seed), points = [...before];
  for (const [a, b, y, end = y] of ledges) { const tilt = (rnd() - 0.5) * 0.24; points.push([a, y - 0.12 - tilt], [(a + b) / 2, (y + end) / 2 + 0.1], [b, end - 0.08 + tilt]); }
  return smooth([...points, ...after]);
}
/** Local [along, up] points moved to `at` and turned by `angle` degrees. */
export const place = (points, [x, y], angle) => { const c = Math.cos(angle * Math.PI / 180), s = Math.sin(angle * Math.PI / 180); return points.map(([u, v]) => [x + u * c - v * s, y + u * s + v * c]); };
export const fills = (shapes, colour) => shapes.map(points => `<path d="${area(points)}" fill="${colour}"/>`).join('');
