// Match HUD: control icons in a +-32 box and the 9-slice slot of the weapon bar.
import { INK, Pen, group } from './lib.mjs';

const pen = new Pen();
const CREAM = '#fff1d6', GOLD = '#ffc74a', TEAL = '#6ecfc2', RED = '#ee6b5b', STEEL = '#b9c6c1', BROWN = '#b87a45';
const bar = (y, w = 40) => pen.rect(-w / 2, y - 4.5, w, 9, CREAM, 4.5, 3);

// The windsock: four rings, mouth to tail. Each spans x -20..20, so the next one hangs from its right edge.
const SOCK = [25, 21, 17, 13], SOCK_ENDS = [21, 17, 13, 9];
const sockRing = (from, to, fill) => pen.path(`M-20 ${-from}L20 ${-to}Q25 0 20 ${to}L-20 ${from}Q-15 0 -20 ${-from}Z`, fill, 4)
  + pen.line(`M-13 ${-from * 0.55}L13 ${-to * 0.55}`, '#ffffff66', 4);

export const HUD_ICONS = [
  ['HudMenu', bar(-14) + bar(0) + bar(14)],
  ['HudMinus', bar(0)],
  ['HudPlus', pen.path('M-5 -20H5V-5H20V5H5V20H-5V5H-20V-5H-5Z', CREAM, 3)],
  ['HudMap', pen.path('M-24 -15L-8 -21V15L-24 21Z', CREAM, 3) + pen.path('M-8 -21L8 -15V21L-8 15Z', TEAL, 3)
    + pen.path('M8 -15L24 -21V15L8 21Z', CREAM, 3) + pen.ellipse(15, -4, 4, 4, RED, 2.4)],
  ['HudFollow', pen.line('M0 -26V-14M0 14V26M-26 0H-14M14 0H26', INK, 11) + pen.ellipse(0, 0, 16, 16, 'none', 11)
    + pen.line('M0 -26V-14M0 14V26M-26 0H-14M14 0H26', CREAM, 5) + `<circle r="16" fill="none" stroke="${CREAM}" stroke-width="5"/>`
    + pen.ellipse(0, 0, 5, 5, GOLD, 2.6)],
  ['HudBackpack', pen.tube('M-9 -17V-22Q-9 -27 0 -27Q9 -27 9 -22V-17', BROWN, 5) + pen.rect(-21, -18, 42, 44, BROWN, 11, 3)
    + pen.path('M-21 -6Q-21 -18 -10 -18H10Q21 -18 21 -6V0H-21Z', '#d79a5c', 3) + pen.rect(-13, 7, 26, 14, '#d79a5c', 4, 2.8)
    + pen.rect(-5, -5, 10, 10, GOLD, 2.5, 2.6)],
  ['HudCraft', group(pen.rect(-4.5, -12, 9, 40, BROWN, 3, 3) + pen.path('M-19 -26H12L22 -18L12 -9H-19Z', STEEL, 3)
    + pen.rect(-19, -26, 8, 17, '#8ba19c', 1.5, 2.6), 'rotate(35)')],
  ['HudHealth', pen.path('M0 24C-30 4 -28 -20 -13 -21C-6 -21.5 -2 -17 0 -12C2 -17 6 -21.5 13 -21C28 -20 30 4 0 24Z', RED, 3.4)
    + pen.line('M-16 -9Q-15 -14 -10 -14.5', '#ffc2b6', 4)],
  ['HudEnergy', pen.path('M6 -28L-18 5H-3L-7 28L18 -7H3Z', GOLD, 3.6)],
  // Sits on the portrait of a goblin that has ended its turn.
  ['HudDone', pen.tube('M-17 1L-5 13L18 -13', '#a3cc55', 9, 5)],
  ...SOCK.map((half, i) => ['HudSock' + (i + 1), sockRing(half, SOCK_ENDS[i], i % 2 ? CREAM : RED)]),
];

const slot = (rim, fill) => pen.rect(2, 2, 60, 60, rim, 12, 4) + pen.rect(8, 8, 48, 48, fill, 7, 0);
// A bar is a 9-slice track with a fill inside it. The fill is grey, so Unity tints it; its shading is that of the buttons.
export const HUD_BARS = [
  ['Bar', 48, 40, pen.rect(2, 2, 44, 36, '#8ba19c', 10, 4) + pen.rect(7, 7, 34, 26, '#1b1220', 6, 0)],
  ['Bar_Fill', 32, 26, pen.rect(0, 0, 32, 26, '#9c9c9c', 5, 0) + pen.rect(0, 0, 32, 19, '#e9e9e9', 5, 0) + pen.rect(4, 3, 24, 4, '#ffffff', 2, 0)],
];
export const HUD_SLOTS = [
  ['Slot', slot('#8ba19c', '#2f2338')],
  ['Slot_On', slot(GOLD, '#6b4a1f')],
  ['Slot_Done', slot('#7fa63f', '#2f3a24')],
];
