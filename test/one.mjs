// node test/one.mjs <plate number> [out.svg]: shows one test plate in detail.
import fs from 'node:fs';
import { fileURLToPath } from 'node:url';
import { loadCore } from './transpile.mjs';
import { makePlate } from './plates.mjs';
import { checkPlate } from './check.mjs';
import { pocket } from './pocket.mjs';
import { plateSvg, pathOf } from './svg.mjs';
const C = loadCore(process.env.BP_CORE || fileURLToPath(new URL('../BluePocket.fs', import.meta.url)));
const plate = makePlate(+process.argv[2]), r = pocket(C, plate);
console.log(plate.shape, plate.layout, JSON.stringify(plate.o, (k, v) => typeof v === 'number' ? +v.toFixed(3) : v), 'keeps', plate.keeps.length, 'struts', plate.struts.length);
console.log(r.error || `${r.pockets.length} pockets, ${r.failed} left solid`, r.error ? '' : checkPlate(plate, r, r.face));
if (process.argv[3]) {
  const b = r.face.bounds, m = 5, w = b[2] - b[0] + 2 * m, h = b[3] - b[1] + 2 * m;
  const line = (c, col) => `<path d="${pathOf([c]).slice(0, -1)}" fill="none" stroke="${col}" stroke-width=".4"/>`;
  fs.writeFileSync(process.argv[3], `<svg xmlns="http://www.w3.org/2000/svg" width="1200" height="${Math.round(1200 * h / w)}" viewBox="${b[0] - m} ${-b[3] - m} ${w} ${h}"><rect x="-9999" y="-9999" width="19999" height="19999" fill="#fff"/>${plateSvg(plate.loops.map(l => l.map(c => c.arc ? C.bpArc(c.cx, c.cy, c.r, c.a0, c.sw) : C.bpSeg(c.x0, c.y0, c.x1, c.y1))), r.pockets)}${plate.keeps.flat().map(c => line(c.arc ? C.bpArc(c.cx, c.cy, c.r, c.a0, c.sw) : c, 'red')).join('')}${plate.struts.map(c => line(c.arc ? C.bpArc(c.cx, c.cy, c.r, c.a0, c.sw) : c, 'orange')).join('')}</svg>`);
}
