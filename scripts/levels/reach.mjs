// Draws where a goblin can get on foot from one start: node reach.mjs <TerrainShape.png> <x> <y> <out.png>
// Green can be reached without digging. Uses the walking and jumping limits of core rules 4.2.4, so it is only an estimate.
import { execFileSync } from 'node:child_process';

const [file, startX, startY, out] = process.argv.slice(2), W = 1536, H = 432, WIDE = 12, TALL = 19;
const pixels = execFileSync('ffmpeg', ['-v', 'error', '-i', file, '-f', 'rawvideo', '-pix_fmt', 'rgba', '-'], { maxBuffer: 1 << 28 });
const solid = (x, y) => x >= 0 && x < W && y >= 0 && y < H && pixels[((H - 1 - y) * W + x) * 4 + 3] > 127; // y up
const sum = new Int32Array((W + 1) * (H + 1));
for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) sum[(y + 1) * (W + 1) + x + 1] = sum[y * (W + 1) + x + 1] + sum[(y + 1) * (W + 1) + x] - sum[y * (W + 1) + x] + solid(x, y);
const clamp = (v, max) => Math.max(0, Math.min(max, v));
/** The body stands on cell y, its left side at x. The lower corners are round, so they do not catch on slopes. */
const fits = (x, y) => [[0, 5, WIDE, TALL], [3, 1, WIDE - 3, 5], [5, 0, WIDE - 5, 1]].every(([a, b, c, d]) => {
  const [l, r, lo, hi] = [clamp(x + a, W), clamp(x + c, W), clamp(y + b, H), clamp(y + d, H)];
  return sum[hi * (W + 1) + r] - sum[lo * (W + 1) + r] - sum[hi * (W + 1) + l] + sum[lo * (W + 1) + l] === 0;
});
const seen = new Uint8Array(W * H), queue = [];
const land = (x, y) => { while (y > 0 && fits(x, y - 1)) { y--; } if (y > 8 && x >= 0 && x < W && !seen[y * W + x]) { seen[y * W + x] = 1; queue.push([x, y]); } };
land(Math.round((+startX + 48) * 16) - 6, Math.round((+startY + 13.5) * 16) - 9);
while (queue.length) {
  const [x, y] = queue.pop();
  for (const side of [-1, 1]) {
    if (fits(x + side, y)) land(x + side, y); else if (fits(x + side, y + 1)) land(x + side, y + 1);
    for (const turn of [0, 12, 20, 27]) for (const speed of [3, 1.4]) { // Jump, then steer sideways from this height on.
      let px = x, py = y, vy = 5.8, steering = turn === 0;
      for (let t = 0; t < 120; t++) {
        vy -= 9.81 / 50; const ny = py + vy / 50 * 16; if (ny - y >= turn || vy < 0) steering = true;
        if (fits(Math.round(px), Math.round(ny))) py = ny; else if (vy <= 0) break; else vy = 0;
        if (steering) { const nx = px + side * speed / 50 * 16; if (fits(Math.round(nx), Math.round(py))) px = nx; }
        if (py < 4 || px < 0 || px > W) break;
      }
      if (py >= 4) land(Math.round(px), Math.round(py));
    }
  }
}
const image = Buffer.from(pixels); let count = 0;
for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) if (seen[y * W + x]) { count++; for (let dy = 0; dy < 5; dy++) for (let dx = 4; dx < 8; dx++) { const i = ((H - 1 - Math.min(H - 1, y + dy)) * W + Math.min(W - 1, x + dx)) * 4; image[i] = 60; image[i + 1] = 255; image[i + 2] = 60; image[i + 3] = 255; } }
execFileSync('ffmpeg', ['-v', 'error', '-y', '-f', 'rawvideo', '-pix_fmt', 'rgba', '-s', `${W}x${H}`, '-i', '-', out], { input: image });
console.log(`${count} places to stand`);
