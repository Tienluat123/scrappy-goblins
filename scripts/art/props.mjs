import { Pen, r } from './lib.mjs';

// Weapons, projectiles, materials and loot. Everything is drawn around (0, 0) in a box of about +-30, facing right.
const p = new Pen();
const STEEL = '#9a9da8', STEEL_LIGHT = '#c6c9d2', STEEL_DARK = '#6c6f7a', WOOD = '#a86f3c', WOOD_LIGHT = '#c98f55', WOOD_DARK = '#7d4f2a', RUST = '#b5623a', RUST_DARK = '#8a4427', GOLD = '#f0b93a', GOLD_LIGHT = '#ffe08a', RED = '#d5483f', RUBBER = '#e0607c';

const ring = (n, fn) => Array.from({ length: n }, (_, i) => fn(i * Math.PI * 2 / n, i)).join('');
const polar = (a, d) => [r(Math.cos(a) * d), r(Math.sin(a) * d)];
const fuse = (x, y) => p.line(`M${x},${y} q1,-8 8,-8`, '#2a1f2b', 5.4) + p.line(`M${x},${y} q1,-8 8,-8`, '#d8c9a3', 2.4)
  + p.path(`M${x + 9},${y - 15} l1.8,4.4 l4.6,1.6 l-4.2,2.2 l-1,4.8 l-3,-3.8 l-4.8,0.4 l2.6,-4 l-1.8,-4.4 l4.4,1.4 Z`, '#ffd23f', 1.8);

function gear(teeth, outer, inner, color, hole) {
  let d = '';
  for (let i = 0; i < teeth; i++) {
    const a = i * Math.PI * 2 / teeth, s = Math.PI / teeth;
    for (const [da, dist] of [[-0.62 * s, inner], [-0.42 * s, outer], [0.42 * s, outer], [0.62 * s, inner]]) d += `${d ? 'L' : 'M'}${polar(a + da, dist).join(',')} `;
  }
  return p.path(`${d}Z`, color) + p.ellipse(0, 0, hole, hole, '#4c4e58', 2.2);
}

function rocket(body, dark, nose) {
  return p.path('M-18,-8 L-29,-17 L-27,-4 Z', dark) + p.path('M-18,8 L-29,17 L-27,4 Z', dark)
    + p.path('M-25,-7 Q-31,0 -25,7 Z', '#5a5c66') + p.rect(-24, -9, 34, 18, body, 3) + p.rect(-22, -6.5, 30, 4, '#ffffff55', 2, 0)
    + p.rect(-12, -9, 5, 18, dark, 0, 2) + nose;
}

const bombs = {
  ScrapBomb: () => fuse(1, -17) + p.tube('M-14,12 L-25,15 M14,11 L25,13 M14,-11 L24,-14 M-14,-11 L-24,-13', STEEL_DARK, 2.4, 1.6) + p.path('M-15,-17 L15,-18 L17,-4 L14,4 L16,18 Q0,23 -16,18 L-14,5 L-17,-5 Z', STEEL)
    + p.path('M-11,-14 L-5,-14 L-6,16 L-12,15 Z', STEEL_LIGHT, 0) + p.ellipse(0, -17.5, 15.5, 4.6, STEEL_LIGHT, 2.4)
    + p.path('M-16,-3 L16,-5 L15,4 L-15,6 Z', RED, 2.2)
    + p.line('M-3,-1 L3,2 M3,-2.4 L-3,3.4', '#fff4d6', 2.2),
  BouncyGrenade: () => p.rect(-5, -26, 10, 9, STEEL, 2) + p.ellipse(8, -24, 4.4, 4.4, 'none', 2.4) + p.ellipse(0, 2, 20, 20, RUBBER)
    + p.path('M-19.4,-3 Q0,7 19.4,-3 L19.6,5 Q0,15 -19.6,5 Z', '#8f3350', 2.2) + p.ellipse(-8, -8, 5.5, 3.6, '#ffc2cf', 0, -35),
  GlueBomb: () => p.rect(-8, -27, 16, 9, WOOD, 2) + p.path('M-9,-19 L9,-19 L10,-13 Q21,-7 21,6 Q21,21 0,22 Q-21,21 -21,6 Q-21,-7 -10,-13 Z', '#d9f0e2')
    + p.path('M-19.5,2 Q-10,-4 0,2 Q10,7 19.5,1 Q20,20 0,20.6 Q-20,20 -19.5,2 Z', '#b8d93b', 0) + p.line('M-19.5,2 Q-10,-4 0,2 Q10,7 19.5,1', '#7f9a1c', 1.8)
    + p.path('M-9,-16 Q-13,-12 -15,-6', 'none', 2.6, '#ffffff') + p.path('M0,5 Q7,12 4.6,15.6 Q0,19 -4.6,15.6 Q-7,12 0,5 Z', '#fff4d6', 2),
  ClusterBomb: () => ring(6, a => { const [x, y] = polar(a + 0.5, 18); return p.ellipse(x, y + 1, 8, 8, '#c2503a') + p.ellipse(x - 2.4, y - 1.6, 2.4, 1.8, '#f0917c', 0); })
    + p.ellipse(0, 1, 16, 16, '#4c4e58') + p.ellipse(-5, -5, 5, 3.4, '#8d90a0', 0, -35) + p.path('M-16,-1 Q0,7 16,-1 L16,5 Q0,13 -16,5 Z', GOLD, 2.2) + fuse(0, -14),
  MagnetBomb: () => p.path('M-22,20 L-22,-4 C-22,-29 22,-29 22,-4 L22,20 L9,20 L9,-3 C9,-13 -9,-13 -9,-3 L-9,20 Z', RED)
    + p.path('M-18,-4 C-18,-14 -12,-19 -5,-21', 'none', 3, '#f3968d') + p.rect(-22, 11, 13, 10, STEEL_LIGHT, 1) + p.rect(9, 11, 13, 10, STEEL_LIGHT, 1)
    + p.path('M0,-8 L7,2 L4,16 L-4,16 L-7,2 Z', '#56d6e8') + p.path('M0,-8 L0,16 L-4,16 L-7,2 Z', '#a6f1f7', 0) + p.path('M0,-8 L7,2 L4,16 L-4,16 L-7,2 Z', 'none'),
  ScrapMine: () => p.path('M-5,-9 L-5,-17 L5,-17 L5,-9 Z', RED) + p.path('M-20,2 Q-17,-11 0,-11 Q17,-11 20,2 Z', STEEL) + p.path('M-14,-2 Q-10,-8 -2,-8.5', 'none', 2.6, STEEL_LIGHT)
    + p.path('M-27,12 L-24,1 L24,1 L27,12 Z', STEEL_DARK) + p.line('M-16,5 L-12,9 M-5,5 L-1,9 M6,5 L10,9 M17,5 L20,9', GOLD, 3),
  SawDisc: () => p.path(Array.from({ length: 12 }, (_, i) => { const a = i * Math.PI / 6; return `${i ? 'L' : 'M'}${polar(a, 18).join(',')} L${polar(a + 0.36, 27).join(',')}`; }).join(' ') + ' Z', STEEL_LIGHT)
    + p.ellipse(0, 0, 15, 15, STEEL, 2) + p.path('M-11,-5 A12,12 0 0 1 3,-11.5', 'none', 2.6, '#eef0f5') + p.ellipse(0, 0, 6.4, 6.4, RUST) + p.ellipse(0, 0, 2, 2, '#2a1f2b', 0),
  RustyRocket: () => rocket(RUST, RUST_DARK, p.path('M10,-9 Q25,-8 29,0 Q25,8 10,9 Z', STEEL)) + p.line('M-3,3 l3,2 M3,-1 l2,2 M-18,2 l2,3', '#e39a6c', 2),
  DrillRocket: () => rocket('#4f78a0', '#35556f', p.path('M9,-12 L31,0 L9,12 Z', STEEL_LIGHT) + p.line('M13,-9.6 L16,8 M19,-6.4 L21.4,5 M25,-3 L26,2.6', STEEL_DARK, 2.4)) ,
};

const guns = {
  Slingshot: () => p.tube('M0,27 L1,6', WOOD, 8) + p.tube('M1,7 Q-13,2 -13,-17', WOOD, 6.5) + p.tube('M1,7 Q15,2 15,-17', WOOD, 6.5)
    + p.line('M-1,24 L0,9', WOOD_LIGHT, 2.4) + p.line('M-13,-15 Q-18,-4 -22,-3 Q4,-1 15,-15', '#2a1f2b', 6) + p.line('M-13,-15 Q-18,-4 -22,-3 Q4,-1 15,-15', RUBBER, 3)
    + p.rect(-27, -8, 9, 10, WOOD_DARK, 2.5) + p.rect(-17, -18, 8, 5, STEEL, 1, 2) + p.rect(11, -18, 8, 5, STEEL, 1, 2),
  ScrapShotgun: () => p.path('M-29,14 L-26,0 L-10,-5 L-7,5 L-19,9 L-21,17 Z', WOOD) + p.rect(-11, -8, 15, 14, STEEL_DARK, 2) + p.path('M3,-8 L24,-11 L24,7 L3,5 Z', STEEL)
    + p.path('M23,-13 L29,-14 L29,10 L23,9 Z', STEEL_LIGHT) + p.line('M6,-4 L21,-6', STEEL_LIGHT, 2.6) + p.rect(5, 4, 12, 6, WOOD, 2) + p.line('M-7,6 q1,7 7,5', undefined, 2.4) + p.rect(-8, -5, 4, 4, RED, 1, 1.6),
  AirBlaster: () => p.ellipse(-17, -3, 12, 12, RUBBER) + p.ellipse(-21, -8, 4, 2.6, '#ffc2cf', 0, -35) + p.line('M-25,3 Q-17,8 -9,3', '#8f3350', 2.4)
    + p.rect(-8, -7, 17, 11, '#c98f3a', 2) + p.path('M8,-6 Q18,-7 26,-16 L28,12 Q18,3 8,3 Z', GOLD) + p.ellipse(27, -2, 4, 14, '#7a5420') + p.path('M-6,3 L4,3 L1,17 L-7,16 Z', WOOD),
  Shovel: () => p.tube('M-27,0 L9,0', WOOD, 5.5) + p.line('M-22,-1.2 L4,-1.2', WOOD_LIGHT, 1.8) + p.tube('M-28,-6 L-28,6', WOOD_DARK, 5) + p.rect(3, -4.6, 8, 9.2, STEEL_DARK, 1.5)
    + p.path('M10,-11 Q20,-12 30,0 Q20,12 10,11 Z', STEEL) + p.path('M13,-7.4 Q20,-7.4 25,-1.6 L13,-2 Z', STEEL_LIGHT, 0),
  GrappleHook: () => p.path('M-29,14 L-26,1 L-13,-4 L-10,5 L-19,9 L-21,17 Z', WOOD) + p.rect(-15, -7, 26, 11, STEEL_DARK, 2) + p.line('M-11,-4 L7,-4', STEEL, 2.4)
    + p.path('M-4,4 L4,4 L1,17 L-6,16 Z', WOOD_DARK) + p.ellipse(-4, -10, 9, 9, GOLD) + p.ellipse(-4, -10, 5.4, 5.4, 'none', 2, WOOD_DARK) + p.ellipse(-4, -10, 1.8, 1.8, '#2a1f2b', 0)
    + p.tube('M10,-2 L20,-2', STEEL_LIGHT, 4) + p.tube('M20,-2 Q34,-7 21,-17 M20,-2 Q34,3 21,13', STEEL_LIGHT, 4.4) + p.path('M13,-20 L24,-21 L20,-12 Z', STEEL_LIGHT, 2.2) + p.path('M13,16 L24,17 L20,8 Z', STEEL_LIGHT, 2.2) + p.ellipse(20, -2, 3.6, 3.6, RED, 2),
};

/** grip and muzzle are in the +-30 box; grip becomes the sprite pivot. Order and folders follow the asset register. */
export const WEAPONS = [
  ['Slingshot', 'Tools', guns.Slingshot, [0, 17], [15, -12]], ['ScrapBomb', 'Tools', bombs.ScrapBomb, [0, 19], [0, 0]], ['Shovel', 'Tools', guns.Shovel, [-8, 0], [30, 0]], ['GrappleHook', 'Tools', guns.GrappleHook, [-1, 11], [28, -2]],
  ['BouncyGrenade', 'Light', bombs.BouncyGrenade, [0, 20], [0, 2]], ['ScrapShotgun', 'Light', guns.ScrapShotgun, [-14, 7], [29, -2]], ['SawDisc', 'Light', bombs.SawDisc, [-18, 0], [0, 0]],
  ['ScrapMine', 'Light', bombs.ScrapMine, [0, 12], [0, 0]], ['AirBlaster', 'Light', guns.AirBlaster, [-2, 11], [29, -2]], ['GlueBomb', 'Light', bombs.GlueBomb, [0, 20], [0, 2]],
  ['RustyRocket', 'Heavy', bombs.RustyRocket, [-8, 8], [29, 0]], ['ClusterBomb', 'Heavy', bombs.ClusterBomb, [0, 23], [0, 1]],
  ['DrillRocket', 'Heavy', bombs.DrillRocket, [-8, 8], [31, 0]], ['MagnetBomb', 'Heavy', bombs.MagnetBomb, [0, 18], [0, 0]],
].map(([name, folder, draw, grip, muzzle]) => ({ name, folder, draw, grip, muzzle }));

export const PROJECTILES = [
  ['Tools/Slingshot_Projectile', () => p.path('M-20,-8 L-8,-21 L11,-19 L21,-4 L17,14 L0,21 L-17,14 Z', STEEL, 5) + p.path('M-13,-7 L-6,-15 L6,-14 L-4,-4 Z', STEEL_LIGHT, 0)],
  ['Tools/ScrapBomb_Projectile', bombs.ScrapBomb], ['Light/BouncyGrenade_Projectile', bombs.BouncyGrenade],
  ['Light/ScrapShotgun_Projectile', () => p.ellipse(0, 0, 14, 14, GOLD, 5) + p.ellipse(-5, -5, 4.5, 3.4, GOLD_LIGHT, 0)],
  ['Light/SawDisc_Projectile', bombs.SawDisc], ['Light/GlueBomb_Projectile', bombs.GlueBomb], ['Heavy/RustyRocket_Projectile', bombs.RustyRocket], ['Heavy/ClusterBomb_Projectile', bombs.ClusterBomb],
  ['Heavy/ClusterBomb_Fragment', () => p.ellipse(0, 0, 16, 16, '#c2503a', 5) + p.ellipse(-5, -6, 5, 3.6, '#f0917c', 0) + p.line('M-15,3 Q0,10 15,3', GOLD, 4.5)],
  ['Heavy/DrillRocket_Projectile', bombs.DrillRocket], ['Heavy/MagnetBomb_Projectile', bombs.MagnetBomb],
];

export const MATERIALS = [
  ['Scrap/MetalScrap', () => p.path('M-24,9 L-15,-17 L7,-21 L12,-3 L-4,17 Z', STEEL) + p.path('M-17,4 L-11,-12 L0,-15 L-9,9 Z', STEEL_LIGHT, 0) + p.path('M-2,13 L9,-9 L25,-3 L21,17 L6,22 Z', RUST) + p.line('M11,-1 L17,2 M8,8 L14,14', '#e39a6c', 2.4) + p.ellipse(1, -15, 2, 2, '#4c4e58', 0) + p.tube('M-20,20 L-4,23', STEEL_DARK, 2.6, 2.2)],
  ['Materials/Wood', () => p.path('M-26,-1 L20,-17 L25,-5 L-21,12 Z', WOOD) + p.line('M-18,1 L14,-10 M-10,4 L18,-6', WOOD_DARK, 2) + p.ellipse(22.6, -11, 4, 6.4, WOOD_LIGHT, 2.4, -20) + p.path('M-24,15 L21,4 L24,15 L-20,25 Z', WOOD_LIGHT) + p.line('M-15,17 L15,10', WOOD, 2)],
  ['Materials/Rubber', () => p.ellipse(0, 4, 24, 18, '#3e3c48') + p.ellipse(0, 0, 24, 17, '#5b5866') + p.ellipse(0, 0, 11, 7, '#2a1f2b', 2) + p.line('M-17,-5 Q-10,-13 2,-13', '#9a96a8', 3) + p.line('M-20,10 L-17,15 M-9,16 L-8,21 M6,17 L6,22 M18,12 L20,16', '#8b8798', 2.6)],
  ['Materials/Gunpowder', () => p.path('M-8,-12 C-28,-2 -27,23 0,23 C27,23 28,-2 8,-12 Z', '#a88a5c') + p.path('M-11,-21 L-4,-18 L2,-22 L11,-20 L8,-11 L-8,-11 Z', '#c4a673') + p.line('M-9,-11 L9,-11', RED, 4) + p.path('M0,-5 L3,2 L10,0 L6,6 L11,12 L3,12 L0,19 L-3,12 L-11,12 L-6,6 L-10,0 L-3,2 Z', '#33303c', 0) + p.ellipse(0, 7, 3, 3, '#ffb347', 0)],
  ['Materials/MechanicalGear', () => gear(8, 26, 18.5, '#c8924a', 7) + p.path('M-12,-7 A14,14 0 0 1 2,-14', 'none', 3, '#f0c98a')],
  ['Materials/EnergyCrystal', () => p.path('M-20,18 L-23,2 L-14,-7 L-6,16 Z', '#2fa5c4') + p.path('M20,18 L24,4 L15,-4 L6,16 Z', '#2fa5c4') + p.path('M0,-28 L12,-11 L8,21 L-8,21 L-12,-11 Z', '#56d6e8') + p.path('M0,-28 L-2,21 L-8,21 L-12,-11 Z', '#a6f1f7', 0) + p.path('M0,-28 L12,-11 L8,21 L-8,21 L-12,-11 Z', 'none') + p.line('M-12,-11 L0,-7 L12,-11 M0,-7 L0,20', '#2b8fab', 1.8)],
  ['Materials/AncientCore', () => p.ellipse(0, 0, 25, 25, '#5d4a7c') + p.ellipse(0, 0, 18, 18, '#3b2f54', 2.2) + ring(8, a => { const [x, y] = polar(a, 21.4); return p.ellipse(x, y, 1.9, 1.9, GOLD, 0); }) + p.path('M0,-13 L11,6 L-11,6 Z', 'none', 2.6, GOLD) + p.ellipse(0, 0, 6, 6, '#ff9de1', 2) + p.ellipse(-1.6, -1.8, 2, 1.6, '#ffffff', 0)],
];

const crateFront = () => p.rect(-25, -14, 50, 42, WOOD, 2) + p.line('M-24,0 L24,0 M-24,14 L24,14', WOOD_DARK, 2) + p.rect(-25, -14, 8, 42, WOOD_LIGHT, 1, 2.2) + p.rect(17, -14, 8, 42, WOOD_LIGHT, 1, 2.2);
const crateMark = () => p.ellipse(0, 7, 10.5, 10.5, '#fff4d6', 2.2) + p.path('M-2.6,0 L2.6,0 L2.6,4.4 L7,4.4 L7,9.6 L2.6,9.6 L2.6,14 L-2.6,14 L-2.6,9.6 L-7,9.6 L-7,4.4 L-2.6,4.4 Z', '#3f8f6b', 0);
const chestBase = () => p.path('M-27,0 L27,0 L25,28 L-25,28 Z', GOLD) + p.path('M-23,4 L-13,4 L-13,25 L-21.6,25 Z', GOLD_LIGHT, 0) + p.rect(-18, 0, 6, 28, '#a3452f', 0, 2) + p.rect(12, 0, 6, 28, '#a3452f', 0, 2);

export const LOOT = [
  ['SupplyCrate/SupplyCrate_Closed', () => crateFront() + p.rect(-28, -21, 56, 9, WOOD_LIGHT, 2) + p.ellipse(-22, -16.5, 1.5, 1.5, STEEL_DARK, 0) + p.ellipse(22, -16.5, 1.5, 1.5, STEEL_DARK, 0) + crateMark()],
  ['SupplyCrate/SupplyCrate_Opened', () => `<g transform="rotate(-12 -26 -14)">${p.rect(-27, -22, 50, 7, WOOD_LIGHT, 2)}</g>` + p.path('M-25,-13 L25,-13 L21,-3 L-21,-3 Z', '#3a2620') + p.rect(-25, -4, 50, 32, WOOD, 2) + p.line('M-24,12 L24,12', WOOD_DARK, 2) + p.rect(-25, -4, 8, 32, WOOD_LIGHT, 1, 2.2) + p.rect(17, -4, 8, 32, WOOD_LIGHT, 1, 2.2)],
  ['SupplyCrate/SupplyCrate_Broken', () => p.path('M-27,28 L-24,6 L-17,12 L-12,1 L-9,28 Z', WOOD_LIGHT) + p.path('M27,28 L25,10 L18,4 L14,14 L10,28 Z', WOOD_LIGHT) + p.path('M-18,28 L-21,20 L15,9 L18,17 Z', WOOD) + p.path('M-14,21 L16,20 L20,28 L-12,28 Z', WOOD_DARK) + p.line('M-4,4 L2,-3 M8,2 L14,-6', WOOD_LIGHT, 4)],
  ['GoldChest/GoldChest_Closed', () => chestBase() + p.path('M-27,1 L-27,-7 Q-25,-23 0,-23 Q25,-23 27,-7 L27,1 Z', GOLD) + p.path('M-22,-7 Q-19,-18 -4,-19 L-4,-15 Q-15,-14 -17,-6 Z', GOLD_LIGHT, 0) + p.path('M-18,1 L-18,-18.6 L-12,-21 L-12,1 Z', '#a3452f', 2) + p.path('M18,1 L18,-18.6 L12,-21 L12,1 Z', '#a3452f', 2) + p.rect(-7, -5, 14, 14, '#fff1c4', 3) + p.ellipse(0, 0.5, 2.3, 2.3, '#2a1f2b', 0) + p.path('M-1.4,1 L1.4,1 L2,6 L-2,6 Z', '#2a1f2b', 0)],
  ['GoldChest/GoldChest_Opened', () => p.path('M-27,-4 L-25,-22 Q0,-31 25,-22 L27,-4 Z', '#b9822a') + p.path('M-18,-5 L-17,-24.4 L-11,-26 L-11,-5 Z', '#7e3423', 2) + p.path('M18,-5 L17,-24.4 L11,-26 L11,-5 Z', '#7e3423', 2) + p.path('M-27,-5 L27,-5 L24,5 L-24,5 Z', '#3a2620') + chestBase() + p.rect(-7, 0, 14, 9, '#fff1c4', 3)],
];
