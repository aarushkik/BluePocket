// Finite elements for flat plates, in mm, N and MPa.
//  stretch: forces in the plane of the plate (six-node triangles, plane stress)
//  bend:    forces at right angles to it (three-node plate elements, "DKT")

// Orders points so that a factorization stays small: split in half, the dividing line last, and so on.
function order(pts, next) {
  const out = [], side = new Int32Array(pts.length), stack = [[Int32Array.from(pts.keys()), 0]]; let mark = 0;
  // Written back to front.
  while (stack.length) {
    const [list] = stack.pop();
    if (list.length < 40) { for (const i of list) out.push(i); continue; }
    let a = Infinity, b = Infinity, c = -Infinity, d = -Infinity;
    for (const i of list) { a = Math.min(a, pts[i][0]); b = Math.min(b, pts[i][1]); c = Math.max(c, pts[i][0]); d = Math.max(d, pts[i][1]); }
    const k = c - a > d - b ? 0 : 1; list.sort((i, j) => pts[i][k] - pts[j][k] || i - j);
    const half = list.length >> 1, lo = ++mark, hi = ++mark, left = [], right = list.subarray(half);
    for (let i = 0; i < half; i++) side[list[i]] = lo; for (const i of right) side[i] = hi;
    const mid = []; for (let i = 0; i < half; i++) { const n = list[i]; let cut = false; for (const j of next[n]) if (side[j] === hi) { cut = true; break; } if (cut) mid.push(n); else left.push(n); }
    for (const i of mid) { out.push(i); side[i] = 0; }
    stack.push([Int32Array.from(left)], [Int32Array.from(right)]);
  }
  return out.reverse();
}

// Sparse Cholesky factorization. `elements` give [points, matrix]; each point has `dof` unknowns.
export function factor(pts, elements, dof, springs) {
  const N = pts.length, next = Array.from({ length: N }, () => new Set());
  for (const e of elements) for (const a of e.nodes) for (const b of e.nodes) if (a !== b) next[a].add(b);
  const list = order(pts, next), pos = new Int32Array(N); list.forEach((n, i) => { pos[n] = i; });
  const n = N * dof, start = new Int32Array(n + 1), cols = list.map((p, i) => Int32Array.from([...next[p]].map(q => pos[q]).filter(q => q < i)).sort());
  // Upper triangle, column by column.
  for (let i = 0; i < N; i++) for (let k = 0; k < dof; k++) start[i * dof + k + 1] = start[i * dof + k] + cols[i].length * dof + k + 1;
  const row = new Int32Array(start[n]), val = new Float64Array(start[n]);
  for (let i = 0; i < N; i++) for (let k = 0; k < dof; k++) { let p = start[i * dof + k]; for (const c of cols[i]) for (let m = 0; m < dof; m++) row[p++] = c * dof + m; for (let m = 0; m <= k; m++) row[p++] = i * dof + m; }
  const where = (i, j) => { let lo = 0, hi = cols[j].length; while (lo < hi) { const m = (lo + hi) >> 1; if (cols[j][m] < i) lo = m + 1; else hi = m; } return lo; };
  for (const e of elements) {
    const m = e.nodes.length, size = m * dof;
    for (let a = 0; a < m; a++) for (let b = 0; b < m; b++) {
      const i = pos[e.nodes[a]], j = pos[e.nodes[b]]; if (i > j) continue;
      const w = i === j ? cols[j].length : where(i, j);
      for (let k = 0; k < dof; k++) for (let l = i === j ? k : 0; l < dof; l++) val[start[j * dof + l] + w * dof + k] += e.k[(a * dof + k) * size + b * dof + l];
    }
  }
  for (const [p, k, stiff] of springs) val[start[pos[p] * dof + k + 1] - 1] += stiff;
  // Elimination tree, column counts, then the factor row by row.
  const parent = new Int32Array(n).fill(-1), anc = new Int32Array(n).fill(-1), flag = new Int32Array(n).fill(-1), count = new Int32Array(n).fill(1);
  for (let k = 0; k < n; k++) for (let p = start[k]; p < start[k + 1]; p++) { let i = row[p]; while (i !== -1 && i < k) { const q = anc[i]; anc[i] = k; if (q === -1) parent[i] = k; i = q; } }
  for (let k = 0; k < n; k++) { flag[k] = k; for (let p = start[k]; p < start[k + 1]; p++) for (let i = row[p]; i < k && flag[i] !== k; i = parent[i]) { count[i]++; flag[i] = k; } }
  const Lp = new Int32Array(n + 1); for (let k = 0; k < n; k++) Lp[k + 1] = Lp[k] + count[k];
  const Li = new Int32Array(Lp[n]), Lx = new Float64Array(Lp[n]), end = Lp.slice(0, n), x = new Float64Array(n), path = new Int32Array(n), pile = new Int32Array(n);
  flag.fill(-1);
  for (let k = 0; k < n; k++) {
    let top = n; flag[k] = k; let d = 0;
    for (let p = start[k]; p < start[k + 1]; p++) {
      let i = row[p]; if (i === k) { d += val[p]; continue; }
      x[i] += val[p]; let len = 0;
      while (flag[i] !== k) { path[len++] = i; flag[i] = k; i = parent[i]; }
      while (len > 0) pile[--top] = path[--len];
    }
    for (; top < n; top++) {
      const i = pile[top], l = x[i] / Lx[Lp[i]]; x[i] = 0;
      const e = end[i]; for (let p = Lp[i] + 1; p < e; p++) x[Li[p]] -= Lx[p] * l;
      d -= l * l; Li[e] = k; Lx[e] = l; end[i]++;
    }
    if (!(d > 0)) return null; // not held
    Li[end[k]] = k; Lx[end[k]++] = Math.sqrt(d);
  }
  return force => {
    const b = new Float64Array(n), out = new Float64Array(n);
    for (let i = 0; i < N; i++) for (let k = 0; k < dof; k++) b[pos[i] * dof + k] = force[i * dof + k];
    for (let k = 0; k < n; k++) { const v = b[k] /= Lx[Lp[k]]; for (let p = Lp[k] + 1; p < Lp[k + 1]; p++) b[Li[p]] -= Lx[p] * v; }
    for (let k = n - 1; k >= 0; k--) { let v = b[k]; for (let p = Lp[k] + 1; p < Lp[k + 1]; p++) v -= Lx[p] * b[Li[p]]; b[k] = v / Lx[Lp[k]]; }
    for (let i = 0; i < N; i++) for (let k = 0; k < dof; k++) out[i * dof + k] = b[pos[i] * dof + k];
    return out;
  };
}

// One number for how hard the material is loaded, from [x, y, shear] at every point.
export function vonMises(s) {
  const out = new Float64Array(s.length / 3);
  for (let n = 0; n < out.length; n++) { const x = s[3 * n], y = s[3 * n + 1], q = s[3 * n + 2]; out[n] = Math.sqrt(Math.max(0, x * x - x * y + y * y + 3 * q * q)); }
  return out;
}
const average = (sum, hits) => { for (let n = 0; n < hits.length; n++) for (let j = 0; j < 3; j++) sum[3 * n + j] /= hits[n] || 1; return sum; };

const size = (a, b, c) => ((b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])) / 2;

// Adds a point in the middle of every edge.
export function withMiddles(m) {
  const pts = m.pts.slice(), mid = new Map(), uses = new Map(), K = m.pts.length;
  const key = (a, b) => a < b ? a * K + b : b * K + a;
  const get = (a, b) => { const k = key(a, b); if (!mid.has(k)) { mid.set(k, pts.length); pts.push([(m.pts[a][0] + m.pts[b][0]) / 2, (m.pts[a][1] + m.pts[b][1]) / 2]); } uses.set(k, (uses.get(k) || 0) + 1); return mid.get(k); };
  const tris = m.tris.map(([a, b, c]) => [a, b, c, get(a, b), get(b, c), get(c, a)]);
  // Edges of the plate: [corner, middle, corner].
  const rim = []; for (const [a, b, c, d, e, f] of tris) for (const [u, w, v] of [[a, d, b], [b, e, c], [c, f, a]]) if (uses.get(key(u, v)) === 1) rim.push([u, w, v]);
  return { pts, tris, corners: K, rim };
}

export function stretch(m, { E, nu, t }) {
  const q = withMiddles(m), D = E * t / (1 - nu * nu), G = (1 - nu) / 2;
  const slopes = (p, l1, l2) => { // d(shape)/dx, dy at a spot in the triangle
    const [a, b, c] = p, A2 = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]), l3 = 1 - l1 - l2;
    const bx = [(b[1] - c[1]) / A2, (c[1] - a[1]) / A2, (a[1] - b[1]) / A2], by = [(c[0] - b[0]) / A2, (a[0] - c[0]) / A2, (b[0] - a[0]) / A2], L = [l1, l2, l3];
    const f = g => [0, 1, 2].map(i => (4 * L[i] - 1) * g[i]).concat([[0, 1], [1, 2], [2, 0]].map(([i, j]) => 4 * (L[i] * g[j] + L[j] * g[i])));
    return [f(bx), f(by), A2 / 2];
  };
  const spots = [[2 / 3, 1 / 6], [1 / 6, 2 / 3], [1 / 6, 1 / 6]];
  const grad = new Float64Array(q.tris.length * 36); // the slopes at every inner spot, for the stresses later
  const elements = q.tris.map((nodes, T) => {
    const p = [q.pts[nodes[0]], q.pts[nodes[1]], q.pts[nodes[2]]], k = new Float64Array(144);
    for (const [i, [l1, l2]] of spots.entries()) {
      const [x, y, A] = slopes(p, l1, l2), w = D * A / 3; grad.set(x, 36 * T + 12 * i); grad.set(y, 36 * T + 12 * i + 6);
      for (let a = 0; a < 6; a++) for (let b = 0; b < 6; b++) {
        k[2 * a * 12 + 2 * b] += w * (x[a] * x[b] + G * y[a] * y[b]); k[2 * a * 12 + 2 * b + 1] += w * (nu * x[a] * y[b] + G * y[a] * x[b]);
        k[(2 * a + 1) * 12 + 2 * b] += w * (nu * y[a] * x[b] + G * x[a] * y[b]); k[(2 * a + 1) * 12 + 2 * b + 1] += w * (y[a] * y[b] + G * x[a] * x[b]);
      }
    }
    return { nodes, k };
  });
  const S = E / (1 - nu * nu);
  // Stress at the corners of every triangle, from the three inner spots, averaged over neighbors.
  const stress = u => {
    const sum = new Float64Array(q.corners * 3), hits = new Float64Array(q.corners);
    const s = [new Float64Array(3), new Float64Array(3), new Float64Array(3)];
    for (let T = 0; T < q.tris.length; T++) {
      const nodes = q.tris[T], p = [q.pts[nodes[0]], q.pts[nodes[1]], q.pts[nodes[2]]];
      for (let i = 0; i < 3; i++) {
        let ex = 0, ey = 0, g = 0, at = 36 * T + 12 * i;
        for (let a = 0; a < 6; a++, at++) { const ux = u[2 * nodes[a]], uy = u[2 * nodes[a] + 1], x = grad[at], y = grad[at + 6]; ex += x * ux; ey += y * uy; g += y * ux + x * uy; }
        s[i][0] = S * (ex + nu * ey); s[i][1] = S * (ey + nu * ex); s[i][2] = S * G * g;
      }
      const w = size(...p); // slivers count for less
      for (let c = 0; c < 3; c++) { const n = nodes[c]; hits[n] += w; for (let j = 0; j < 3; j++) sum[3 * n + j] += w * (5 * s[c][j] - s[(c + 1) % 3][j] - s[(c + 2) % 3][j]) / 3; }
    }
    return average(sum, hits);
  };
  return { dof: 2, pts: q.pts, rim: q.rim, elements, stress, corners: q.corners };
}

export function bend(m, { E, nu, t }) {
  const D = E * t ** 3 / 12 / (1 - nu * nu), G = (1 - nu) / 2;
  // Curvatures from [w, slope about x, slope about y] at the corners (Batoz, Bathe and Ho, 1980).
  const curve = (p, xi, eta) => {
    const x = (i, j) => p[i][0] - p[j][0], y = (i, j) => p[i][1] - p[j][1], x23 = x(1, 2), x31 = x(2, 0), x12 = x(0, 1), y23 = y(1, 2), y31 = y(2, 0), y12 = y(0, 1), A2 = x31 * y12 - x12 * y31;
    const L = [x23 ** 2 + y23 ** 2, x31 ** 2 + y31 ** 2, x12 ** 2 + y12 ** 2], X = [x23, x31, x12], Y = [y23, y31, y12];
    const [P4, P5, P6] = X.map((v, i) => -6 * v / L[i]), [q4, q5, q6] = X.map((v, i) => 3 * v * Y[i] / L[i]), [t4, t5, t6] = Y.map((v, i) => -6 * v / L[i]), [r4, r5, r6] = Y.map((v, i) => 3 * v * v / L[i]);
    const a = 1 - 2 * xi, b = 1 - 2 * eta;
    const Hxx = [P6 * a + (P5 - P6) * eta, q6 * a - (q5 + q6) * eta, -4 + 6 * (xi + eta) + r6 * a - eta * (r5 + r6), -P6 * a + eta * (P4 + P6), q6 * a - eta * (q6 - q4), -2 + 6 * xi + r6 * a + eta * (r4 - r6), -eta * (P5 + P4), eta * (q4 - q5), -eta * (r5 - r4)];
    const Hyx = [t6 * a + eta * (t5 - t6), 1 + r6 * a - eta * (r5 + r6), -q6 * a + eta * (q5 + q6), -t6 * a + eta * (t4 + t6), -1 + r6 * a + eta * (r4 - r6), -q6 * a - eta * (q4 - q6), -eta * (t4 + t5), eta * (r4 - r5), -eta * (q4 - q5)];
    const Hxe = [-P5 * b - xi * (P6 - P5), q5 * b - xi * (q5 + q6), -4 + 6 * (xi + eta) + r5 * b - xi * (r5 + r6), xi * (P4 + P6), xi * (q4 - q6), -xi * (r6 - r4), P5 * b - xi * (P4 + P5), q5 * b + xi * (q4 - q5), -2 + 6 * eta + r5 * b + xi * (r4 - r5)];
    const Hye = [-t5 * b - xi * (t6 - t5), 1 + r5 * b - xi * (r5 + r6), -q5 * b + xi * (q5 + q6), xi * (t4 + t6), xi * (r4 - r6), -xi * (q4 - q6), t5 * b - xi * (t4 + t5), -1 + r5 * b + xi * (r4 - r5), -q5 * b - xi * (q4 - q5)];
    const kx = [], ky = [], ks = [];
    for (let i = 0; i < 9; i++) { kx.push((y31 * Hxx[i] + y12 * Hxe[i]) / A2); ky.push((-x31 * Hyx[i] - x12 * Hye[i]) / A2); ks.push((-x31 * Hxx[i] - x12 * Hxe[i] + y31 * Hyx[i] + y12 * Hye[i]) / A2); }
    return [kx, ky, ks, A2 / 2];
  };
  const elements = m.tris.map(nodes => {
    const p = nodes.map(n => m.pts[n]), k = new Float64Array(81);
    for (const [xi, eta] of [[0.5, 0], [0.5, 0.5], [0, 0.5]]) {
      const [x, y, s, A] = curve(p, xi, eta), w = D * A / 3;
      for (let a = 0; a < 9; a++) for (let b = 0; b < 9; b++) k[a * 9 + b] += w * (x[a] * (x[b] + nu * y[b]) + y[a] * (y[b] + nu * x[b]) + G * s[a] * s[b]);
    }
    return { nodes, k };
  });
  const stress = u => {
    const sum = new Float64Array(m.pts.length * 3), hits = new Float64Array(m.pts.length), f = 6 * D / t / t;
    for (const nodes of m.tris) {
      const p = nodes.map(n => m.pts[n]);
      [[0, 0], [1, 0], [0, 1]].forEach(([xi, eta], c) => {
        const [x, y, s] = curve(p, xi, eta); let kx = 0, ky = 0, ks = 0;
        for (let a = 0; a < 9; a++) { const v = u[3 * nodes[a / 3 | 0] + a % 3]; kx += x[a] * v; ky += y[a] * v; ks += s[a] * v; }
        const n = nodes[c], w = size(...p); hits[n] += w; sum[3 * n] += w * f * (kx + nu * ky); sum[3 * n + 1] += w * f * (ky + nu * kx); sum[3 * n + 2] += w * f * G * ks;
      });
    }
    return average(sum, hits);
  };
  return { dof: 3, pts: m.pts, elements, stress, corners: m.pts.length };
}
