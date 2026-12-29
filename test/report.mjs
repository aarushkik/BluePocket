// node test/report.mjs <run.json>: writes results/million.md from a saved run (BP_OUT=run.json).
import fs from 'node:fs';
import { fileURLToPath } from 'node:url';
import { PATTERNS, STRUTS } from './plates.mjs';
const d = JSON.parse(fs.readFileSync(process.argv[2], 'utf8')), here = p => fileURLToPath(new URL(p, import.meta.url)), n = x => x.toLocaleString('en-US');
const sum = (f, t = () => true) => Object.entries(d.rows).filter(([k]) => t(k)).reduce((s, [, r]) => s + r[f], 0);
const row = (name, t) => `| ${name} | ${n(sum('plates', t))} | ${n(sum('pockets', t))} | ${n(sum('bad', t))} | ${n(sum('failed', t))} | ${n(sum('empty', t))} |`;
const head = '| | Plates | Pockets checked | Plates with a mistake | Pockets left solid | Plates with no pockets |\n| --- | --- | --- | --- | --- | --- |';
fs.writeFileSync(here('../results/million.md'), `# ${n(d.total)} random plates

${head}
${row('**Everything**', () => true)}

By pattern:

${head}
${PATTERNS.map(p => row(p[0] + p.slice(1).toLowerCase(), k => k.startsWith(p + '|'))).join('\n')}

By kind of extra strut:

${head}
${STRUTS.map(s => row(s[0].toUpperCase() + s.slice(1), k => k.endsWith('|' + s))).join('\n')}

Struts per hole: ${Object.entries(d.holeStruts).map(([k, v]) => `${k} on ${n(v)} plates`).join(', ')}.

Outlines: ${Object.entries(d.shapes).map(([k, v]) => `${k} ${n(v)}`).join(', ')}.

- **Plates with a mistake** broke a rule by more than 0.005 mm.
- **Pockets left solid** are ones BluePocket could not outline cleanly, so it skipped them rather than cut them wrong.
- **Plates with no pockets** had random settings that left no room, such as heavy struts on a tiny plate.
- Strut width, border, hole ring, corner radius and pocket size are random on every plate. Symmetry, solid areas, rotated plates and trying several layouts are mixed in.
`);
