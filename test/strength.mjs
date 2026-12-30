// Compares the strength page's solver with textbook answers. node test/strength.mjs
import { mesh } from '../docs/mesh.js';
import fs from 'node:fs';
import { test } from '../docs/strength.js';
import { readDXF, round, area } from '../docs/dxf.js';
import { stretch, bend, factor, vonMises } from '../docs/solve.js';
const circle = (x, y, r, n = 180) => Array.from({ length: n }, (_, i) => [x + r * Math.cos(2 * Math.PI * i / n), y + r * Math.sin(2 * Math.PI * i / n)]);
const rect = (x, y, w, h) => [[x, y], [x + w, y], [x + w, y + h], [x, y + h]];
let bad = 0;
const near2 = (name, got, want, tol) => check(name, got, want, tol, 'expected');
const check = (name, got, want, tol, by = 'textbook') => { const off = got / want - 1; if (!(Math.abs(off) <= tol)) bad++; console.log((Math.abs(off) <= tol ? 'ok ' : 'BAD'), name.padEnd(58), got.toPrecision(4).padStart(9), by, want.toPrecision(4).padStart(9), (100 * off).toFixed(1) + '%'); };
const E = 68900, nu = 0.33, near = (v, w) => Math.abs(v - w) < 1e-6;
// Spreads a pull per mm along the plate edges that `on` picks.
const pull = (model, on, fx, fy) => { const f = new Float64Array(model.pts.length * 2); for (const [a, c, b] of model.rim) if (on(model.pts[a]) && on(model.pts[b])) { const l = Math.hypot(model.pts[a][0] - model.pts[b][0], model.pts[a][1] - model.pts[b][1]); for (const [n, w] of [[a, 1 / 6], [c, 4 / 6], [b, 1 / 6]]) { f[2 * n] += w * l * fx; f[2 * n + 1] += w * l * fy; } } return f; };
const held = (model, on, dofs) => model.pts.flatMap((p, n) => on(p, n) ? dofs.map(k => [n, k, 1e12]) : []);

{ // A bar sticking out of a wall, pushed at its end in its own plane.
  const L = 100, h = 10, t = 3, P = 50, m = stretch(mesh([rect(0, 0, L, h)], 1.5), { E, nu, t });
  const f = pull(m, p => near(p[0], L), 0, -1), sum = f.reduce((a, b) => a + b); f.forEach((v, i) => { f[i] = -P * v / sum; }); // (the corners are cut off by a hair)
  const u = factor(m.pts, m.elements, 2, held(m, p => p[0] < 0.3, [0, 1]))(f), I = t * h ** 3 / 12, G = E / 2 / (1 + nu);
  let tip = 0; m.pts.forEach((p, n) => { if (near(p[0], L)) tip = Math.max(tip, -u[2 * n + 1]); });
  check('bar pushed in its plane: how far it moves (mm)', tip, P * L ** 3 / 3 / E / I + 1.2 * P * L / G / h / t, 0.01);
  const s = vonMises(m.stress(u)); let top = 0; m.pts.slice(0, m.corners).forEach((p, n) => { if (near(p[1], h) && Math.abs(p[0] - L / 2) < 1) top = Math.max(top, s[n] / ((L - p[0]) / (L / 2))); });
  check('bar pushed in its plane: stress halfway (MPa)', top, P * L / 2 * h / 2 / I, 0.02);
}
for (const h of [1.5, 1]) { // A hole in a wide strip that is pulled: three times the stress at its edge.
  const W = 120, r = 6, t = 1, m = stretch(mesh([rect(-W / 2, -W / 2, W, W), circle(0, 0, r)], h), { E, nu, t });
  const f = pull(m, p => near(p[0], W / 2), 10, 0), g = pull(m, p => near(p[0], -W / 2), -10, 0); f.forEach((_, i) => { f[i] += g[i]; });
  const u = factor(m.pts, m.elements, 2, held(m, () => true, [0, 1]).map(([n, k]) => [n, k, 1e-4]))(f), s = vonMises(m.stress(u));
  check(`hole in a pulled strip, ${h} mm triangles: peak stress (MPa)`, Math.max(...s), 30.3, 0.06);
}
{ // A round plate held all round its edge, pushed at right angles in the middle and all over.
  const R = 50, t = 3, m0 = mesh([circle(0, 0, R, 720)], 2), m = bend(m0, { E, nu, t }), D = E * t ** 3 / 12 / (1 - nu * nu);
  const solve = factor(m.pts, m.elements, 3, held(m, p => Math.hypot(...p) > R - 0.02, [0, 1, 2])), f = new Float64Array(m.pts.length * 3), g = f.slice();
  let c = 0; m.pts.forEach((p, n) => { if (Math.hypot(...p) < Math.hypot(...m.pts[c])) c = n; }); f[3 * c] = 100;
  for (const T of m0.tris) { const [a, b, d] = T.map(n => m.pts[n]), A = ((b[0] - a[0]) * (d[1] - a[1]) - (b[1] - a[1]) * (d[0] - a[0])) / 2; for (const n of T) g[3 * n] += 0.05 * A / 3; }
  check('round plate, pushed in the middle: how far it moves (mm)', solve(f)[3 * c], 100 * R * R / 16 / Math.PI / D, 0.02);
  const u = solve(g); check('round plate, pushed all over: how far it moves (mm)', u[3 * c], 0.05 * R ** 4 / 64 / D, 0.02);
  const M = 0.05 * R * R / 16 * (1 + nu); check('round plate, pushed all over: stress in the middle (MPa)', vonMises(m.stress(u))[c], 6 * M / t / t, 0.02);
}
{ // The same bar as above, pushed sideways.
  const L = 100, h = 10, t = 3, P = 5, m = bend(mesh([rect(0, 0, L, h)], 1.5), { E, nu: 0, t }), f = new Float64Array(m.pts.length * 3);
  const end = m.pts.map((p, n) => n).filter(n => near(m.pts[n][0], L)); end.forEach(n => { f[3 * n] = P / end.length; });
  const u = factor(m.pts, m.elements, 3, held(m, p => near(p[0], 0), [0, 1, 2]))(f), I = h * t ** 3 / 12;
  check('bar pushed sideways: how far it moves (mm)', Math.max(...end.map(n => u[3 * n])), P * L ** 3 / 3 / E / I, 0.02);
}
{ // From a drawing to an answer: a strap with a hole at each end, one bolted down, the other pulled.
  const tag = (...a) => a.map(([c, v]) => c + '\n' + v).join('\n') + '\n', part = (type, v) => tag([0, type], [8, '0'], ...Object.entries(v).map(([c, x]) => [+c, x]));
  const drawing = (unit, k, turn) => { // lines, arcs and circles in mixed-up order and direction
    const seg = [part('LINE', { 10: 0, 20: -10 * k, 11: 80 * k, 21: -10 * k }), part('ARC', { 10: 80 * k, 20: 0, 40: 10 * k, 50: 270, 51: 90 }), part('LINE', { 10: 0, 20: 10 * k, 11: 80 * k, 21: 10 * k }), part('ARC', { 10: 0, 20: 0, 40: 10 * k, 50: 90, 51: 270 }), part('CIRCLE', { 10: 80 * k, 20: 0, 40: 3 * k }), part('CIRCLE', { 10: 0, 20: 0, 40: 3 * k })];
    return tag([0, 'SECTION'], [2, 'HEADER'], [9, '$INSUNITS'], [70, unit], [0, 'ENDSEC'], [0, 'SECTION'], [2, 'ENTITIES']) + seg.slice(turn).concat(seg.slice(0, turn)).join('') + tag([0, 'ENDSEC'], [0, 'EOF']);
  };
  let first = 0;
  for (const [unit, k, turn] of [[4, 1, 0], [1, 1 / 25.4, 2], [4, 1, 5]]) {
    const { loops } = readDXF(drawing(unit, k, turn)); near2(`drawing in ${unit === 4 ? 'mm' : 'inches'}: area (mm2)`, Math.abs(area(loops[0])) - Math.abs(area(loops[1])) - Math.abs(area(loops[2])), 80 * 20 + Math.PI * 100 - 2 * Math.PI * 9, 0.005);
    const at = i => round(loops[i]).x, right = at(1) > 40 ? 1 : 2, setup = { held: [3 - right], push: { hole: right, angle: 0 }, every: false, side: false, nu, t: 3, holes: [1, 2] };
    // Halfway along the strap the pull is even: force / (width x thickness).
    const r = test({ id: unit + ' ' + turn, loops }, setup); let mid = 0; r.pts.forEach((p, n) => { if (Math.abs(p[0] - 40) < 1) mid = Math.max(mid, r.stress[n]); });
    near2('  pulled strap: stress halfway for 1 N (MPa)', mid, 1 / 60, 0.02); first ||= r.top; near2('  the same answer however it is drawn', r.top, first, 0.05);
    const push = test({ id: unit + ' ' + turn, loops }, { ...setup, push: { hole: right, angle: Math.PI / 2 } }); let bent = 0; push.pts.forEach((p, n) => { if (Math.abs(p[0] - 40) < 0.7) bent = Math.max(bent, push.stress[n]); });
    near2('  strap pushed across: stress halfway for 1 N (MPa)', bent, 40 * 10 / (3 * 20 ** 3 / 12), 0.03);
    near2('  worst direction is no better than across', test({ id: unit + ' ' + turn, loops }, { ...setup, every: true }).top / push.top, 1, 0.03);
  }
}
{ // How far the page's answer is from one with much finer triangles: up to a fifth.
  const demos = JSON.parse(fs.readFileSync(new URL('../docs/demo.json', import.meta.url)));
  for (const d in demos) for (const side of [false, true]) {
    const loops = demos[d], holes = loops.map((l, i) => i && round(l) && round(l).r < 3 ? i : 0).filter(Boolean), go = h => test({ id: d, loops }, { held: holes.slice(0, 2), push: { hole: holes[5], angle: 1 }, every: false, side, nu, t: 3, holes, h });
    near2(`${d}, pushed ${side ? 'from the side' : 'along'}: worst stress, against finer triangles`, go().top, go(0.7).top, 0.2);
  }
}
process.exit(bad ? 1 : 0);
