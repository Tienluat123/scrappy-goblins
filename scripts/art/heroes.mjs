// The four heroes. Each carries the tool of its active ability on the back layer, so an ability can take it away.
import { INK, SHADE, chain, line, mix, move, oval, rig, rivets, scale, skew, turn } from './rig.mjs';

const ST = '#86aca5',
  RU = '#c4622c';
/** Joints and rest pose: hip and neck are turning points, hat is where a shop hat sits, hatSize its scale. */
const BR = { hip: [128, 216], neck: [148, 140], hat: [156, 70], hatSize: 1, near: [75, 224], far: [201, 216], fa: [120, 0, 0], fb2: [163, 0, 0], nb: [-8, 0], fb: [9, 0] };
const TR = { hip: [132, 206], neck: [142, 132], hat: [148, 60], hatSize: 0.92, near: [96, 208], far: [204, 178], fa: [122, 0, 0], fb2: [154, 0, 0], nb: [-9, 2], fb: [4, 8] };
const SR = { hip: [126, 214], neck: [148, 132], hat: [142, 50], hatSize: 1.08, near: [150, 200], far: [212, 186], fa: [108, 0, 0], fb2: [174, 0, 0], nb: [-14, 14], fb: [0, 8], doll: true };
const DR = { hip: [130, 214], neck: [148, 146], hat: [148, 78], hatSize: 1.1, near: [92, 214], far: [206, 212], fa: [119, 0, 0], fb2: [160, 0, 0], nb: [-10, 0], fb: [10, 0], drill: null };
export const REST = { Bruiser: BR, Tinkerer: TR, Sneak: SR, Digger: DR };

let shields = 0;
/** Pot helmet, scrap plates and the Shield Wall carried on his back. */
function bruiser(pose, look) {
  const r = rig(pose, BR, look),
    { p, U, H, t, h, hm } = r,
    { back, body, gear, arm } = r.L,
    S = '#7fb23e',
    S2 = '#a3cc55',
    PA = '#6b4636',
    BO = '#4a3534';
  if (p.pack) {
    const lb = Math.max(0, -p.lean),
      K = chain(U, move(p.pkx + lb * 1.5, p.pky + lb * 0.5), turn(p.pk + lb * 0.75, 92, 190), move(76, 227), [1.2, 0, 0, 1.06, 0, 0], move(-80, -226));
    const SH = 'M92,-6 C50,-8 22,24 10,74 C-1,122 2,172 22,210 C32,226 50,234 70,234 L112,226 C126,220 132,206 134,190 L138,46 C136,14 118,-4 92,-6 Z',
      id = `shield${shields++}`;
    back.add(SH, mix(ST, INK, 0.1), { part: 'pack', T: K, lx: 7, ly: -5 });
    back.mark(
      `<clipPath id="${id}"><path d="${SH}"/></clipPath><g clip-path="url(#${id})"><path d="M8,66 C40,36 90,24 142,28 L142,62 C92,58 46,70 2,102 Z" fill="#e6b23a"/><path d="M14,104 L34,38 L50,30 L32,92 Z M50,82 L66,24 L82,20 L68,76 Z M86,72 L98,18 L114,18 L104,70 Z" fill="#4a3534"/><path d="M0,104 C46,70 92,58 142,62 M10,66 C40,36 90,24 142,28" fill="none" stroke="#4a5d5c" stroke-width="3.5"/><path d="M-2,172 C40,186 92,184 142,172" fill="none" stroke="#4a5d5c" stroke-width="3.5"/><path d="M8,184 C22,190 36,193 50,194 L56,236 L26,236 Z" fill="${RU}"/><path d="M92,-6 C50,-8 22,24 10,74 C-1,122 2,172 22,210 C32,226 50,234 70,234" fill="none" stroke="#d3e2d6" stroke-width="15"/></g>` +
        rivets([28, 104], [58, 86], [16, 140], [24, 164], [60, 176], [70, 222]),
      K,
    );
  }
  // far arm
  r.far([182, 150], [26, 25, 23], mix(S, SHADE, 0.2), F => body.add(oval(0, 0, 16.5, 16), mix(S, SHADE, 0.12), { T: F, lx: -4, ly: -4 }));
  // legs
  const bt = [25, 25, -14];
  r.leg([154, 208], p.fb2, bt, [31, 29, 26], mix(PA, SHADE, 0.2), BO);
  r.leg([111, 208], p.fa, bt, [31, 29, 26], PA, BO);
  // body
  t('M66,156 C62,122 96,104 132,104 C170,104 190,126 188,158 C187,186 176,204 170,218 C150,228 114,228 94,220 C80,202 68,182 66,156 Z', S, { lx: -10, ly: -8 });
  t('M128,156 C150,150 176,152 184,166 C182,188 174,204 168,214 C152,220 136,218 126,212 Z', S2, { seam: false, lx: -5, ly: -5 });
  t('M120,168 C142,160 166,162 181,170 C180,188 174,200 169,208 C150,214 134,212 122,207 Z', ST, { part: 'front', lx: -6, ly: -6 });
  body.mark(rivets([171, 176, 3], [166, 201, 3]), U);
  t('M72,132 L98,112 C124,142 152,172 180,190 L172,212 C136,194 98,166 72,132 Z', 'TEAM');
  t('M90,206 C114,216 150,216 174,205 L171,223 C150,233 114,233 94,224 Z', '#8a5733');
  t(oval(142, 219, 12, 11), '#d9a441');
  body.mark(`<circle cx="141" cy="218" r="4.5" fill="${INK}"/>`, U);
  // head
  const e1 = turn(-p.ear, 126, 108),
    e2 = turn(p.ear, 198, 102),
    J = chain(move(0, p.jaw), turn(p.jaw * 0.35, 140, 126));
  h('M128,100 C108,78 78,72 48,80 C58,92 64,96 74,99 L70,107 C88,118 112,120 130,116 Z', S, { part: 'ear', T: e1 });
  h('M122,102 C104,88 84,82 64,84 C74,92 84,94 88,99 C98,108 110,110 124,110 Z', '#c9775a', { part: 'earInner', T: e1, seam: false, lx: -2, ly: 5 });
  h('M196,96 C206,82 220,76 236,78 C232,96 220,108 200,110 Z', mix(S, SHADE, 0.15), { part: 'earFar', T: e2 });
  h('M116,106 C112,78 136,66 162,68 C190,70 206,86 206,110 C206,134 190,146 164,146 C136,146 120,132 116,106 Z', S, { part: 'skull', lx: -7, ly: -8 });
  if (p.jaw > 2) hm(`<path d="M138,124 Q172,132 206,115 L204,${128 + p.jaw} Q172,${142 + p.jaw} 142,${130 + p.jaw} Z" fill="#5e1f30"/>`, undefined, 'face');
  h('M132,124 C150,132 184,130 209,114 C218,134 204,156 172,157 C146,158 132,144 132,124 Z', S2, { part: 'face', T: J, lx: -5, ly: -6 });
  hm(
    `<path d="M138,127 Q172,136 206,118" fill="none" stroke="${INK}" stroke-width="4.5" stroke-linecap="round"/><path d="M146,131 L151,110 L161,132 Z M187,129 L197,108 L202,123 Z" fill="#fff1cf" stroke="${INK}" stroke-width="3" stroke-linejoin="round"/>`,
    J,
    'face',
  );
  const ball = (x, y, q) => `<ellipse cx="${x}" cy="${y}" rx="${q}" ry="${q * (p.eyes === 'wide' ? 1.15 : 0.95)}" fill="#ffe27a"/>`;
  hm(r.eye(159, 102, 9, ball) + r.eye(193, 99, 7.4, ball), undefined, 'face');
  h('M143,96 L168,101 L178,97 L201,92 L201,82 L178,86 L148,82 Z', mix(S, INK, 0.35), { part: 'face', T: move(0, p.brow), seam: false, lx: -2, ly: -5 });
  h('M172,94 C184,92 194,104 194,114 C192,124 174,126 168,118 C165,110 166,98 172,94 Z', S2, { part: 'nose', lx: -4, ly: -5 });
  // pot
  gear.add('M112,92 C112,66 116,46 124,40 C148,28 186,32 200,46 C208,58 210,74 208,90 C178,76 142,78 112,92 Z', ST, { T: H, lx: -9, ly: -6 });
  gear.add('M108,94 C140,76 180,74 212,91 L211,80 C180,64 140,66 107,83 Z', 'TEAM', { T: H });
  gear.mark(
    `<path d="M186,42 C198,48 203,60 202,68 C194,66 190,60 184,58 C178,54 180,46 186,42 Z" fill="${RU}"/><path d="M126,50 C122,56 121,62 120,68" stroke="#dff0e6" stroke-width="5" stroke-linecap="round" fill="none"/>`,
    H,
  );
  // near arm and its manhole-cover pad
  const ax = (d, c, o = {}) => arm.add(d, c, { ...o, outlineOn: body });
  r.near([79, 152], [47, 44, 38], S, '#8a5733', S2, 21.6);
  const A = chain(U, turn(p.sho ?? 0, 79, 148));
  ax(oval(76, 142, 31, 30), ST, { T: A, lx: -7, ly: -7 });
  arm.add(oval(75, 141, 21, 20), mix(ST, INK, 0.22), { T: A, lx: 5, ly: 5, outlined: false });
  arm.mark(
    `<path d="M60,136 h30 M58,145 h34 M67,127 v29 M76,124 v34 M85,127 v29" stroke="${mix(ST, INK, 0.55)}" stroke-width="3"/><path d="M96,122 C106,128 108,140 106,150 C100,146 98,136 92,130 Z" fill="${RU}"/>`,
    A,
  );

  return r.out();
}

function tinkerer(pose, look) {
  const r = rig(pose, TR, look),
    { p, L, t, tm, h, hm, g, gm } = r,
    S = '#b4c63d',
    S2 = '#d8df6c',
    CO = '#8f5a34',
    GL = '#c98a4a';
  if (p.pack) {
    const K = chain(move(0, p.pky), turn(p.pk, 78, 170)),
      b = (d, c, o = {}) => r.b(d, c, { ...o, T: K }),
      bm = s => r.bm(s, K);
    b('M50,178 L58,178 L66,214 L56,216 Z', '#4e4450');
    b('M84,178 L92,178 L94,216 L84,216 Z', '#4e4450');
    b('M50,118 L46,34 L68,32 L74,118 Z', '#5b6a72');
    b('M41,46 L40,22 L73,19 L74,43 Z', ST);
    bm(line('M47,27 L66,25.4', INK, 6));
    b('M38,116 L98,108 L104,178 L42,184 Z', ST, { part: 'pack', lx: -7, ly: -7 });
    bm(`<path d="M42,160 L103,154 L104,170 L43,176 Z" fill="#e6b23a"/><path d="M50,175 l9,-16 h9 l-9,16z M70,173 l9,-16 h9 l-9,16z" fill="#4a3534"/>`);
    b(oval(64, 138, 13), '#d99a35', { lx: -3, ly: -3 });
    b(oval(64, 138, 8), '#54cfdb', { lx: -2, ly: -2 });
    bm(rivets([46, 124], [90, 116]));
  }
  r.far([152, 154], [19, 17, 16], mix(CO, SHADE, 0.25), F => {
    const M = chain(F, move(2, -6), turn(-118 + p.mag), scale(0.86, 0.86, 0, 0), move(-211, -108));
    L.body.add('M194,134 C188,104 212,92 226,108 C238,120 236,132 230,146 L214,139 C218,130 220,124 214,119 C208,114 204,120 210,130 Z', '#d8402f', { T: M, lx: -4, ly: -4 });
    L.body.mark(`<path d="M194,134 L191.5,121 L206.5,119 L210,130 Z M230,146 L235,133 L219.6,127 L214,139 Z" fill="#e9efe6" stroke="${INK}" stroke-width="3" stroke-linejoin="round"/>`, M);
    L.body.add(oval(0, 0, 13, 12), GL, { T: F, lx: -4, ly: -4 });
  });
  const bt = [17, 27];
  r.leg([148, 200], p.fb2, bt, [15, 14, 13], '#4b5c66', '#4a3534');
  r.leg([118, 200], p.fa, bt, [17, 15, 14], '#5f7480', '#4a3534');
  const C = skew(p.sway * 0.004, 150),
    c = (d, k, o = {}) => t(d, k, { ...o, T: C });
  c('M110,132 C122,126 146,126 156,134 C160,158 164,186 168,210 C150,218 118,218 98,212 C102,186 104,158 110,132 Z', CO, { lx: -8, ly: -6 });
  c('M130,134 L154,136 C157,160 160,186 163,208 L134,213 Z', '#d9b27a', { seam: false, lx: -5, ly: -5 });
  c('M102,186 C122,194 146,194 165,187 L167,200 C146,207 120,207 100,200 Z', '#5c3a2a', { part: 'front' });
  tm(line('M146,190 l0,22 M152,188 l0,18', '#c8d3cf', 5), C);
  t('M112,146 L96,178 L112,176 L124,152 Z', 'TEAM', { lx: -3, ly: -3, T: turn(p.sway, 118, 148) });
  t('M104,128 C122,144 146,144 164,130 L162,148 C146,158 120,158 104,148 Z', 'TEAM');
  h('M118,98 C100,82 84,74 60,76 C70,88 74,90 84,94 L78,102 C92,112 106,114 120,112 Z', S, { part: 'ear', T: r.e1(118, 102) });
  h('M114,98 C100,88 88,82 74,82 C84,90 92,92 96,98 C102,104 108,106 116,107 Z', '#cf8a5a', { part: 'earInner', seam: false, lx: -2, ly: 4, T: r.e1(118, 102) });
  h('M184,94 C196,78 210,72 226,74 C220,94 210,104 190,108 Z', mix(S, SHADE, 0.16), { part: 'earFar', T: r.e2(188, 100) });
  h('M110,88 C110,62 128,50 150,50 C174,50 190,66 190,90 C190,114 176,136 156,138 C132,138 112,114 110,88 Z', S, { part: 'skull', lx: -7, ly: -7 });
  const j = p.jaw;
  if (p.sad)
    hm(
      `<path d="M136,${124 + j * 0.3} Q154,${112 - j * 0.5} 177,${122 + j * 0.3} Q156,${126 + j} 136,${124 + j * 0.3} Z" fill="#6b2233" stroke="${INK}" stroke-width="3.5" stroke-linejoin="round"/>`,
      undefined,
      'face',
    );
  else
    hm(
      `<path d="M134,113 Q154,${124} 178,110 Q176,${128 + j} 156,${130 + j} Q138,${129 + j} 134,113 Z" fill="#6b2233" stroke="${INK}" stroke-width="3.5" stroke-linejoin="round"/><path d="M148,117.6 L149,127 L158,127 L158.6,117.6 Z" fill="#fff1cf" stroke="${INK}" stroke-width="2"/>`,
      undefined,
      'face',
    );
  hm(
    r.eye(140, 87, 9, (x, y, q) => `<circle cx="${x}" cy="${y}" r="${q}" fill="#ffe27a"/>`) + r.eye(174, 86, 8, (x, y, q) => `<circle cx="${x}" cy="${y}" r="${q}" fill="#ffe27a"/>`),
    undefined,
    'face',
  ); // only seen when a shop hat replaces the goggles
  // the headgear layer: hair and goggles, so a shop hat can take their place
  g('M114,70 L94,34 L118,46 L124,14 L140,42 L158,8 L162,44 L184,22 L182,66 C164,50 134,50 114,70 Z', '#e0682c', { lx: -5, ly: -3, T: skew(-p.sway * 0.012, 62) });
  g('M108,82 Q146,64 192,80 L192,94 Q146,80 109,97 Z', 'TEAM');
  const G = move(0, p.brow * 0.4);
  g(oval(139, 86, 18), '#d99a35', { lx: -4, ly: -4, T: G });
  g(oval(139, 86, 12.5), '#54cfdb', { lx: -3, ly: -4, T: G });
  g(oval(174, 85, 15.5, 17), '#d99a35', { lx: -4, ly: -4, T: G });
  g(oval(174, 85, 10.5, 12), '#54cfdb', { lx: -3, ly: -4, T: G });
  gm(r.eye(140, 87, 10) + r.eye(174, 86, 9) + (p.eyes === 'open' || p.eyes === 'wide' ? line('M131,81 l6,-5 M168,79 l4,-4', '#ffffff', 3.4) : ''), G);
  h('M160,96 C174,92 196,106 206,118 C192,120 172,120 163,113 C157,108 156,100 160,96 Z', S2, { part: 'nose', lx: -4, ly: -4 });
  r.near([116, 152], [21, 19, 17], CO, null, GL, 14.5);
  return r.out();
}

function sneakEyes(r) {
  if (r.p.eyes === 'open')
    return (
      `<path d="M138,104 L162,112 Q158,121 148,120 Q138,118 138,104 Z M196,101 L175,112 Q178,120 185,119 Q194,116 196,101 Z" fill="#ffe86a" stroke="${INK}" stroke-width="3" stroke-linejoin="round"/>` +
      line('M151,109.5 l2.5,9 M185,108.4 l-2,9', INK, 4)
    );
  if (r.p.eyes === 'wide')
    return `<circle cx="150" cy="111" r="10" fill="#ffe86a" stroke="${INK}" stroke-width="3"/><circle cx="184" cy="109" r="9" fill="#ffe86a" stroke="${INK}" stroke-width="3"/><circle cx="152" cy="112" r="3.4" fill="${INK}"/><circle cx="185" cy="110" r="3.2" fill="${INK}"/>`;
  return `<g transform="translate(0 -1)">${r.eye(150, 112, 8) + r.eye(184, 110, 7.5)}</g>`.replaceAll(INK, '#ffe86a');
}

function sneak(pose, look) {
  const r = rig(pose, SR, look),
    { p, L, t, tm, h, hm } = r,
    S = '#4fa07c',
    CL = '#5d4b7c',
    STR = '#e0b95a',
    bt = [24, 32];
  r.leg([160, 210], p.fb2, bt, [24, 20, 17], mix('#463a5c', SHADE, 0.2), mix('#3a3040', SHADE, 0.1));
  const hand = (F, c) => L.body.add('M-12,-9 C-2,-17 10,-15 14,-7 L26,-9 L18,1 L28,5 L16,9 C10,19 -6,19 -12,9 Z', c, { T: F, lx: -3, ly: -4 });
  r.far([168, 168], [22, 19, 15], mix(CL, SHADE, 0.25), F => hand(chain(F, turn(p.frot ?? 0)), S));
  r.leg([108, 212], p.fa, bt, [28, 23, 19], '#463a5c', '#3a3040');
  const C = skew(p.sway * 0.008, 120),
    c = (d, k, o = {}) => t(d, k, { ...o, T: C });
  c('M40,226 C44,172 70,126 118,112 C156,106 182,130 182,164 C184,190 180,206 174,222 L158,210 L146,228 L126,214 L108,232 L88,216 L66,236 L56,220 Z', CL, { lx: -9, ly: -7 });
  c('M62,186 L88,158 L106,178 L84,206 L60,206 Z', '#b9763f', { part: 'patch', lx: -4, ly: -4 });
  c('M104,132 L134,128 L138,156 L112,164 Z', '#5f8f4a', { part: 'patch', lx: -4, ly: -4 });
  c('M140,174 L170,166 L178,192 L148,204 Z', '#4c7f93', { part: 'patchFront', lx: -4, ly: -4 });
  tm(line('M92,156 l6,-7 M106,170 l8,-5 M60,196 l-8,3 M138,168 l-7,4 M170,162 l3,-8', '#e8d6a8', 3), C, 'patch');
  const D = chain(C, turn(p.sway * 1.2, 108, 188)),
    d = (q, k) => t(q, k, { lx: -3, ly: -3, T: D });
  tm(line('M106,186 L110,192', '#e8d6a8', 4), D);
  d('M100,212 L122,210 L128,236 L96,238 Z', STR);
  d(oval(111, 201, 13.5, 12.5), STR);
  d('M98,199 L84,192 L98,206 Z', S);
  d('M124,197 L138,190 L125,205 Z', S);
  tm(line('M104,197 l5,5 m0,-5 l-5,5 M114,196 l5,5 m0,-5 l-5,5 M106,207.5 l10,-1', INK, 2.4) + line('M97,216 L124,214', '#c4622c', 6), D);
  h('M112,110 C92,98 66,96 34,106 C46,114 54,116 64,117 L62,125 C84,134 104,132 120,126 Z', S, { part: 'ear', T: r.e1(114, 118) });
  h('M108,113 C90,104 70,103 52,108 C62,114 72,114 78,119 C88,125 100,124 112,122 Z', '#c9775a', { part: 'earInner', seam: false, lx: -2, ly: 4, T: r.e1(114, 118) });
  h('M194,104 C206,88 222,80 242,82 C236,104 222,116 198,118 Z', mix(S, SHADE, 0.15), { part: 'earFar', T: r.e2(196, 110) });
  const q = p.sway * 1.1;
  h(
    `M94,126 C88,104 92,88 ${84 - q * 0.4},${74 + q * 0.6} C${76 - q * 0.8},${66 + q} ${66 - q},${64 + q} ${56 - q},${68 + q * 1.2} C70,44 108,44 138,50 C180,52 206,80 206,114 C206,142 184,158 154,158 C122,158 100,146 94,126 Z`,
    mix(CL, '#8a78b0', 0.12),
    { part: 'hood', lx: -8, ly: -7 },
  );
  hm('<path d="M122,118 C124,94 146,84 168,86 C190,88 201,102 200,120 C198,142 180,150 158,150 C136,150 122,138 122,118 Z" fill="#2c2138"/>');
  h('M130,118 C134,102 150,97 168,98 C186,100 195,108 194,120 C192,138 176,144 160,144 C142,143 130,134 130,118 Z', S, { lx: -4, ly: -5 });
  const J = move(0, p.jaw * 0.5);
  h('M128,128 L104,138 L98,152 L114,148 L132,140 Z', 'TEAM', { lx: -3, ly: -3, T: turn(p.sway, 128, 134) });
  h('M129,122 C148,130 178,128 196,117 C198,138 180,149 160,149 C142,149 128,140 129,122 Z', 'TEAM', { part: 'mask', lx: -5, ly: -5, T: J });
  hm(sneakEyes(r), undefined, 'face');
  r.near([108, 156], [27, 23, 18], mix(CL, '#8a78b0', 0.18), '#e8d6a8', S, 13);
  return r.out();
}

function digger(pose, look) {
  const r = rig(pose, DR, look),
    { p, L, W, U, t, tm, h, hm, g, gm } = r,
    S = '#95b548',
    S2 = '#bdd06c',
    JE = '#4c7294',
    CR = '#dccb9c',
    GL = '#c77a2c';
  const drill = (l, M, o = {}) => {
    const a = (d, c, x = {}) => L[l].add(d, c, { ...o, ...x, T: M }),
      s = p.spin * 8;
    a('M146,166 L186,160 L190,212 L150,212 Z', ST, { lx: -6, ly: -7 });
    L[l].mark(
      '<path d="M162,164 L174,162 L177,212 L165,212 Z" fill="#e6b23a"/><path d="M163,174 l11,-8 l.6,10 l-11,8z M164,194 l11,-8 l.8,10 l-11,8z" fill="#4a3534"/>' + rivets([154, 176], [156, 203]),
      M,
    );
    a('M184,152 L196,150 C226,164 242,176 252,188 C242,198 226,210 198,220 L187,220 C191,198 191,172 184,152 Z', '#b9c6c2', { lx: -3, ly: -9 });
    const G = x => {
      const k = Math.max(0, (252 - x) / 56),
        u = 34 * k ** 0.8;
      return `M${x},${187 - u} Q${x + 9 * k},187 ${x + 2},${187 + u * 0.9}`;
    };
    L[l].mark(line([200, 216, 232].map(x => G(x + s)).join(' '), '#5b6a72', 5), M);
  };
  if (p.pack) {
    const K = turn(p.pk, 70, 200),
      b = (d, c, o = {}) => r.b(d, c, { ...o, T: K }),
      bm = s => r.bm(s, K);
    if (!p.drill) drill('back', chain(U, K, move(70, 122), turn(-97), scale(0.86, 0.86, 0, 0), move(-150, -187)));
    b(oval(40, 110, 17), RU, { lx: -3, ly: -4 });
    bm(`<circle cx="40" cy="109" r="6" fill="${INK}"/>`);
    if (p.drill) {
      b('M58,104 L70,78 L88,84 L82,112 Z', '#d9a441', { lx: -3, ly: -3 });
      b('M78,110 L88,88 L104,96 L100,116 Z', '#54cfdb', { lx: -4, ly: -3 });
    }
    b('M30,128 C40,112 92,110 104,126 C112,152 112,190 100,214 C80,228 40,226 26,208 C16,182 20,148 30,128 Z', '#b08052', { part: 'pack', lx: -8, ly: -7 });
    b('M30,124 C52,134 82,134 104,122 L105,134 C82,146 52,146 28,136 Z', '#7a4f33');
    b('M42,164 L68,160 L72,186 L46,190 Z', '#4c7294', { lx: -3, ly: -3 });
  }
  r.far([172, 160], [22, 20, 17], mix(CR, SHADE, 0.25), F => L.body.add(oval(0, 0, 14, 13), mix(GL, SHADE, 0.12), { T: F, lx: -4, ly: -4 }));
  const bt = [22, 30];
  r.leg([152, 212], p.fb2, bt, [28, 26, 24], mix(JE, SHADE, 0.25), '#6b4330');
  r.leg([116, 212], p.fa, bt, [30, 28, 26], JE, '#6b4330');
  t('M80,168 C78,142 102,130 132,130 C164,130 184,144 184,168 C184,194 176,212 166,220 C146,228 118,228 100,220 C88,210 80,192 80,168 Z', CR, { lx: -9, ly: -7 });
  t('M82,180 L104,174 L106,152 L166,150 L168,172 L183,176 C182,198 174,214 166,220 C146,228 118,228 100,220 C90,210 84,196 82,180 Z', JE, { part: 'front', lx: -7, ly: -7 });
  t('M122,172 L154,170 L155,194 L124,196 Z', 'TEAM', { lx: -4, ly: -4 });
  tm(rivets([112, 159], [160, 157]));
  h('M106,110 C90,94 70,90 46,96 C56,106 64,108 72,111 L68,118 C84,128 100,128 112,124 Z', S, { part: 'ear', T: r.e1(108, 116) });
  h('M102,111 C90,100 76,97 62,100 C72,107 78,108 84,113 C92,119 98,119 106,119 Z', '#c9775a', { part: 'earInner', seam: false, lx: -2, ly: 4, T: r.e1(108, 116) });
  h('M190,108 C200,94 214,88 230,92 C224,110 212,118 194,122 Z', mix(S, SHADE, 0.15), { part: 'earFar', T: r.e2(192, 114) });
  h('M100,112 C100,86 120,76 148,76 C178,76 198,90 198,114 C198,140 178,154 148,154 C118,154 100,138 100,112 Z', S, { part: 'skull', lx: -8, ly: -7 });
  const J = chain(move(0, p.jaw * 0.7), skew(p.sway * 0.006, 120)),
    j = p.jaw;
  h('M110,122 C126,114 140,120 150,126 C162,118 182,114 194,120 C196,142 178,160 152,160 C126,160 108,146 110,122 Z', '#c9622e', { part: 'beard', lx: -5, ly: -6, T: J });
  hm(line('M124,134 l6,12 M142,146 l2,8 M164,146 l-2,8 M180,132 l-6,12', '#8f3f20', 3.4), J, 'beard');
  if (p.sad)
    hm(
      `<path d="M137,${142 + j * 0.4} Q153,${131 - j * 0.3} 170,${140 + j * 0.4} Q153,${144 + j * 0.8} 137,${142 + j * 0.4} Z" fill="#6b2233" stroke="${INK}" stroke-width="3" stroke-linejoin="round"/>`,
      undefined,
      'face',
    );
  else
    hm(
      `<path d="M136,132 Q152,140 170,130 Q168,${142 + j} 152,${143 + j} Q138,${143 + j} 136,132 Z" fill="${j > 3 ? '#6b2233' : '#fff1cf'}" stroke="${INK}" stroke-width="3" stroke-linejoin="round"/>` +
        (j > 3 ? '<path d="M140,135 Q153,141 167,133 L166,138 Q153,145 141,139 Z" fill="#fff1cf"/>' : ''),
      undefined,
      'face',
    );
  hm(
    r.eye(139, 106, 9.5, (x, y, q) => `<circle cx="${x}" cy="${y}" r="${q * (p.eyes === 'wide' ? 1.15 : 1)}" fill="#ffe27a" stroke="${INK}" stroke-width="2.5"/>`) +
      r.eye(178, 105, 8.5, (x, y, q) => `<circle cx="${x}" cy="${y}" r="${q * (p.eyes === 'wide' ? 1.15 : 1)}" fill="#ffe27a" stroke="${INK}" stroke-width="2.5"/>`),
    undefined,
    'face',
  );
  h('M152,102 C164,98 178,108 178,119 C176,130 158,131 151,124 C146,118 146,106 152,102 Z', S2, { part: 'nose', lx: -4, ly: -4 });
  const Q = chain(move(p.hatx ?? 0, (p.haty ?? 0) + p.brow * 0.5), turn(p.hatr ?? 0, 150, 90)),
    q = (d, c, o = {}) => g(d, c, { ...o, T: Q });
  q('M100,90 C100,62 120,46 148,46 C178,46 198,62 199,90 C168,80 132,80 100,90 Z', '#eeb02c', { lx: -9, ly: -6 });
  q('M138,48 C146,44 156,44 162,48 L164,82 L137,82 Z', 'TEAM', { lx: -4, ly: -3 });
  q('M90,94 C124,78 176,78 214,92 L212,102 C176,90 124,90 91,104 Z', '#cf8d1e');
  q(oval(180, 66, 14), '#5b6a72', { lx: -3, ly: -3 });
  gm(`<circle cx="182" cy="66" r="8.6" fill="#fffbd6" stroke="${INK}" stroke-width="2.5"/>` + line('M112,74 Q116,62 126,56', '#fff3b0', 5), Q);
  if (p.drill) drill('arm', chain(W, move(...p.near), turn(p.drill[0]), move(-160, -190)), { outlineOn: L.body });
  r.near([102, 164], [26, 24, 20], CR, null, GL, 16);
  return r.out();
}

/** Draws a pose of a hero: { back, body, gear, arm } layers plus the hat and grip anchors. look is a shop skin from skins.mjs. */
export const DRAW = { Bruiser: bruiser, Tinkerer: tinkerer, Sneak: sneak, Digger: digger };
