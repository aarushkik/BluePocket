// Breaks BluePocket on purpose, one way at a time, and makes sure the checker notices.
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';
const src = fs.readFileSync(process.env.BP_CORE || fileURLToPath(new URL('../BluePocket.fs', import.meta.url)), 'utf8');
const breaks = [
  ['ribs 0.05 mm too thin', 'const h = o.rib / 2 + o.radius + BP_NUDGE;', 'const h = o.rib / 2 + o.radius - 0.025;'],
  ['border 0.05 mm too thin', '(isOuter || big ? o.margin : o.ring) + o.radius)', '(isOuter || big ? o.margin - 0.05 : o.ring) + o.radius)'],
  ['hole rings 0.05 mm too thin', '(isOuter || big ? o.margin : o.ring) + o.radius)', '(isOuter || big ? o.margin : o.ring - 0.05) + o.radius)'],
  ['drawn struts 0.05 mm too thin', 'o.strut / 2 + o.radius + 1e-4', 'o.strut / 2 - 0.025 + o.radius + 1e-4'],
  ['holes left floating', 'if (a > -1e-4)\n                    continue;', 'if (a > -1e4)\n                    continue;'],
  ['necks not widened', 'added = bpNecks(loops, o.radius, plate.thin);', 'added = [];'],
  ['wrong corner radius', 'const g = bpGrow(loop, o.radius);', 'const g = bpGrow(loop, o.radius * 0.98);'],
  ['mirror 0.2 mm off', 'bpMirrorPocket(p, plate.mx, plate.my, true, false)', 'bpMirrorPocket(p, plate.mx + 0.1, plate.my, true, false)'],
  ['solid areas ignored', 'field = bpAddLoop(field, loop, o.radius);', ''],
];
let missed = 0;
const run = file => new Promise(res => { let out = ''; const c = spawn(process.execPath, [fileURLToPath(new URL('run.mjs', import.meta.url)), '4500'], { env: { ...process.env, BP_CORE: file } }); c.stdout.on('data', d => out += d); c.on('close', code => res({ out, code })); });
for (const [name, a, b] of breaks) {
  if (src.split(a).length !== 2) throw new Error('cannot apply: ' + name);
  const file = path.join(os.tmpdir(), 'bp-mutant.fs'); fs.writeFileSync(file, src.replace(a, b));
  const { out, code } = await run(file); if (code === 0) missed++;
  console.log((code ? 'caught' : 'MISSED').padEnd(7), name, '-', out.split('\n')[0].replace(/^.*?: /, '').replace(/,.*/, '')); fs.unlinkSync(file);
}
process.exit(missed ? 1 : 0);
