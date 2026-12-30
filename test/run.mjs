// node test/run.mjs [plates] [first] [--strict] [--raster]
import { Worker, isMainThread, parentPort, workerData } from 'node:worker_threads';
import os from 'node:os';
import fs from 'node:fs';
import { fileURLToPath } from 'node:url';
import { loadCore } from './transpile.mjs';
import { makePlate, PATTERNS, STRUTS } from './plates.mjs';
import { pocket } from './pocket.mjs';
import { checkPlate, rasterCheck } from './check.mjs';

const FILE = process.env.BP_CORE || fileURLToPath(new URL('../BluePocket.fs', import.meta.url));

if (!isMainThread) {
  const C = loadCore(FILE), S = workerData.strict ? loadCore(FILE, true) : null;
  parentPort.on('message', ({ from, to }) => {
    const out = { from, to, rows: {}, problems: [], shapes: {}, holeStruts: {} };
    for (let n = from; n < to; n++) {
      workerData.at[0] = n;
      const plate = makePlate(n), key = plate.pattern + '|' + STRUTS[plate.strutKind];
      const row = out.rows[key] ??= { plates: 0, bad: 0, pockets: 0, empty: 0, failed: 0, removed: 0, area: 0, ms: 0, worst: 0, mirrored: 0 };
      row.plates++; out.shapes[plate.shape] = (out.shapes[plate.shape] || 0) + 1; out.holeStruts[plate.o.strutsPerHole] = (out.holeStruts[plate.o.strutsPerHole] || 0) + 1;
      let bad = [];
      const t = performance.now();
      try {
        const r = pocket(C, plate);
        const ms = performance.now() - t; row.ms += ms; row.worst = Math.max(row.worst, ms);
        if (r.error) { if (!/over 900/.test(r.error)) bad = ['error: ' + r.error]; else row.empty++; }
        else {
          bad = checkPlate(plate, r, r.face);
          row.pockets += r.pockets.length; row.failed += r.failed; if (!r.pockets.length) row.empty++; if (r.mirrorX || r.mirrorY) row.mirrored++;
          if (r.failed) out.problems.push({ n, key, failed: r.failed });
          row.removed += Math.max(0, r.removed); row.area += r.face.area;
          if (S) { const s = pocket(S, plate); if (JSON.stringify(s.pockets) !== JSON.stringify(r.pockets)) bad.push('strict mode differs'); }
          if (workerData.raster) { const g = rasterCheck(plate, r); if (g.loose > 0.002) bad.push('raster: loose material ' + g.loose.toFixed(4)); if (Math.abs(g.area - (r.face.area - Math.max(0, r.removed))) > 0.02 * r.face.area) bad.push('raster: area is off'); }
        }
      } catch (e) { bad = ['crash: ' + e.message + ' ' + (e.stack || '').split('\n').slice(1, 3).join(' ')]; }
      if (bad.length) { row.bad++; out.problems.push({ n, key, bad }); }
    }
    parentPort.postMessage(out);
  });
} else {
  const args = process.argv.slice(2), nums = args.filter(a => /^\d+$/.test(a)).map(Number), total = nums[0] ?? 10000, first = nums[1] ?? 0;
  const jobs = +process.env.BP_JOBS || Math.min(os.availableParallelism(), 15), chunk = Math.max(20, Math.min(2000, Math.ceil(total / jobs / 8)));
  let next = first, done = 0; const rows = {}, problems = [], shapes = {}, holeStruts = {}, t0 = Date.now();
  await Promise.all(Array.from({ length: jobs }, () => new Promise((res, rej) => {
    const at = new Int32Array(new SharedArrayBuffer(4));
    const w = new Worker(fileURLToPath(import.meta.url), { workerData: { at, strict: args.includes('--strict'), raster: args.includes('--raster') } });
    let seen = -1, since = Date.now();
    const watch = setInterval(() => { if (at[0] !== seen) { seen = at[0]; since = Date.now(); } else if (Date.now() - since > (args.includes('--strict') ? 180000 : 90000)) { console.log('STUCK on plate ' + seen); process.exit(2); } }, 1000);
    const give = () => { if (next >= first + total) { clearInterval(watch); w.terminate(); return res(); } const to = Math.min(first + total, next + chunk); w.postMessage({ from: next, to }); next = to; };
    w.on('error', e => { console.log('CRASH near plate ' + at[0]); rej(e); }); w.on('message', m => { done += m.to - m.from; for (const [k, r] of Object.entries(m.rows)) { const q = rows[k] ??= { plates: 0, bad: 0, pockets: 0, empty: 0, failed: 0, removed: 0, area: 0, ms: 0, worst: 0, mirrored: 0 }; for (const f in r) q[f] = f === 'worst' ? Math.max(q[f], r[f]) : q[f] + r[f]; } for (const [a, b] of [[m.shapes, shapes], [m.holeStruts, holeStruts]]) for (const k in a) b[k] = (b[k] || 0) + a[k]; problems.push(...m.problems); if (process.stderr.isTTY) process.stderr.write(`\r${done}/${total}`); give(); });
    give();
  })));
  const sum = f => Object.values(rows).reduce((s, r) => s + r[f], 0), kinds = {};
  for (const p of problems) for (const b of p.bad || ['pocket left solid']) { const k = b.replace(/-?\d+(\.\d+)?(e-?\d+)?/g, '#').slice(0, 90); (kinds[k] ??= []).push(p.n); }
  console.log(`${total} plates in ${((Date.now() - t0) / 1000).toFixed(0)} s: ${sum('bad')} bad, ${sum('failed')} pockets left solid out of ${sum('pockets')}, ${sum('empty')} plates with no pockets`);
  for (const p of PATTERNS) { const r = Object.entries(rows).filter(([k]) => k.startsWith(p + '|')).map(([, v]) => v), s = f => r.reduce((a, b) => a + b[f], 0); console.log(p.padEnd(9), 'plates', s('plates'), 'bad', s('bad'), 'pockets', s('pockets'), 'left solid', s('failed'), 'empty', s('empty'), 'removed', (100 * s('removed') / s('area')).toFixed(1) + '%', 'avg', (s('ms') / s('plates')).toFixed(2) + 'ms', 'worst', Math.max(...r.map(x => x.worst)).toFixed(0) + 'ms'); }
  for (const [k, v] of Object.entries(kinds).sort((a, b) => b[1].length - a[1].length).slice(0, 25)) console.log(String(v.length).padStart(7), k, ' e.g.', v.slice(0, 6).join(' '));
  if (process.env.BP_OUT) fs.writeFileSync(process.env.BP_OUT, JSON.stringify({ total, first, seconds: (Date.now() - t0) / 1000, rows, shapes, holeStruts, problems: problems.slice(0, 2000) }, null, 1));
  process.exit(sum('bad') ? 1 : 0);
}
