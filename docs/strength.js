// How strong a plate is: where it gives way first, and at what push.
import { mesh } from './mesh.js';
import { stretch, bend, factor, vonMises } from './solve.js';
import { area, round } from './dxf.js';

const left = loops => Math.abs(area(loops[0])) - loops.slice(1).reduce((s, l) => s + Math.abs(area(l)), 0); // what is left of the plate
const sizeOf = (loops, count) => Math.max(0.5, Math.min(3, Math.sqrt(left(loops) / 0.433 / count))); // triangles for about that many
const seen = new Map(); // meshes and factorizations of the last few plates
const keep = (key, make) => { if (!seen.has(key)) { if (seen.size > 10) seen.delete(seen.keys().next().value); seen.set(key, make()); } return seen.get(key); };

// plate: { id, loops }, setup: { held: [loop numbers], push: { hole, angle }, side: from the side?, every: try every hole?, nu, t }
// Stresses are for a push of 1 N on a plate of stiffness 1 MPa, so changing the material needs no new solve.
export function test(plate, setup) {
  const { side, nu, t, held } = setup, all = left(plate.loops), h = setup.h || sizeOf(plate.loops, 20000);
  const m = keep(plate.id + '|mesh' + h, () => mesh(plate.loops, h)), name = [plate.id, side, nu, t, h].join('|');
  const model = keep(name, () => (side ? bend : stretch)(m, { E: 1, nu, t })), dof = model.dof;
  // Points on the edge of a hole, with the length of edge each one stands for.
  const edge = hole => {
    const w = new Map(), add = (n, v) => w.set(n, (w.get(n) || 0) + v), c = m.loopOf;
    if (side) m.pts.forEach((p, n) => { if (c[n] === hole) add(n, 1); });
    else for (const [a, k, b] of model.rim) if (c[a] === hole && c[b] === hole) { const l = Math.hypot(m.pts[a][0] - m.pts[b][0], m.pts[a][1] - m.pts[b][1]); add(a, l / 6); add(k, 4 * l / 6); add(b, l / 6); }
    return w;
  };
  const solve = keep(name + '|' + held.join(), () => factor(model.pts, model.elements, dof, held.flatMap(l => [...edge(l).keys()].flatMap(n => Array.from({ length: dof }, (_, k) => [n, k, 1e7])))));
  if (!solve) return { error: 'Bolt down at least one hole, so the plate has something to push against.' };
  // A bolt pushes on the half of the hole it leans on.
  const force = (hole, dir) => {
    const f = new Float64Array(model.pts.length * dof), c = round(plate.loops[hole]) || middle(plate.loops[hole]); let sum = 0; const list = [];
    for (const [n, w] of edge(hole)) { const dx = model.pts[n][0] - c.x, dy = model.pts[n][1] - c.y, l = Math.hypot(dx, dy) || 1, v = side || !dir ? w : w * Math.max(0, (dx * dir[0] + dy * dir[1]) / l); sum += v; list.push([n, v]); }
    return [f, list, sum];
  };
  const run = (hole, dir, lean) => {
    const [f, list, sum] = force(hole, lean ? dir : null); if (!(sum > 0)) return null;
    for (const [n, v] of list) if (side) f[3 * n] += v / sum; else { f[2 * n] += v / sum * dir[0]; f[2 * n + 1] += v / sum * dir[1]; }
    const u = solve(f); let moves = 0; for (const [n, v] of list) moves += v / sum * (side ? u[3 * n] : u[2 * n] * dir[0] + u[2 * n + 1] * dir[1]);
    return { s: model.stress(u), moves, u };
  };
  // Under the head of a bolt the stress depends on how it is tightened, so those points don't count.
  const under = hole => { const c = round(plate.loops[hole]); return c ? { x: c.x, y: c.y, far: (c.r + Math.max(2, 1.3 * h)) ** 2 } : null; };
  const holes = setup.every ? setup.holes.filter(i => !held.includes(i)) : [setup.push.hole];
  const clear = (ok, hole) => { const c = under(hole), out = ok.slice(); if (c) m.pts.forEach((p, n) => { if ((p[0] - c.x) ** 2 + (p[1] - c.y) ** 2 < c.far) out[n] = 0; }); return out; };
  const open = held.reduce(clear, new Uint8Array(m.pts.length).fill(1)), counts = ([hole]) => clear(open, hole);
  const stress = new Float64Array(m.pts.length); let worst = null, last = null;
  const peak = (v, ok) => { let k = -1; for (let n = 0; n < v.length; n++) if (ok[n] && (k < 0 || v[n] > v[k])) k = n; return k; };
  for (const hole of holes) {
    const ok = counts([hole]);
    if (!setup.every || side) {
      const a = setup.push.angle, r = run(hole, [Math.cos(a), Math.sin(a)], true); if (!r) continue;
      const v = vonMises(r.s), k = peak(v, ok); if (k < 0) continue;
      if (!worst || v[k] > worst.v) { worst = { hole, angle: a, v: v[k] }; last = r; }
      for (let n = 0; n < v.length; n++) if (ok[n]) stress[n] = Math.max(stress[n], v[n]);
    } else {
      const x = run(hole, [1, 0]), y = run(hole, [0, 1]); if (!x || !y) continue;
      const mix = new Float64Array(x.s.length);
      for (let i = 0; i < 12; i++) {
        const a = i * Math.PI / 12, c = Math.cos(a), s = Math.sin(a); for (let n = 0; n < mix.length; n++) mix[n] = c * x.s[n] + s * y.s[n];
        const v = vonMises(mix), k = peak(v, ok); if (k < 0) continue;
        if (!worst || v[k] > worst.v) { worst = { hole, angle: a, v: v[k] }; }
        for (let n = 0; n < v.length; n++) if (ok[n]) stress[n] = Math.max(stress[n], v[n]);
      }
    }
  }
  if (!worst) return { error: 'There is no free hole to push on. Click a bolted hole to free it.' };
  if (!last) last = run(worst.hole, [Math.cos(worst.angle), Math.sin(worst.angle)], true);
  // How every point moves, for the picture.
  const shift = side ? null : last.u.slice(0, 2 * m.pts.length);
  // The three worst spots, apart from each other.
  const order = [...stress.keys()].sort((a, b) => stress[b] - stress[a]), spots = [], apart = 0.09 * Math.hypot(...size(plate.loops[0]));
  for (const n of order) { if (spots.length === 3 || stress[n] < 0.5 * stress[order[0]]) break; if (spots.every(q => Math.hypot(q.x - m.pts[n][0], q.y - m.pts[n][1]) > apart)) spots.push({ n, x: m.pts[n][0], y: m.pts[n][1], part: stress[n] / stress[order[0]] }); }
  return { pts: m.pts, tris: m.tris, stress, top: stress[order[0]], moves: Math.abs(last.moves), shift, worst, spots, area: all, h };
}

// The same plate without its pockets: only the outline and the round holes stay.
export function compare(plate, setup, holes) {
  const loops = [plate.loops[0], ...holes.map(i => plate.loops[i])]; if (loops.length === plate.loops.length) return null;
  const at = i => holes.indexOf(i) + 1;
  return test({ id: plate.id + '|solid', loops }, { ...setup, h: sizeOf(loops, 9000), held: setup.held.map(at), holes: holes.map(at), push: { ...setup.push, hole: at(setup.push.hole) } });
}

const size = l => { const x = l.map(p => p[0]), y = l.map(p => p[1]); return [Math.max(...x) - Math.min(...x), Math.max(...y) - Math.min(...y)]; };
const middle = l => ({ x: l.reduce((s, p) => s + p[0], 0) / l.length, y: l.reduce((s, p) => s + p[1], 0) / l.length });
