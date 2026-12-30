// Makes the example plates of the strength page. node test/demo.mjs
import fs from 'node:fs';
import { loadCore } from './transpile.mjs';
const C = loadCore(new URL('../BluePocket.fs', import.meta.url));
const hole = (x, y, r) => [C.bpArc(x, y, r, 0, C.BP_TAU)], poly = p => p.map((a, i) => C.bpSeg(...a, ...p[(i + 1) % p.length]));
const plate = [poly([[0, 0], [240, 0], [240, 90], [200, 130], [40, 130], [0, 90]]), ...[[10, 10], [80, 10], [160, 10], [230, 10], [45, 120], [195, 120], [70, 62], [170, 62]].map(p => hole(...p, 2.5)), hole(120, 78, 14)].flat();
const flat = cs => cs.flatMap(c => { const n = c.arc ? Math.max(4, Math.ceil(Math.abs(c.sw) / 0.12)) : 1; return Array.from({ length: n }, (_, i) => C.bpAt(c, i / n).map(v => +v.toFixed(3))); });
const out = {};
for (const [name, pattern] of [['Triangles', 'TRIANGLE'], ['Hexagons', 'HEXAGON'], ['Voronoi', 'VORONOI']]) {
  const o = { pattern, size: 32, rib: 5, strut: 5, margin: 6, ring: 5, radius: 3, bigHole: 40, minArea: 60, strutsPerHole: 3, symmetry: 'AUTO', connect: false, connectMax: 0, seed: 7, relax: 1, layouts: 1, spokes: 0, fitted: true };
  const f = C.bpPlate(plate, [], [], o), r = C.bpPockets(f, o); out[name] = [f.outline, ...f.holes.map(h => h.loop), ...r.pockets.map(p => p.curves)].map(flat);
}
fs.writeFileSync(new URL('../docs/demo.json', import.meta.url), JSON.stringify(out));
