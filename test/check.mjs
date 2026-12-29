// Checks a pocketed plate from scratch. Shares no code with BluePocket.fs.
const TAU = 2 * Math.PI, hyp = Math.hypot;
const at = (c, t) => c.arc ? [c.cx + c.r * Math.cos(c.a0 + c.sw * t), c.cy + c.r * Math.sin(c.a0 + c.sw * t)] : [c.x0 + (c.x1 - c.x0) * t, c.y0 + (c.y1 - c.y0) * t];
const length = c => c.arc ? c.r * Math.abs(c.sw) : hyp(c.x1 - c.x0, c.y1 - c.y0);
const heading = (c, t) => c.arc ? c.a0 + c.sw * t + Math.sign(c.sw) * TAU / 4 : Math.atan2(c.y1 - c.y0, c.x1 - c.x0);
function onArc(c, x, y) { let d = (Math.atan2(y - c.cy, x - c.cx) - c.a0) * Math.sign(c.sw) % TAU; if (d < 0) d += TAU; return d <= Math.abs(c.sw) + 1e-12; }
function toCurve(c, x, y) {
  if (c.arc) {
    const d = Math.min(hyp(x - c.p[0], y - c.p[1]), hyp(x - c.q[0], y - c.q[1]));
    return onArc(c, x, y) ? Math.min(d, Math.abs(hyp(x - c.cx, y - c.cy) - c.r)) : d;
  }
  const dx = c.x1 - c.x0, dy = c.y1 - c.y0, t = Math.max(0, Math.min(1, ((x - c.x0) * dx + (y - c.y0) * dy) / (dx * dx + dy * dy)));
  return hyp(x - c.x0 - t * dx, y - c.y0 - t * dy);
}
function prep(c) {
  const p = at(c, 0), q = at(c, 1), m = [];
  const n = c.arc ? Math.ceil(Math.abs(c.sw) / 0.7) + 1 : 1; // points used to spot crossings
  for (let i = 0; i <= n; i++) m.push(at(c, i / n));
  let b = c.arc ? [c.cx - c.r, c.cy - c.r, c.cx + c.r, c.cy + c.r] : [Math.min(p[0], q[0]), Math.min(p[1], q[1]), Math.max(p[0], q[0]), Math.max(p[1], q[1])];
  return { ...c, p, q, m, b };
}
const boxGap = (a, b) => Math.max(a[0] - b[2], b[0] - a[2], a[1] - b[3], b[1] - a[3]);
// Exact distance between two curves that do not cross.
function between(a, b) {
  let d = Math.min(toCurve(b, ...a.p), toCurve(b, ...a.q), toCurve(a, ...b.p), toCurve(a, ...b.q));
  if (a.arc && b.arc) {
    const dx = b.cx - a.cx, dy = b.cy - a.cy, l = hyp(dx, dy);
    if (l > 1e-9) for (const s of [1, -1]) { const x = a.cx + s * a.r * dx / l, y = a.cy + s * a.r * dy / l; if (onArc(a, x, y)) d = Math.min(d, toCurve(b, x, y)); const X = b.cx + s * b.r * dx / l, Y = b.cy + s * b.r * dy / l; if (onArc(b, X, Y)) d = Math.min(d, toCurve(a, X, Y)); }
  } else if (a.arc || b.arc) {
    const [c, s] = a.arc ? [a, b] : [b, a], dx = s.x1 - s.x0, dy = s.y1 - s.y0, t = ((c.cx - s.x0) * dx + (c.cy - s.y0) * dy) / (dx * dx + dy * dy);
    if (t >= 0 && t <= 1) d = Math.min(d, toCurve(c, s.x0 + t * dx, s.y0 + t * dy));
  }
  return d;
}
const outlinePts = loop => loop.flatMap(c => { const n = c.arc ? Math.max(4, Math.ceil(Math.abs(c.sw) * 24)) : 1; return Array.from({ length: n }, (_, i) => at(c, i / n)); });
const shoelace = p => { let a = 0; for (let i = 0, j = p.length - 1; i < p.length; j = i++) a += p[j][0] * p[i][1] - p[i][0] * p[j][1]; return a / 2; };
function inside(p, x, y) { let k = false; for (let i = 0, j = p.length - 1; i < p.length; j = i++) if ((p[i][1] > y) !== (p[j][1] > y) && x < (p[j][0] - p[i][0]) * (y - p[i][1]) / (p[j][1] - p[i][1]) + p[i][0]) k = !k; return k; }

// Exact area: the corner-to-corner polygon plus the slice between each arc and its chord.
const exactArea = cs => cs.reduce((a, c) => a + (c.p[0] * c.q[1] - c.q[0] * c.p[1]) / 2 + (c.arc ? c.r * c.r * (c.sw - Math.sin(c.sw)) / 2 : 0), 0);

const TOL = 5e-3; // mm: how far off anything may be

export function checkPlate(plate, result, info) {
  const bad = [], o = plate.o, thin = plate.struts.length || o.connect || o.pattern === 'FRAME' ? Math.min(o.rib, o.strut) : o.rib, fail = (what, v) => { if (bad.length < 6) bad.push(what + (v === undefined ? '' : ' ' + (typeof v === 'number' ? v.toFixed(4) : v))); };
  const loops = plate.loops.map(l => l.map(prep)), polys = loops.map(outlinePts);
  const walls = [];
  loops.forEach((l, i) => {
    let w = 0;
    if (i > 0) { const xs = l.flatMap(c => c.arc && Math.abs(c.sw) > 6 ? [c.b[0], c.b[2]] : outlinePts([c]).map(p => p[0]).concat(c.q[0])), ys = l.flatMap(c => c.arc && Math.abs(c.sw) > 6 ? [c.b[1], c.b[3]] : outlinePts([c]).map(p => p[1]).concat(c.q[1])); w = Math.max(Math.max(...xs) - Math.min(...xs), Math.max(...ys) - Math.min(...ys)); }
    const need = i === 0 || w > o.bigHole + 0.02 ? o.margin : w > o.bigHole - 0.02 ? Math.min(o.margin, o.ring) : o.ring;
    for (const c of l) walls.push({ c, need, what: i ? 'hole' : 'outline' });
  });
  for (const l of plate.keeps) for (const c of l) walls.push({ c: prep(c), need: 0, what: 'keep' });
  for (const s of plate.struts) walls.push({ c: prep(s), need: o.strut / 2, what: 'strut' });
  const keepPolys = plate.keeps.map(l => { const curves = l.map(prep); return { curves, pts: outlinePts(curves) }; });
  const pockets = result.pockets.map(p => { const cs = p.curves.map(prep); const pts = outlinePts(cs); const b = [Infinity, Infinity, -Infinity, -Infinity]; for (const q of pts) { b[0] = Math.min(b[0], q[0]); b[1] = Math.min(b[1], q[1]); b[2] = Math.max(b[2], q[0]); b[3] = Math.max(b[3], q[1]); } return { cs, pts, b, area: p.area }; });
  // Two pockets on either side of a narrow slot, edge or solid area: that wall is set by the ring, border or area, not the strut.
  const acrossHole = (c, e) => {
    let best = Infinity, s, t; const A = Array.from({ length: 41 }, (_, i) => at(c, i / 40)), B = Array.from({ length: 41 }, (_, i) => at(e, i / 40));
    for (const a of A) for (const b of B) { const d = hyp(a[0] - b[0], a[1] - b[1]); if (d < best) { best = d; s = a; t = b; } }
    for (let i = 1; i < 40; i++) { const x = s[0] + (t[0] - s[0]) * i / 40, y = s[1] + (t[1] - s[1]) * i / 40; if (!inside(polys[0], x, y) || polys.slice(1).some(p => inside(p, x, y)) || keepPolys.some(k => inside(k.pts, x, y))) return true; }
    return false;
  };
  let total = 0;
  for (const p of pockets) {
    const n = p.cs.length;
    let whole = n === 1 && p.cs[0].arc && Math.abs(Math.abs(p.cs[0].sw) - TAU) < 1e-9;
    for (let i = 0; i < n; i++) {
      const c = p.cs[i], g = p.cs[(i + 1) % n];
      if (![...c.p, ...c.q].every(Number.isFinite)) fail('not a number');
      if (length(c) < 1e-3) fail('tiny edge', length(c));
      if (hyp(c.q[0] - g.p[0], c.q[1] - g.p[1]) > 1e-6) fail('open outline', hyp(c.q[0] - g.p[0], c.q[1] - g.p[1]));
      if (c.arc && c.sw > 0 && c.r < 0.99 * o.radius - TOL && length(c) > 0.05) /* on a shorter arc the radius is only rounding */ fail('corner too tight for the tool', c.r);
      if (!whole && o.radius > 0) { let t = (heading(g, 0) - heading(c, 1)) % TAU; if (t > Math.PI) t -= TAU; if (t < -Math.PI) t += TAU; if (t < -0.12 && !plate.keeps.length || t > 0.12 && o.radius > 0.25 || t > 0.3) fail('sharp corner', t); }
    }
    const a = exactArea(p.cs);
    if (a <= 0) fail('inside out');
    if (Math.abs(a - p.area) > 1e-5 * p.area + 0.02) fail('area is off', a - p.area);
    if (p.area < o.minArea - 1e-6) fail('pocket under the minimum size', p.area);
    total += p.area;
    const [x, y] = p.pts[0];
    if (!inside(polys[0], x, y)) fail('pocket outside the plate');
    for (let i = 1; i < polys.length; i++) if (inside(polys[i], x, y)) fail('pocket inside a hole'); else if (inside(p.pts, ...polys[i][0])) fail('hole left floating');
    for (const k of keepPolys) {
      // Pockets may touch these, so test with the points farthest from the shared edge.
      const off = (q, edge) => Math.min(...edge.map(e => toCurve(e, ...q))), far = (pts, edge) => pts.reduce((m, q) => { const d = off(q, edge); return d > m.d ? { d, q } : m; }, { d: 0.05, q: null }).q;
      const a = far(p.pts, k.curves), b = far(k.pts, p.cs);
      if (a && inside(k.pts, ...a) || b && inside(p.pts, ...b)) fail('pocket in a solid area');
    }
    for (const s of plate.struts) if (inside(p.pts, ...at(s, 0.5)) || inside(p.pts, ...at(s, 0))) fail('strut cut');
    for (const { c, need, what } of walls) {
      if (boxGap(c.b, p.b) > need) continue;
      for (const e of p.cs) if (boxGap(c.b, e.b) <= need) { const d = between(c, e); if (d < need - TOL) fail(what + ' too close: ' + d.toFixed(4) + ' <', need); }
    }
    // Two sides of one pocket facing each other through a thin wall.
    if (n > 5) for (let i = 0; i < n; i++) for (let j = i + 2; j < n; j++) {
      const c = p.cs[i], e = p.cs[j];
      if (!(c.arc && e.arc && c.sw > 0 && e.sw > 0)) continue;
      const dx = e.cx - c.cx, dy = e.cy - c.cy, l = hyp(dx, dy), d = l - c.r - e.r;
      if (d < thin - 0.01 && d > 1e-6 && onArc(c, c.cx + dx, c.cy + dy) && onArc(e, e.cx - dx, e.cy - dy) && !acrossHole(c, e)) fail('thin wall inside a pocket: ' + d.toFixed(3) + ' <', thin);
    }
  }
  for (let i = 0; i < pockets.length; i++) for (let j = i + 1; j < pockets.length; j++) {
    const a = pockets[i], b = pockets[j];
    if (boxGap(a.b, b.b) > o.rib) continue;
    if (inside(a.pts, ...b.pts[0]) || inside(b.pts, ...a.pts[0])) fail('pockets overlap');
    for (const c of a.cs) if (boxGap(c.b, b.b) <= o.rib) for (const e of b.cs) if (boxGap(c.b, e.b) <= o.rib) { const d = between(c, e); if (d < thin - TOL) { if (!acrossHole(c, e)) fail('rib too thin: ' + d.toFixed(4) + ' <', thin); } }
  }
  const area = Math.abs(exactArea(loops[0])) - loops.slice(1).reduce((s, l) => s + Math.abs(exactArea(l)), 0);
  if (Math.abs(area - info.area) > 1e-6 * area) fail('plate area is off', info.area - area);
  if (Math.abs(total - Math.max(0, result.removed)) > 1e-6 * (1 + total)) fail('removed area is off');
  // A mirrored plate must get mirrored pockets.
  for (const [on, axis, mid] of [[result.mirrorX, 0, info.mx], [result.mirrorY, 1, info.my]]) if (on) {
    const key = (x, y) => Math.round(x * 5) + ',' + Math.round(y * 5), seen = new Map();
    const mids = pockets.map(p => [(p.b[0] + p.b[2]) / 2, (p.b[1] + p.b[3]) / 2, p.area]);
    for (const m of mids) for (const dx of [-0.1, 0.1]) for (const dy of [-0.1, 0.1]) { const k = key(m[0] + dx, m[1] + dy); if (!seen.has(k)) seen.set(k, []); seen.get(k).push(m); }
    for (const m of mids) { const q = [...m]; q[axis] = 2 * mid - q[axis]; if (!(seen.get(key(q[0], q[1])) || []).some(z => hyp(z[0] - q[0], z[1] - q[1]) < 0.1 && Math.abs(z[2] - q[2]) < 0.05 + 3e-3 * q[2])) { fail('not mirrored'); break; } }
  }
  return bad;
}

// A second, cruder check: paint the plate on a grid and see that what is left is one piece.
export function rasterCheck(plate, result, cellsAcross = 420) {
  const polys = plate.loops.map(l => outlinePts(l.map(prep))), pk = result.pockets.map(p => outlinePts(p.curves.map(prep)));
  const xs = polys[0].map(p => p[0]), ys = polys[0].map(p => p[1]), x0 = Math.min(...xs), y0 = Math.min(...ys), w = Math.max(...xs) - x0, h = Math.max(...ys) - y0;
  const thin = Math.min(plate.o.rib, plate.o.ring, plate.o.margin, 0.4), q = Math.max(Math.max(w, h) / 1600, Math.min(Math.max(w, h) / cellsAcross, thin / 3));
  const W = Math.ceil(w / q) + 2, H = Math.ceil(h / q) + 2, g = new Uint8Array(W * H);
  for (let j = 0; j < H; j++) {
    const y = y0 + (j - 0.5) * q, cut = [];
    for (const p of [...polys, ...pk]) for (let i = 0, k = p.length - 1; i < p.length; k = i++) if ((p[i][1] > y) !== (p[k][1] > y)) cut.push((p[k][0] - p[i][0]) * (y - p[i][1]) / (p[k][1] - p[i][1]) + p[i][0]);
    cut.sort((a, b) => a - b);
    for (let c = 0; c + 1 < cut.length; c += 2) for (let i = Math.ceil((cut[c] - x0) / q + 0.5); i <= (cut[c + 1] - x0) / q + 0.5; i++) g[j * W + i] = 1;
  }
  let filled = 0; for (const v of g) filled += v;
  let best = 0, seen = 0; const stack = [];
  for (let s = 0; s < g.length; s++) if (g[s] === 1) { let k = 0; g[s] = 2; stack.push(s); while (stack.length) { const c = stack.pop(); k++; for (const d of [1, -1, W, -W]) if (g[c + d] === 1) { g[c + d] = 2; stack.push(c + d); } } best = Math.max(best, k); seen++; }
  return { area: filled * q * q, loose: (filled - best) / filled, pieces: seen, q };
}
