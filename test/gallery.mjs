// node test/gallery.mjs: draws docs/patterns.svg and docs/struts.svg with the shipped code.
import fs from 'node:fs';
import { fileURLToPath } from 'node:url';
import { loadCore } from './transpile.mjs';
import { plateSvg } from './svg.mjs';
const here = p => fileURLToPath(new URL(p, import.meta.url));
const C = loadCore(process.env.BP_CORE || here('../BluePocket.fs'));
const hole = (x, y, r) => C.bpArc(x, y, r, 0, C.BP_TAU), poly = p => p.map((a, i) => C.bpSeg(...a, ...p[(i + 1) % p.length]));
const plate = [...poly([[0, 0], [90, 0], [90, 25], [150, 25], [150, 0], [240, 0], [240, 110], [210, 140], [30, 140], [0, 110]]),
  ...[[12, 12], [228, 12], [35, 128], [205, 128]].map(p => hole(...p, 2.5)), hole(120, 85, 14), ...[[70, 55], [170, 55], [120, 40]].map(p => hole(...p, 2.1))];
const disc = [hole(70, 70, 70), hole(70, 70, 11), ...Array.from({ length: 6 }, (_, i) => hole(70 + 58 * Math.cos(i * Math.PI / 3), 70 + 58 * Math.sin(i * Math.PI / 3), 2.5))];
const base = { size: 32, rib: 5, strut: 5, margin: 6, ring: 5, radius: 3, bigHole: 40, minArea: 60, strutsPerHole: 3, symmetry: 'AUTO', connect: false, connectMax: 0, seed: 7, relax: 1, layouts: 1, spokes: 0 };
function sheet(file, items, cols, cw, ch) {
  let out = '';
  items.forEach(([label, edges, opts, struts = []], i) => {
    const o = { ...base, ...opts }, face = C.bpPlate(edges, [], struts, o), r = C.bpPockets(face, o), w = face.box?.[2] ?? face.bounds[2];
    if (face.error || r.error || !r.pockets.length) throw new Error(label + ': ' + (face.error || r.error || 'empty'));
    out += plateSvg(C.bpLoops(edges).loops, r.pockets, { x: (i % cols) * cw + (cw - w) / 2, y: Math.floor(i / cols) * ch + 150, box: face.bounds, label: `${label} (${(100 * r.removed / face.area).toFixed(0)}% lighter)` });
  });
  const W = cols * cw, H = Math.ceil(items.length / cols) * ch;
  fs.writeFileSync(here('../docs/' + file), `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${W} ${H}" width="${W * 1.6}"><rect width="${W}" height="${H}" fill="#fff"/>${out}</svg>\n`);
}
fs.mkdirSync(here('../docs'), { recursive: true });
sheet('patterns.svg', [['Hexagons', plate, { pattern: 'HEXAGON' }], ['Triangles', plate, { pattern: 'TRIANGLE' }], ['Isogrid', plate, { pattern: 'ISOGRID' }], ['Voronoi', plate, { pattern: 'VORONOI' }], ['Squares', plate, { pattern: 'SQUARE' }], ['Diamonds', plate, { pattern: 'DIAMOND' }], ['Spokes', disc, { pattern: 'SPOKES' }], ['Round holes', plate, { pattern: 'CIRCLE', size: 24, fitted: true }], ['Frame', plate, { pattern: 'FRAME' }]], 3, 262, 178);
const x = [C.bpSeg(12, 12, 205, 128), C.bpSeg(228, 12, 35, 128)], arch = [C.bpArc(120, -40, 150, 0.4, 2.35)];
sheet('struts.svg', [['Light, 3 mm', plate, { pattern: 'HEXAGON', rib: 3, strut: 3, margin: 5, ring: 3, radius: 2 }], ['Standard, 5 mm', plate, { pattern: 'HEXAGON' }], ['Heavy, 8 mm', plate, { pattern: 'HEXAGON', rib: 8, strut: 8, margin: 9, ring: 8, radius: 4 }],
  ['Holes connected', plate, { pattern: 'SQUARE', size: 45, connect: true }], ['Your own lines, 8 mm', plate, { pattern: 'HEXAGON', strut: 8 }, x], ['Your own arc, 8 mm', plate, { pattern: 'VORONOI', strut: 8 }, arch]], 3, 262, 178);
