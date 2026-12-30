// Fills a plate with triangles. A plate is a list of closed loops of points [x, y] in mm; a point is
// inside when it is inside an odd number of loops.

// Finds the distance to the nearest edge and whether a point is inside, using a grid of buckets.
export function field(loops, cell) {
  const segs = [], box = [Infinity, Infinity, -Infinity, -Infinity];
  loops.forEach((l, k) => l.forEach((p, i) => {
    const q = l[(i + 1) % l.length];
    if (p[0] === q[0] && p[1] === q[1]) return;
    segs.push([p[0], p[1], q[0], q[1], k]);
    box[0] = Math.min(box[0], p[0]); box[1] = Math.min(box[1], p[1]); box[2] = Math.max(box[2], p[0]); box[3] = Math.max(box[3], p[1]);
  }));
  const x0 = box[0] - 3 * cell, y0 = box[1] - 3 * cell, nx = Math.ceil((box[2] - x0) / cell) + 4, ny = Math.ceil((box[3] - y0) / cell) + 4;
  const near = new Map(), rows = Array.from({ length: ny }, () => []);
  segs.forEach((s, i) => {
    const a = Math.floor((Math.min(s[0], s[2]) - x0) / cell), b = Math.floor((Math.max(s[0], s[2]) - x0) / cell);
    const c = Math.floor((Math.min(s[1], s[3]) - y0) / cell), d = Math.floor((Math.max(s[1], s[3]) - y0) / cell);
    for (let y = c; y <= d; y++) rows[y].push(i);
    for (let y = c - 1; y <= d + 1; y++) for (let x = a - 1; x <= b + 1; x++) { const k = y * nx + x; if (!near.has(k)) near.set(k, []); near.get(k).push(i); }
  });
  // Nearest point on an edge within one cell, or null.
  const closest = (x, y) => {
    const list = near.get(Math.floor((y - y0) / cell) * nx + Math.floor((x - x0) / cell));
    let best = null;
    if (list) for (const i of list) {
      const s = segs[i], dx = s[2] - s[0], dy = s[3] - s[1], t = Math.max(0, Math.min(1, ((x - s[0]) * dx + (y - s[1]) * dy) / (dx * dx + dy * dy)));
      const px = s[0] + t * dx, py = s[1] + t * dy, d = Math.hypot(x - px, y - py);
      if (d <= cell && (!best || d < best.d)) best = { d, x: px, y: py, loop: s[4] };
    }
    return best;
  };
  const inside = (x, y) => {
    let odd = false;
    const row = rows[Math.floor((y - y0) / cell)];
    if (row) for (const i of row) { const s = segs[i]; if ((s[1] > y) !== (s[3] > y) && x < s[0] + (y - s[1]) / (s[3] - s[1]) * (s[2] - s[0])) odd = !odd; }
    return odd;
  };
  return { closest, inside, box };
}

// Triangles about `h` wide: an even grid whose points move onto the edge of the plate where they are close to it.
export function mesh(loops, h) {
  const f = field(loops, 1.01 * h), [x0, y0, x1, y1] = f.box, up = h * Math.sqrt(3) / 2;
  const nx = Math.ceil((x1 - x0) / h) + 4, ny = Math.ceil((y1 - y0) / up) + 4;
  const at = (i, j) => j * nx + i, px = new Float64Array(nx * ny), py = new Float64Array(nx * ny), sign = new Int8Array(nx * ny), hit = new Array(nx * ny);
  for (let j = 0; j < ny; j++) for (let i = 0; i < nx; i++) {
    const n = at(i, j), x = x0 - 1.37 * h + (i + (j % 2) / 2) * h, y = y0 - 1.23 * up + j * up, near = f.closest(x, y);
    px[n] = x; py[n] = y; sign[n] = f.inside(x, y) ? 1 : -1;
    hit[n] = -1;
    if (near && near.d < 0.32 * h) { px[n] = near.x; py[n] = near.y; sign[n] = 0; hit[n] = near.loop; }
  }
  const pts = [], loopOf = [], id = new Map(), tris = [];
  const node = n => { if (!id.has(n)) { id.set(n, pts.length); pts.push([px[n], py[n]]); loopOf.push(hit[n]); } return id.get(n); };
  const cut = (a, b) => { // where the edge from a (inside) to b (outside) leaves the plate
    const key = a * nx * ny + b;
    if (!id.has(key)) {
      let lo = 0, hi = 1;
      for (let k = 0; k < 30; k++) { const m = (lo + hi) / 2; if (f.inside(px[a] + m * (px[b] - px[a]), py[a] + m * (py[b] - py[a]))) lo = m; else hi = m; }
      const x = px[a] + lo * (px[b] - px[a]), y = py[a] + lo * (py[b] - py[a]), near = f.closest(x, y);
      id.set(key, pts.length); pts.push([x, y]); loopOf.push(near ? near.loop : -1);
    }
    return id.get(key);
  };
  const add = (a, b, c) => {
    const p = pts[a], q = pts[b], r = pts[c], area = ((q[0] - p[0]) * (r[1] - p[1]) - (q[1] - p[1]) * (r[0] - p[0])) / 2;
    if (area > 1e-3 * h * h) tris.push([a, b, c]);
  };
  for (let j = 0; j + 1 < ny; j++) for (let i = 0; i + 1 < nx; i++) {
    const odd = j % 2, a = at(i, j), b = at(i + 1, j), c = at(i, j + 1), d = at(i + 1, j + 1);
    for (let t of odd ? [[a, b, d], [a, d, c]] : [[a, b, c], [b, d, c]]) {
      const s = t.map(n => sign[n]), out = s.filter(v => v < 0).length, ins = s.filter(v => v > 0).length;
      if (!ins) { if (out || !f.inside((px[t[0]] + px[t[1]] + px[t[2]]) / 3, (py[t[0]] + py[t[1]] + py[t[2]]) / 3)) continue; add(...t.map(node)); continue; }
      if (!out) { add(...t.map(node)); continue; }
      // Turn it so that the odd one out comes first.
      const lone = out === 1 ? s.findIndex(v => v < 0) : s.findIndex(v => v > 0);
      t = [t[lone], t[(lone + 1) % 3], t[(lone + 2) % 3]];
      const [u, v, w] = t.map(n => sign[n]);
      if (out === 1) {
        const p = v > 0 ? cut(t[1], t[0]) : node(t[1]), q = w > 0 ? cut(t[2], t[0]) : node(t[2]);
        if (v > 0 && w > 0) {
          const n1 = node(t[1]), n2 = node(t[2]), l = (a, b) => Math.hypot(pts[a][0] - pts[b][0], pts[a][1] - pts[b][1]);
          if (l(p, n2) < l(q, n1)) { add(p, n1, n2); add(p, n2, q); } else { add(p, n1, q); add(q, n1, n2); }
        } else if (v > 0) add(p, node(t[1]), q);
        else add(p, node(t[2]), q);
      } else add(node(t[0]), v < 0 ? cut(t[0], t[1]) : node(t[1]), w < 0 ? cut(t[0], t[2]) : node(t[2]));
    }
  }
  return biggest(pts, tris, loopOf);
}

// Keeps the largest connected piece and drops points nothing uses.
function biggest(pts, tris, loopOf) {
  const up = pts.map((_, i) => i), find = i => { while (up[i] !== i) i = up[i] = up[up[i]]; return i; };
  for (const [a, b, c] of tris) { up[find(a)] = find(b); up[find(b)] = find(c); }
  const count = new Map(); for (const t of tris) { const r = find(t[0]); count.set(r, (count.get(r) || 0) + 1); }
  const top = [...count].sort((a, b) => b[1] - a[1])[0]?.[0], id = new Map(), out = { pts: [], tris: [], loopOf: [] };
  for (const t of tris) if (find(t[0]) === top) out.tris.push(t.map(n => { if (!id.has(n)) { id.set(n, out.pts.length); out.pts.push(pts[n]); out.loopOf.push(loopOf[n]); } return id.get(n); }));
  return out;
}
