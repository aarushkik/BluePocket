// Reads the outlines in a DXF drawing: a list of closed loops of points [x, y] in mm.
const UNIT = { 1: 25.4, 2: 304.8, 4: 1, 5: 10, 6: 1000 };

export function readDXF(text, scale) {
  const lines = text.split(/\r\n|\r|\n/), tags = [];
  for (let i = 0; i + 1 < lines.length; i += 2) tags.push([+lines[i], lines[i + 1].trim()]);
  let unit = 0; const at = tags.findIndex(t => t[0] === 9 && t[1] === '$INSUNITS'); if (at >= 0) unit = +tags[at + 1][1];
  const from = tags.findIndex((t, i) => t[0] === 2 && t[1] === 'ENTITIES' && tags[i - 1]?.[1] === 'SECTION');
  if (from < 0) throw new Error('This file has no drawing in it. Export the flat face of your plate as a DXF and drop that here.');
  const items = []; for (let i = from + 1; i < tags.length && tags[i][1] !== 'ENDSEC'; i++) { if (tags[i][0] === 0) items.push({ type: tags[i][1], tags: [] }); else items.at(-1)?.tags.push(tags[i]); }
  const paths = []; let poly = null;
  const get = (e, c, d = 0) => { const t = e.tags.find(t => t[0] === c); return t ? +t[1] : d; }, all = (e, c) => e.tags.filter(t => t[0] === c).map(t => +t[1]);
  for (const e of items) {
    const mirror = get(e, 230, 1) < 0 ? -1 : 1, x = get(e, 10), y = get(e, 20), r = get(e, 40), rad = Math.PI / 180; let p = null;
    if (e.type === 'LINE') p = [[x, y], [get(e, 11), get(e, 21)]];
    else if (e.type === 'CIRCLE') p = arc(x, y, r, 0, 2 * Math.PI);
    else if (e.type === 'ARC') { const a = get(e, 50) * rad; let s = get(e, 51) * rad - a; while (s <= 0) s += 2 * Math.PI; p = arc(x, y, r, a, s); }
    else if (e.type === 'ELLIPSE') {
      const mx = get(e, 11), my = get(e, 21), a = get(e, 41, 0); let s = get(e, 42, 2 * Math.PI) - a; while (s <= 0) s += 2 * Math.PI;
      p = Array.from({ length: 65 }, (_, i) => { const t = a + s * i / 64, c = Math.cos(t), v = r * Math.sin(t); return [x + mx * c - my * v, y + my * c + mx * v]; });
    } else if (e.type === 'LWPOLYLINE') p = bulged(pairs(e.tags), get(e, 70) & 1);
    else if (e.type === 'SPLINE') p = spline(get(e, 71, 3), all(e, 40), e.tags, all(e, 41));
    else if (e.type === 'POLYLINE') { poly = { closed: get(e, 70) & 1, pts: [], mirror }; continue; }
    else if (e.type === 'VERTEX' && poly) { poly.pts.push([x, y, get(e, 42)]); continue; }
    else if (e.type === 'SEQEND' && poly) { paths.push(bulged(poly.pts, poly.closed).map(q => [q[0] * poly.mirror, q[1]])); poly = null; continue; }
    if (p && p.length > 1) paths.push(mirror < 0 && e.type !== 'LINE' ? p.map(q => [-q[0], q[1]]) : p);
  }
  if (!paths.length) throw new Error('This DXF has no lines or arcs in it. Export the flat face of your plate, then drop that file here.');
  const f = scale || UNIT[unit] || 1, loops = join(paths.map(p => p.map(([x, y]) => [x * f, y * f])));
  if (!loops.length || loops.gap > 0.5 * Math.max(...loops.map(wide))) throw new Error('The outline in this DXF has gaps, so it is not clear what is inside. Export the face itself, not a sketch.');
  return { loops: onePlate(loops), scale: f };
}

function arc(x, y, r, a, s) {
  const n = Math.max(4, Math.ceil(Math.abs(s) / 0.1));
  return Array.from({ length: n + 1 }, (_, i) => [x + r * Math.cos(a + s * i / n), y + r * Math.sin(a + s * i / n)]);
}
function pairs(tags) { const out = []; for (const [c, v] of tags) { if (c === 10) out.push([+v, 0, 0]); else if (out.length && c === 20) out.at(-1)[1] = +v; else if (out.length && c === 42) out.at(-1)[2] = +v; } return out; }
function bulged(v, closed) {
  const out = v.length ? [v[0].slice(0, 2)] : [];
  for (let i = 0; i + (closed ? 0 : 1) < v.length; i++) {
    const [x0, y0, b] = v[i], [x1, y1] = v[(i + 1) % v.length];
    if (!b) { out.push([x1, y1]); continue; }
    const s = 4 * Math.atan(b), k = (1 / b - b) / 4, cx = (x0 + x1) / 2 - k * (y1 - y0), cy = (y0 + y1) / 2 + k * (x1 - x0);
    out.push(...arc(cx, cy, Math.hypot(x0 - cx, y0 - cy), Math.atan2(y0 - cy, x0 - cx), s).slice(1));
  }
  return out;
}
function spline(deg, knots, tags, weights) {
  const P = pairs(tags.filter(t => t[0] === 10 || t[0] === 20)); if (knots.length !== P.length + deg + 1) return P.map(p => p.slice(0, 2));
  const n = 16 * P.length, a = knots[deg], b = knots[P.length], out = [];
  for (let i = 0; i <= n; i++) {
    const u = a + (b - a) * i / n; let k = deg; while (k < P.length - 1 && u >= knots[k + 1]) k++;
    const d = Array.from({ length: deg + 1 }, (_, j) => { const w = weights[j + k - deg] ?? 1, p = P[j + k - deg]; return [p[0] * w, p[1] * w, w]; });
    for (let r = 1; r <= deg; r++) for (let j = deg; j >= r; j--) { const lo = knots[j + k - deg], t = (u - lo) / ((knots[j + 1 + k - r] - lo) || 1); for (let c = 0; c < 3; c++) d[j][c] = (1 - t) * d[j - 1][c] + t * d[j][c]; }
    out.push([d[deg][0] / d[deg][2], d[deg][1] / d[deg][2]]);
  }
  return out;
}

// Joins loose pieces end to end into closed loops.
export function join(paths) {
  const far = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1]), loops = [], open = [], gap = 0.05; let loose = 0; // the largest piece that doesn't close
  for (const p of paths) (p.length > 3 && far(p[0], p.at(-1)) < gap ? loops : open).push(p);
  while (open.length) {
    const p = open.pop().slice();
    for (;;) {
      if (p.length > 3 && far(p[0], p.at(-1)) < gap) { loops.push(p); break; }
      let best = -1, d = gap, flip = false;
      open.forEach((q, i) => { for (const f of [false, true]) { const e = far(p.at(-1), f ? q.at(-1) : q[0]); if (e < d) { d = e; best = i; flip = f; } } });
      if (best < 0) { loose = Math.max(loose, wide(p)); break; }
      const [q] = open.splice(best, 1); p.push(...(flip ? q.slice().reverse() : q).slice(1));
    }
  }
  const out = loops.map(l => l.filter((p, i) => far(p, l[(i + 1) % l.length]) > 1e-4)).filter(l => l.length > 2 && Math.abs(area(l)) > 0.05); out.gap = loose;
  return out;
}
const wide = l => { const x = l.map(p => p[0]), y = l.map(p => p[1]); return Math.hypot(Math.max(...x) - Math.min(...x), Math.max(...y) - Math.min(...y)); };
export const area = l => l.reduce((s, p, i) => { const q = l[(i + 1) % l.length]; return s + (p[0] * q[1] - q[0] * p[1]) / 2; }, 0);
export const inLoop = (l, x, y) => l.reduce((odd, p, i) => { const q = l[(i + 1) % l.length]; return (p[1] > y) !== (q[1] > y) && x < p[0] + (y - p[1]) / (q[1] - p[1]) * (q[0] - p[0]) ? !odd : odd; }, false);

// The largest outline and everything cut out of it. The outline comes first.
export function onePlate(loops) {
  const sorted = loops.slice().sort((a, b) => Math.abs(area(b)) - Math.abs(area(a))), rim = sorted[0];
  return [rim, ...sorted.slice(1).filter(l => inLoop(rim, ...l[0]))];
}

// A loop that is a circle, as { x, y, r }, or null.
export function round(l) {
  if (l.length < 8) return null;
  let x = 0, y = 0, len = 0; l.forEach((p, i) => { const q = l[(i + 1) % l.length], d = Math.hypot(p[0] - q[0], p[1] - q[1]); x += d * (p[0] + q[0]) / 2; y += d * (p[1] + q[1]) / 2; len += d; });
  x /= len; y /= len;
  // Halfway along each side too, so that a hexagon with rounded corners doesn't pass.
  const rs = l.flatMap((p, i) => { const q = l[(i + 1) % l.length]; return [Math.hypot(p[0] - x, p[1] - y), Math.hypot((p[0] + q[0]) / 2 - x, (p[1] + q[1]) / 2 - y)]; }), r = rs.reduce((a, b) => a + b) / rs.length;
  return Math.max(...rs) - Math.min(...rs) < 0.03 * r + 0.02 ? { x, y, r } : null;
}
