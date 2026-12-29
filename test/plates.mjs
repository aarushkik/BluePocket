// Random plates and random settings. Plate n is always the same plate.
export const PATTERNS = ['HEXAGON', 'SQUARE', 'DIAMOND', 'ISOGRID', 'TRIANGLE', 'VORONOI', 'SPOKES', 'CIRCLE', 'FRAME'];
export const STRUTS = ['pattern only', 'hole to hole', 'drawn lines', 'drawn arcs', 'everything'];

export function rng(seed) {
  let a = (seed * 2654435761 + 1013904223) >>> 0;
  return () => {
    a = (a + 0x6D2B79F5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

const TAU = 2 * Math.PI;
const seg = (x0, y0, x1, y1) => ({ arc: false, x0, y0, x1, y1 });
const arc = (cx, cy, r, a0, sw) => ({ arc: true, cx, cy, r, a0, sw });
const circle = (x, y, r) => [arc(x, y, r, 0, TAU)];
const poly = p => p.map((a, i) => seg(...a, ...p[(i + 1) % p.length])).filter(s => Math.hypot(s.x1 - s.x0, s.y1 - s.y0) > 1e-3);
const rect = (x0, y0, x1, y1) => poly([[x0, y0], [x1, y0], [x1, y1], [x0, y1]]);
const slot = (x, y, l, r, ang) => {
  const c = Math.cos(ang), s = Math.sin(ang), ax = x - c * l / 2, ay = y - s * l / 2, bx = x + c * l / 2, by = y + s * l / 2;
  return [seg(ax + s * r, ay - c * r, bx + s * r, by - c * r), arc(bx, by, r, ang - TAU / 4, TAU / 2),
    seg(bx - s * r, by + c * r, ax - s * r, ay + c * r), arc(ax, ay, r, ang + TAU / 4, TAU / 2)];
};

// Rounds every corner of a counterclockwise polygon, where there is room.
function rounded(p, r) {
  const n = p.length, out = [], cut = [];
  for (let i = 0; i < n; i++) {
    const a = p[(i + n - 1) % n], b = p[i], c = p[(i + 1) % n];
    const l0 = Math.hypot(b[0] - a[0], b[1] - a[1]), l1 = Math.hypot(c[0] - b[0], c[1] - b[1]);
    const u = [(b[0] - a[0]) / l0, (b[1] - a[1]) / l0], v = [(c[0] - b[0]) / l1, (c[1] - b[1]) / l1];
    const turn = Math.atan2(u[0] * v[1] - u[1] * v[0], u[0] * v[0] + u[1] * v[1]);
    const t = r * Math.tan(Math.abs(turn) / 2);
    if (Math.abs(turn) < 0.05 || t > 0.45 * Math.min(l0, l1)) { cut.push({ s: b, e: b }); continue; }
    const s = [b[0] - u[0] * t, b[1] - u[1] * t], e = [b[0] + v[0] * t, b[1] + v[1] * t], g = Math.sign(turn);
    const cx = s[0] - g * u[1] * r, cy = s[1] + g * u[0] * r;
    cut.push({ s, e, arc: arc(cx, cy, r, Math.atan2(s[1] - cy, s[0] - cx), turn) });
  }
  for (let i = 0; i < n; i++) {
    if (cut[i].arc) out.push(cut[i].arc);
    const q = cut[(i + 1) % n];
    if (Math.hypot(q.s[0] - cut[i].e[0], q.s[1] - cut[i].e[1]) > 1e-3) out.push(seg(...cut[i].e, ...q.s));
  }
  return out;
}

export const SHAPES = ['rectangle', 'chamfered', 'rounded', 'notched', 'L', 'U', 'T', 'disc', 'slot', 'polygon', 'ragged', 'arched', 'bar'];

function outline(kind, R, w, h) {
  const u = (a, b) => a + (b - a) * R();
  const sym = R() < 0.5;
  switch (kind) {
    case 'rectangle': return rect(0, 0, w, h);
    case 'bar': return rect(0, 0, w, Math.min(h, u(14, 45)));
    case 'chamfered': { const m = Math.min(w, h) * 0.45, a = u(2, m), b = sym ? a : u(2, m), c = sym ? a : u(2, m), d = sym ? a : u(2, m);
      return poly([[a, 0], [w - b, 0], [w, b], [w, h - c], [w - c, h], [d, h], [0, h - d], [0, a]]); }
    case 'rounded': return rounded([[0, 0], [w, 0], [w, h], [0, h]], u(1, 0.44 * Math.min(w, h)));
    case 'notched': { const a = u(0.1, 0.4) * w, b = sym ? w - a : u(0.55, 0.9) * w, d = u(0.1, 0.6) * h, e = sym ? d : u(0.1, 0.6) * h;
      const p = [[0, 0], [a, 0], [a, d], [b, e], [b, 0], [w, 0], [w, h], [0, h]]; return R() < 0.5 ? poly(p) : rounded(p, u(1, 10)); }
    case 'L': { const a = u(0.25, 0.7) * w, b = u(0.25, 0.7) * h, p = [[0, 0], [w, 0], [w, b], [a, b], [a, h], [0, h]]; return R() < 0.5 ? poly(p) : rounded(p, u(1, 12)); }
    case 'U': { const t = u(0.15, 0.4) * w, b = u(0.15, 0.6) * h, t2 = sym ? t : u(0.15, 0.4) * w, p = [[0, 0], [w, 0], [w, h], [w - t2, h], [w - t2, b], [t, b], [t, h], [0, h]]; return R() < 0.5 ? poly(p) : rounded(p, u(1, 8)); }
    case 'T': { const a = u(0.2, 0.4) * w, c = sym ? w - a : u(0.6, 0.8) * w, b = u(0.3, 0.7) * h, p = [[a, 0], [c, 0], [c, b], [w, b], [w, h], [0, h], [0, b], [a, b]]; return R() < 0.5 ? poly(p) : rounded(p, u(1, 8)); }
    case 'disc': return circle(w / 2, w / 2, w / 2);
    case 'slot': return slot(w / 2, h / 2, w, Math.min(w, h) / 2, 0);
    case 'polygon': { const n = 3 + Math.floor(R() * 8), p = []; const a0 = u(0, TAU); for (let i = 0; i < n; i++) p.push([w / 2 * (1 + Math.cos(a0 + i * TAU / n)), h / 2 * (1 + Math.sin(a0 + i * TAU / n))]); return R() < 0.5 ? poly(p) : rounded(p, u(1, 15)); }
    case 'ragged': { const n = 5 + Math.floor(R() * 14), p = []; for (let i = 0; i < n; i++) { const a = (i + 0.35 * R()) * TAU / n, r = u(0.45, 1); p.push([w / 2 * (1 + r * Math.cos(a)), h / 2 * (1 + r * Math.sin(a))]); } return R() < 0.4 ? poly(p) : rounded(p, u(1, 12)); }
    default: { // arched: a scoop out of the bottom and sometimes a domed top
      const r = u(0.1, 0.4) * Math.min(w, 1.6 * h), c = sym ? w / 2 : u(r + 3, w - r - 3);
      const top = R() < 0.5 && h > r + w / 2 ? [seg(w, 0, w, h - w / 2), arc(w / 2, h - w / 2, w / 2, 0, TAU / 2), seg(0, h - w / 2, 0, 0)] : [seg(w, 0, w, h), seg(w, h, 0, h), seg(0, h, 0, 0)];
      return [seg(0, 0, c - r, 0), arc(c, 0, r, TAU / 2, -TAU / 2), seg(c + r, 0, w, 0), ...top];
    }
  }
}

const point = (c, t) => c.arc ? [c.cx + c.r * Math.cos(c.a0 + c.sw * t), c.cy + c.r * Math.sin(c.a0 + c.sw * t)] : [c.x0 + (c.x1 - c.x0) * t, c.y0 + (c.y1 - c.y0) * t];
const samples = (loop, step = 1.5) => loop.flatMap(c => { const l = c.arc ? c.r * Math.abs(c.sw) : Math.hypot(c.x1 - c.x0, c.y1 - c.y0), n = Math.max(c.arc ? 8 : 1, Math.ceil(l / step)); return Array.from({ length: n }, (_, i) => point(c, i / n)); });
export function inPoly(p, x, y) { let k = false; for (let i = 0, j = p.length - 1; i < p.length; j = i++) if ((p[i][1] > y) !== (p[j][1] > y) && x < (p[j][0] - p[i][0]) * (y - p[i][1]) / (p[j][1] - p[i][1]) + p[i][0]) k = !k; return k; }

export function makePlate(n) {
  const R = rng(n), u = (a, b) => a + (b - a) * R(), pick = a => a[Math.floor(R() * a.length)], int = (a, b) => a + Math.floor(R() * (b - a + 1));
  const pattern = PATTERNS[n % 9], strutKind = Math.floor(n / 9) % 5;
  const shape = pick(SHAPES), w = Math.exp(u(Math.log(35), Math.log(450))), h = shape === 'disc' ? w : Math.max(25, w * u(0.25, 1.3));
  const outer = outline(shape, R, w, h);
  const rim = samples(outer), near = (x, y) => Math.sqrt(rim.reduce((m, p) => Math.min(m, (p[0] - x) ** 2 + (p[1] - y) ** 2), 1e18));
  const loops = [outer], discs = [];
  // Real CAD faces never have loops that cross; holes may be as little as 0.4 mm apart.
  const tryLoop = (x, y, reach, loop) => { if (inPoly(rim, x, y) && near(x, y) > reach + 0.9 && discs.every(d => Math.hypot(d[0] - x, d[1] - y) > d[2] + reach + 0.4)) { loops.push(loop); discs.push([x, y, reach]); return true; } return false; };
  const layout = pick(['none', 'corners', 'grid', 'random', 'random', 'boltcircle', 'mirrored', 'mirrored', 'rows']);
  const r = pick([1.1, 1.6, 2.1, 2.6, 3.3, 4]);
  if (R() < 0.35) tryLoop(R() < 0.6 ? w / 2 : u(0, w), R() < 0.6 ? h / 2 : u(0, h), ...(r2 => R() < 0.7 ? [r2, null] : [r2, 1])(u(4, 0.25 * Math.min(w, h) + 5)));
  if (loops.length > 1) { const [x, y, q] = discs[0]; loops[1] = loops[1] === null ? circle(x, y, q) : rect(x - q * 0.7, y - q * 0.7, x + q * 0.7, y + q * 0.7); }
  const hole = (x, y) => tryLoop(x, y, r, circle(x, y, r));
  const e = u(r + 1, r + 12);
  if (layout === 'corners') for (const [x, y] of [[e, e], [w - e, e], [e, h - e], [w - e, h - e], [w / 2, e], [w / 2, h - e]]) hole(x, y);
  if (layout === 'grid') { const p = u(2 * r + 0.5, 60), k = Math.min(7, Math.floor(w / p)), m = Math.min(7, Math.floor(h / p)); for (let i = 0; i <= k; i++) for (let j = 0; j <= m; j++) hole(w / 2 + (i - k / 2) * p, h / 2 + (j - m / 2) * p); }
  if (layout === 'random') for (let i = int(1, 25); i > 0; i--) hole(u(0, w), u(0, h));
  if (layout === 'boltcircle') { const k = int(3, 12), q = u(8, 0.45 * Math.min(w, h)); for (let i = 0; i < k; i++) hole(w / 2 + q * Math.cos(TAU * i / k), h / 2 + q * Math.sin(TAU * i / k)); }
  if (layout === 'mirrored') for (let i = int(1, 9); i > 0; i--) { const x = u(0, w / 2), y = u(0, h); if (tryLoop(x, y, r, circle(x, y, r)) && !tryLoop(w - x, y, r, circle(w - x, y, r))) { loops.pop(); discs.pop(); } }
  if (layout === 'rows') { const p = 2 * r + u(0.5, 12); for (const y of [e, h - e]) for (let x = e; x < w - e && loops.length < 50; x += p) hole(x, y); }
  for (let i = int(-2, 3); i > 0; i--) { const l = u(3, 30), q = u(1.1, 4), x = u(0, w), y = u(0, h), a = pick([0, TAU / 4, u(0, TAU)]); if (R() < 0.7) tryLoop(x, y, l / 2 + q, slot(x, y, l, q, a)); else { const s = u(3, 25); tryLoop(x, y, s * 0.71, rounded([[x - s / 2, y - s / 2], [x + s / 2, y - s / 2], [x + s / 2, y + s / 2], [x - s / 2, y + s / 2]], u(0.3, s * 0.4))); } }

  const small = Math.min(w, h);
  const preset = R() < 0.4 ? pick([[3, 5, 2, 2], [5, 6, 3, 3], [8, 9, 4, 4]]) : null;
  const o = { pattern, size: u(10, Math.max(20, Math.min(75, 0.8 * small))), rib: preset ? preset[0] : u(1, Math.min(11, 0.12 * small)), margin: preset ? preset[1] : u(1, Math.min(14, 0.12 * small)), ring: preset ? preset[2] : u(0.8, 8), radius: preset ? preset[3] : R() < 0.06 ? 0 : u(0.3, Math.min(6, 0.08 * small)),
    bigHole: pick([15, 40, 40, 100]), minArea: pick([5, 30, 60, 60, 200]), strutsPerHole: int(2, 6), symmetry: pick(['AUTO', 'AUTO', 'AUTO', 'NONE', 'X', 'Y']),
    connect: strutKind === 1 || strutKind === 4, connectMax: R() < 0.5 ? 0 : u(20, 200), seed: int(1, 9999), relax: int(0, 3), layouts: R() < 0.8 ? 1 : int(2, 4), jitter: R() < 0.3 ? 0 : 0.35, spokes: R() < 0.5 ? 0 : int(3, 16) };
  o.strut = R() < 0.6 ? o.rib : u(1, 12);
  const struts = [];
  if (strutKind === 2 || strutKind === 4) for (let i = int(1, 5); i > 0; i--) {
    const s = R() < 0.25 && discs.length > 1 ? [pick(discs), pick(discs)] : [[u(-10, w + 10), u(-10, h + 10)], [u(-10, w + 10), u(-10, h + 10)]];
    if (Math.hypot(s[0][0] - s[1][0], s[0][1] - s[1][1]) > 1) struts.push(seg(s[0][0], s[0][1], s[1][0], s[1][1]));
  }
  if (strutKind >= 3) for (let i = int(1, 3); i > 0; i--) struts.push(arc(u(0, w), u(0, h), u(8, 0.6 * w), u(0, TAU), R() < 0.3 ? TAU : u(0.4, 6) * pick([1, -1])));
  if (R() < 0.1) o.pickCenter = [u(0.2, 0.8) * w, u(0.2, 0.8) * h];
  const keeps = [];
  if (R() < 0.12) for (let i = int(1, 2); i > 0; i--) { const x = u(0, w), y = u(0, h), s = u(4, 0.3 * w); keeps.push(R() < 0.5 ? circle(x, y, s) : rect(x - s, y - s / 2, x + s, y + s / 2)); }

  // Where the plate sits in the sketch plane.
  const ang = R() < 0.6 ? 0 : R() < 0.5 ? TAU / 4 : u(0, TAU), dx = u(-400, 400), dy = u(-400, 400), cs = Math.cos(ang), sn = Math.sin(ang);
  const mv = (x, y) => [x * cs - y * sn + dx, x * sn + y * cs + dy];
  const move = c => { if (!c.arc) return seg(...mv(c.x0, c.y0), ...mv(c.x1, c.y1)); const [x, y] = mv(c.cx, c.cy); return arc(x, y, c.r, c.a0 + ang, c.sw); };
  if (o.pickCenter) o.pickCenter = mv(...o.pickCenter);
  // Edges arrive in any order and direction, as they do from a CAD face.
  const shuffle = a => { for (let i = a.length - 1; i > 0; i--) { const j = Math.floor(R() * (i + 1)); [a[i], a[j]] = [a[j], a[i]]; } return a; };
  const turnRound = c => R() < 0.5 ? c : c.arc ? arc(c.cx, c.cy, c.r, c.a0 + c.sw, -c.sw) : seg(c.x1, c.y1, c.x0, c.y0);
  const L = loops.map(l => l.map(move));
  o.fitted = pattern === 'CIRCLE' && Math.floor(n / 9) % 4 !== 3; // every fourth round-hole plate keeps plain circles
  return { n, shape, layout, pattern, strutKind, o, loops: L, edges: shuffle(L.flat().map(turnRound)), keeps: keeps.map(l => l.map(move)), struts: struts.map(move) };
}
