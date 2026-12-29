// ==== BLUEPOCKET CORE: plain 2D geometry, millimeters, no CAD calls ====
// Everything between these markers is also run outside Onshape by test/ and web/, so the code that
// is tested is the code that ships. Keep to the simple subset of FeatureScript that
// test/transpile.mjs understands: numbers, arrays, maps, no units, no vectors, no ^.
//
// How a pocket is made. Each pattern cell is shrunk by half a strut plus the corner radius. Then
// everything closer to the outline, a hole or a strut than its clearance plus the corner radius is
// removed. What is left (the "core") only has corners that point outward, so growing it back by the
// corner radius rounds every corner with the full radius and lands exactly on the clearances.
//
// Curves are directed maps, lines or arcs, with the material (or the pocket core) on their left.

const BP_EPS = 1e-6;      // validity slack
const BP_JOIN = 3e-4;     // ends this close are the same point
const BP_SHORT = 1e-4;    // pieces shorter than this are dropped
const BP_NUDGE = 2e-4;    // keeps cell edges off clearance lines they would coincide with
const BP_TAU = 6.283185307179586;

function bpSeg(x0 is number, y0 is number, x1 is number, y1 is number) returns map
{
    const dx = x1 - x0;
    const dy = y1 - y0;
    const len = sqrt(dx * dx + dy * dy);
    const inv = len > 0 ? 1 / len : 0;
    return { "arc" : false, "x0" : x0, "y0" : y0, "x1" : x1, "y1" : y1, "len" : len, "ux" : dx * inv, "uy" : dy * inv };
}

function bpArc(cx is number, cy is number, r is number, a0 is number, sw is number) returns map
{
    return { "arc" : true, "cx" : cx, "cy" : cy, "r" : r, "a0" : a0, "sw" : sw, "len" : r * abs(sw),
            "x0" : cx + r * bpCos(a0), "y0" : cy + r * bpSin(a0),
            "x1" : cx + r * bpCos(a0 + sw), "y1" : cy + r * bpSin(a0 + sw) };
}

// Arc through three points, or a line when they are in a row.
function bpArc3(x0 is number, y0 is number, xm is number, ym is number, x1 is number, y1 is number) returns map
{
    const ax = xm - x0;
    const ay = ym - y0;
    const bx = x1 - x0;
    const by = y1 - y0;
    const cr = ax * by - ay * bx;
    const chord = sqrt(bx * bx + by * by);
    if (abs(cr) < 1e-9 * max(1, chord * chord))
        return bpSeg(x0, y0, x1, y1);
    const a2 = ax * ax + ay * ay;
    const b2 = bx * bx + by * by;
    const ux = (by * a2 - ay * b2) / (2 * cr);
    const uy = (ax * b2 - bx * a2) / (2 * cr);
    const a0 = bpAtan2(-uy, -ux);
    const a1 = bpAtan2(by - uy, bx - ux);
    var sw = bpWrap(a1 - a0);
    if (cr < 0)
        sw = sw - BP_TAU; // clockwise
    return bpArc(x0 + ux, y0 + uy, sqrt(ux * ux + uy * uy), a0, sw);
}

// Angle in [0, 2 pi).
function bpWrap(a is number) returns number
{
    var w = a - BP_TAU * floor(a / BP_TAU);
    if (w >= BP_TAU)
        w = 0;
    return w;
}

function bpAt(c is map, t is number) returns array
{
    if (c.arc)
    {
        const a = c.a0 + c.sw * t;
        return [c.cx + c.r * bpCos(a), c.cy + c.r * bpSin(a)];
    }
    return [c.x0 + (c.x1 - c.x0) * t, c.y0 + (c.y1 - c.y0) * t];
}

// Unit normal to the right of the curve: away from the material / core.
function bpRight(c is map, t is number) returns array
{
    if (c.arc)
    {
        const a = c.a0 + c.sw * t;
        const s = c.sw > 0 ? 1 : -1;
        return [s * bpCos(a), s * bpSin(a)];
    }
    return [c.uy, -c.ux];
}

function bpReverse(c is map) returns map
{
    if (c.arc)
        return bpArc(c.cx, c.cy, c.r, c.a0 + c.sw, -c.sw);
    return bpSeg(c.x1, c.y1, c.x0, c.y0);
}

// [xmin, ymin, xmax, ymax]
function bpBox(c is map) returns array
{
    var b = [min(c.x0, c.x1), min(c.y0, c.y1), max(c.x0, c.x1), max(c.y0, c.y1)];
    if (c.arc)
    {
        const lo = min(c.a0, c.a0 + c.sw);
        const hi = max(c.a0, c.a0 + c.sw);
        const q = BP_TAU / 4;
        for (var k = ceil(lo / q); k * q <= hi; k += 1)
        {
            const x = c.cx + c.r * bpCos(k * q);
            const y = c.cy + c.r * bpSin(k * q);
            b = [min(b[0], x), min(b[1], y), max(b[2], x), max(b[3], y)];
        }
    }
    return b;
}

function bpApart(a is array, b is array, gap is number) returns boolean
{
    return a[0] > b[2] + gap || b[0] > a[2] + gap || a[1] > b[3] + gap || b[1] > a[3] + gap;
}

// Where on an arc (0 to 1) an angle is; outside that range when it is off the arc.
function bpArcT(c is map, ang is number) returns number
{
    const s = c.sw > 0 ? 1 : -1;
    const full = abs(c.sw);
    const d = bpWrap((ang - c.a0) * s);
    if (d > full && BP_TAU - d < d - full)
        return (d - BP_TAU) / full;
    return d / full;
}

function bpDist(c is map, x is number, y is number) returns number
{
    if (c.arc)
    {
        const dx = x - c.cx;
        const dy = y - c.cy;
        const rho = sqrt(dx * dx + dy * dy);
        if (rho > 0)
        {
            const t = bpArcT(c, bpAtan2(dy, dx));
            if (t >= 0 && t <= 1)
                return abs(rho - c.r);
        }
        const d0 = (x - c.x0) * (x - c.x0) + (y - c.y0) * (y - c.y0);
        const d1 = (x - c.x1) * (x - c.x1) + (y - c.y1) * (y - c.y1);
        return sqrt(min(d0, d1));
    }
    const s = (x - c.x0) * c.ux + (y - c.y0) * c.uy;
    const w = s < 0 ? 0 : (s > c.len ? c.len : s);
    const ex = x - c.x0 - w * c.ux;
    const ey = y - c.y0 - w * c.uy;
    return sqrt(ex * ex + ey * ey);
}

// Every place two curves meet, as [t on a, t on b]. Overlapping curves give the ends of the overlap.
function bpHits(a is map, b is map) returns array
{
    var out = [];
    if (!a.arc && !b.arc)
    {
        const cr = a.ux * b.uy - a.uy * b.ux;
        const wx = b.x0 - a.x0;
        const wy = b.y0 - a.y0;
        if (abs(cr) < 1e-10)
        {
            if (abs(a.ux * wy - a.uy * wx) > 1e-5)
                return [];
            const p = (wx * a.ux + wy * a.uy) / a.len;
            const q = ((b.x1 - a.x0) * a.ux + (b.y1 - a.y0) * a.uy) / a.len;
            const m = (-wx * b.ux - wy * b.uy) / b.len;
            const n = ((a.x1 - b.x0) * b.ux + (a.y1 - b.y0) * b.uy) / b.len;
            return [[p, 0], [q, 1], [0, m], [1, n]];
        }
        return [[(wx * b.uy - wy * b.ux) / cr / a.len, (wx * a.uy - wy * a.ux) / cr / b.len]];
    }
    if (a.arc && b.arc)
    {
        const dx = b.cx - a.cx;
        const dy = b.cy - a.cy;
        const d2 = dx * dx + dy * dy;
        const d = sqrt(d2);
        if (d < 1e-7)
        {
            if (abs(a.r - b.r) > 1e-5)
                return [];
            return [[bpArcT(a, b.a0), 0], [bpArcT(a, b.a0 + b.sw), 1], [0, bpArcT(b, a.a0)], [1, bpArcT(b, a.a0 + a.sw)]];
        }
        const m = (d2 + a.r * a.r - b.r * b.r) / (2 * d);
        const h2 = a.r * a.r - m * m;
        if (h2 <= 0)
            return [];
        const h = sqrt(h2);
        for (var s in [1, -1])
        {
            const x = a.cx + (m * dx - s * h * dy) / d;
            const y = a.cy + (m * dy + s * h * dx) / d;
            out = append(out, [bpArcT(a, bpAtan2(y - a.cy, x - a.cx)), bpArcT(b, bpAtan2(y - b.cy, x - b.cx))]);
        }
        return out;
    }
    if (a.arc)
    {
        for (var h in bpHits(b, a))
            out = append(out, [h[1], h[0]]);
        return out;
    }
    // Line a, arc b.
    const fx = a.x0 - b.cx;
    const fy = a.y0 - b.cy;
    const p = -(fx * a.ux + fy * a.uy);
    const ex = fx + p * a.ux;
    const ey = fy + p * a.uy;
    const h2 = b.r * b.r - ex * ex - ey * ey;
    if (h2 <= 0)
        return [];
    const h = sqrt(h2);
    for (var s in [p - h, p + h])
        out = append(out, [s / a.len, bpArcT(b, bpAtan2(fy + s * a.uy, fx + s * a.ux))]);
    return out;
}

function bpSort(values is array) returns array
{
    var out = values;
    for (var i = 1; i < size(out); i += 1)
    {
        const v = out[i];
        var j = i - 1;
        while (j >= 0 && out[j] > v)
        {
            out[j + 1] = out[j];
            j -= 1;
        }
        out[j + 1] = v;
    }
    return out;
}

// Twice the signed area under a curve, about the origin.
function bpSweepArea(c is map) returns number
{
    var a = c.x0 * c.y1 - c.x1 * c.y0;
    if (c.arc)
        a += c.r * c.r * (c.sw - bpSin(c.sw));
    return a;
}

function bpArea(loop is array) returns number
{
    var a = 0;
    for (var c in loop)
        a += bpSweepArea(c);
    return a / 2;
}

// Net number of times the curves go around a point: 1 inside the plate, 0 in a hole or outside.
function bpTurns(curves is array, x is number, y is number) returns number
{
    var sum = 0;
    for (var c in curves)
    {
        if (!c.arc && (c.y0 > y) == (c.y1 > y))
            continue;
        const side = (c.x1 - c.x0) * (y - c.y0) - (c.y1 - c.y0) * (x - c.x0);
        // The chord crosses the ray going right from the point...
        if (c.y0 <= y && c.y1 > y && side > 0)
            sum += 1;
        if (c.y0 > y && c.y1 <= y && side <= 0)
            sum -= 1;
        // ...or the point is between an arc and its chord.
        if (c.arc && (x - c.cx) * (x - c.cx) + (y - c.cy) * (y - c.cy) < c.r * c.r)
        {
            if (abs(c.sw) > BP_TAU - 1e-9)
                sum += c.sw > 0 ? 1 : -1;
            else if (c.sw > 0 && side <= 0)
                sum += 1;
            else if (c.sw < 0 && side > 0)
                sum -= 1;
        }
    }
    return sum;
}

// Joins loose edges, in any order and direction, into closed loops. A loop is [curves].
function bpLoops(edges is array) returns map
{
    var used = [];
    for (var e in edges)
        used = append(used, e.len < 1e-5);
    var loops = [];
    for (var i = 0; i < size(edges); i += 1)
    {
        if (used[i])
            continue;
        used[i] = true;
        var loop = [edges[i]];
        var ex = edges[i].x1;
        var ey = edges[i].y1;
        while (abs(ex - loop[0].x0) + abs(ey - loop[0].y0) > 2e-3)
        {
            var best = -1;
            var bestD = 4e-3;
            var flip = false;
            for (var j = 0; j < size(edges); j += 1)
            {
                if (used[j])
                    continue;
                const d0 = abs(edges[j].x0 - ex) + abs(edges[j].y0 - ey);
                const d1 = abs(edges[j].x1 - ex) + abs(edges[j].y1 - ey);
                if (min(d0, d1) < bestD)
                {
                    bestD = min(d0, d1);
                    best = j;
                    flip = d1 < d0;
                }
            }
            if (best < 0)
                return { "loops" : [], "error" : "The outline or a hole is not a closed loop." };
            used[best] = true;
            const next = flip ? bpReverse(edges[best]) : edges[best];
            loop = append(loop, next);
            ex = next.x1;
            ey = next.y1;
        }
        loops = append(loops, loop);
    }
    return { "loops" : loops, "error" : "" };
}

function bpFlip(loop is array) returns array
{
    var out = [];
    for (var i = size(loop) - 1; i >= 0; i -= 1)
        out = append(out, bpReverse(loop[i]));
    return out;
}

function bpEmptyField() returns map
{
    return { "walls" : [], "curves" : [] };
}

// Adds one closed loop (material on its left) to a clearance field: `walls` are the edges with the
// distance the pocket core must keep, `curves` the lines and arcs exactly that far away.
function bpAddLoop(field is map, loop is array, gap is number) returns map
{
    const d = max(gap, 2e-3); // never zero, or nothing would mark the inside of the edge
    var walls = field.walls;
    var curves = field.curves;
    const n = size(loop);
    for (var i = 0; i < n; i += 1)
    {
        const c = loop[i];
        const b = bpBox(c);
        walls = append(walls, { "c" : c, "d" : d, "box" : [b[0] - d, b[1] - d, b[2] + d, b[3] + d] });
        var off = undefined;
        if (!c.arc)
            off = bpSeg(c.x0 - d * c.uy, c.y0 + d * c.ux, c.x1 - d * c.uy, c.y1 + d * c.ux);
        else
        {
            const r = c.sw > 0 ? c.r - d : c.r + d;
            if (r > 1e-3)
                off = bpArc(c.cx, c.cy, r, c.a0, c.sw);
        }
        if (off != undefined)
            curves = append(curves, { "c" : off, "box" : bpBox(off) });
        // A corner poking into the material: the clearance goes round it in an arc.
        const g = loop[(i + 1) % n];
        const n0 = bpRight(c, 1);
        const n1 = bpRight(g, 0);
        const cr = n0[0] * n1[1] - n0[1] * n1[0];
        const dt = n0[0] * n1[0] + n0[1] * n1[1];
        var turn = -bpAtan2(cr, dt);
        if (dt < -0.999999)
            turn = BP_TAU / 2;
        if (turn > 1e-7 && !(n == 1 && c.arc))
        {
            const arc = bpArc(c.x1, c.y1, d, bpAtan2(-n0[1], -n0[0]), -turn);
            curves = append(curves, { "c" : arc, "box" : bpBox(arc) });
        }
    }
    return { "walls" : walls, "curves" : curves };
}

// A strut along a line or arc: a loop that goes there and straight back.
function bpAddStrut(field is map, c is map, d is number) returns map
{
    return bpAddLoop(field, [c, bpReverse(c)], d);
}

// The part of convex polygon p (counterclockwise) on the inner side of a line; (nx, ny) points out.
function bpClip(p is array, mx is number, my is number, nx is number, ny is number) returns array
{
    var out = [];
    const n = size(p);
    for (var k = 0; k < n; k += 1)
    {
        const a = p[k];
        const b = p[(k + 1) % n];
        const da = (a[0] - mx) * nx + (a[1] - my) * ny;
        const db = (b[0] - mx) * nx + (b[1] - my) * ny;
        if (da <= 0)
            out = append(out, a);
        if ((da <= 0) != (db <= 0))
        {
            const t = da / (da - db);
            out = append(out, [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t]);
        }
    }
    return out;
}

function bpInset(p is array, d is number) returns array
{
    var out = p;
    const n = size(p);
    for (var i = 0; i < n; i += 1)
    {
        const a = p[i];
        const b = p[(i + 1) % n];
        const ex = b[0] - a[0];
        const ey = b[1] - a[1];
        const len = sqrt(ex * ex + ey * ey);
        if (len < 1e-7)
            continue;
        const nx = ey / len;
        const ny = -ex / len;
        out = bpClip(out, a[0] - d * nx, a[1] - d * ny, nx, ny);
        if (size(out) < 3)
            return [];
    }
    // Drop repeated points.
    var clean = [];
    for (var q in out)
        if (size(clean) == 0 || abs(q[0] - clean[size(clean) - 1][0]) + abs(q[1] - clean[size(clean) - 1][1]) > 1e-3)
            clean = append(clean, q);
    while (size(clean) > 1 && abs(clean[0][0] - clean[size(clean) - 1][0]) + abs(clean[0][1] - clean[size(clean) - 1][1]) <= 1e-3)
        clean = subArray(clean, 0, size(clean) - 1);
    return size(clean) < 3 ? [] : clean;
}

// How far (x, y) is inside a convex polygon; negative outside.
function bpDepth(edges is array, x is number, y is number) returns number
{
    var d = 1e9;
    for (var e in edges)
        d = min(d, (y - e.y0) * e.ux - (x - e.x0) * e.uy);
    return d;
}

function bpInRounds(rounds is array, x is number, y is number, slack is number) returns boolean
{
    for (var c in rounds)
    {
        const rho = sqrt((x - c.cx) * (x - c.cx) + (y - c.cy) * (y - c.cy));
        if (c.sw > 0 ? rho > c.r + slack : rho < c.r - slack)
            return false;
    }
    return true;
}

function bpClearOf(walls is array, x is number, y is number) returns boolean
{
    for (var w in walls)
        if (x > w.box[0] && x < w.box[2] && y > w.box[1] && y < w.box[3] && bpDist(w.c, x, y) < w.d - BP_EPS)
            return false;
    return true;
}

// The pieces of one shrunken cell that keep every clearance. `edges`: its straight sides,
// `rounds`: circles it must stay inside (counterclockwise) or outside (clockwise).
// Returns closed loops: counterclockwise = a pocket core, clockwise = something left standing
// inside one.
function bpTrace(edges is array, rounds is array, field is map, solid is array) returns map
{
    var curves = [];
    for (var e in edges)
        curves = append(curves, { "c" : e, "box" : bpBox(e), "kind" : 0 });
    for (var c in rounds)
        curves = append(curves, { "c" : c, "box" : bpBox(c), "kind" : 1 });
    for (var f in field.curves)
        curves = append(curves, { "c" : f.c, "box" : f.box, "kind" : 2 });
    const n = size(curves);
    var cuts = [];
    for (var i = 0; i < n; i += 1)
        cuts = append(cuts, [0, 1]);
    for (var i = 0; i < n; i += 1)
    {
        for (var j = i + 1; j < n; j += 1)
        {
            if (curves[i].kind == 0 && curves[j].kind == 0)
                continue;
            if (bpApart(curves[i].box, curves[j].box, 1e-4))
                continue;
            const a = curves[i].c;
            const b = curves[j].c;
            const ta = 1e-4 / a.len;
            const tb = 1e-4 / b.len;
            for (var h in bpHits(a, b))
            {
                if (h[0] < -ta || h[0] > 1 + ta || h[1] < -tb || h[1] > 1 + tb)
                    continue;
                if (h[0] > 0 && h[0] < 1)
                    cuts[i] = append(cuts[i], h[0]);
                if (h[1] > 0 && h[1] < 1)
                    cuts[j] = append(cuts[j], h[1]);
            }
        }
    }
    var pieces = [];
    for (var i = 0; i < n; i += 1)
    {
        const c = curves[i].c;
        const kind = curves[i].kind;
        const ts = bpSort(cuts[i]);
        var from = 0;
        for (var k = 1; k < size(ts); k += 1)
        {
            if ((ts[k] - from) * c.len < BP_SHORT)
                continue;
            const t0 = from;
            const t1 = ts[k];
            from = t1;
            const m = bpAt(c, (t0 + t1) / 2);
            // Two spots, because one alone can sit exactly where another clearance touches.
            const m2 = bpAt(c, t0 + 0.29 * (t1 - t0));
            if (kind != 0 && (bpDepth(edges, m[0], m[1]) < -BP_EPS || bpDepth(edges, m2[0], m2[1]) < -BP_EPS))
                continue;
            if (!bpInRounds(rounds, m[0], m[1], BP_EPS) || !bpInRounds(rounds, m2[0], m2[1], BP_EPS))
                continue;
            if (!bpClearOf(field.walls, m[0], m[1]) || !bpClearOf(field.walls, m2[0], m2[1]))
                continue;
            if (bpTurns(solid, m[0], m[1]) != 1)
                continue;
            const p0 = bpAt(c, t0);
            const p1 = bpAt(c, t1);
            // The same piece from two overlapping curves counts once.
            var twin = false;
            for (var q in pieces)
                if (abs(q.x0 - p0[0]) + abs(q.y0 - p0[1]) < BP_JOIN && abs(q.x1 - p1[0]) + abs(q.y1 - p1[1]) < BP_JOIN
                    && abs(q.xm - m[0]) + abs(q.ym - m[1]) < 5e-3)
                    twin = true;
            if (!twin)
                pieces = append(pieces, { "i" : i, "t0" : t0, "t1" : t1, "x0" : p0[0], "y0" : p0[1],
                            "x1" : p1[0], "y1" : p1[1], "xm" : m[0], "ym" : m[1], "r0" : bpRight(c, t0), "r1" : bpRight(c, t1) });
        }
    }
    var used = [];
    for (var p in pieces)
        used = append(used, false);
    var loops = [];
    for (var s = 0; s < size(pieces); s += 1)
    {
        if (used[s])
            continue;
        var chain = [];
        var cur = s;
        var closed = false;
        while (!closed)
        {
            used[cur] = true;
            chain = append(chain, pieces[cur]);
            const p = pieces[cur];
            var best = -1;
            var bestTurn = -100;
            for (var j = 0; j < size(pieces); j += 1)
            {
                if (used[j] && j != s)
                    continue;
                const q = pieces[j];
                if (abs(q.x0 - p.x1) + abs(q.y0 - p.y1) > BP_JOIN)
                    continue;
                var turn = bpAtan2(p.r1[0] * q.r0[1] - p.r1[1] * q.r0[0], p.r1[0] * q.r0[0] + p.r1[1] * q.r0[1]);
                if (turn > 3.1415)
                    turn = -turn;
                if (turn > bestTurn)
                {
                    bestTurn = turn;
                    best = j;
                }
            }
            if (best < 0)
                return { "ok" : false, "loops" : [] };
            if (best == s)
                closed = true;
            else
                cur = best;
        }
        // Join pieces that are really one line or arc.
        var merged = [];
        for (var p in chain)
        {
            const tail = size(merged) - 1;
            if (tail >= 0 && merged[tail].i == p.i && abs(merged[tail].t1 - p.t0) < 1e-9)
                merged[tail].t1 = p.t1;
            else
                merged = append(merged, { "i" : p.i, "t0" : p.t0, "t1" : p.t1 });
        }
        const last = size(merged) - 1;
        if (last > 0 && merged[0].i == merged[last].i)
        {
            const c = curves[merged[0].i].c;
            const whole = c.arc && abs(abs(c.sw) - BP_TAU) < 1e-9;
            if (abs(merged[last].t1 - merged[0].t0) < 1e-9)
            {
                merged[0].t0 = merged[last].t0;
                merged = subArray(merged, 0, last);
            }
            else if (whole && merged[0].t0 < 1e-9 && merged[last].t1 > 1 - 1e-9)
            {
                merged[0].t0 = merged[last].t0 - 1;
                merged = subArray(merged, 0, last);
            }
        }
        var loop = [];
        for (var p in merged)
        {
            const c = curves[p.i].c;
            if (c.arc)
                loop = append(loop, bpArc(c.cx, c.cy, c.r, c.a0 + c.sw * p.t0, c.sw * (p.t1 - p.t0)));
            else
            {
                const a = bpAt(c, p.t0);
                const b = bpAt(c, p.t1);
                loop = append(loop, bpSeg(a[0], a[1], b[0], b[1]));
            }
        }
        loops = append(loops, loop);
    }
    return { "ok" : true, "loops" : loops };
}

// Counterclockwise angle from direction a to direction b.
function bpCcw(ax is number, ay is number, bx is number, by is number) returns number
{
    return bpWrap(bpAtan2(ax * by - ay * bx, ax * bx + ay * by));
}

// Places where the pockets would pinch the plate thinner than a strut: two corners of the cores
// facing each other. Returns short struts that hold those places open.
function bpNecks(loops is array, r is number, rib is number) returns array
{
    var corners = [];
    for (var loop in loops)
        for (var i = 0; i < size(loop); i += 1)
        {
            const c = loop[i];
            const g = loop[(i + 1) % size(loop)];
            const n0 = bpRight(c, 1);
            const n1 = bpRight(g, 0);
            const turn = bpCcw(n0[0], n0[1], n1[0], n1[1]);
            if (turn > 0.02 && turn < 3.3)
                corners = append(corners, { "x" : c.x1, "y" : c.y1, "n" : n0, "turn" : turn });
        }
    const want = 2 * r + rib;
    var struts = [];
    for (var i = 0; i < size(corners); i += 1)
        for (var j = i + 1; j < size(corners); j += 1)
        {
            const a = corners[i];
            const b = corners[j];
            const dx = b.x - a.x;
            const dy = b.y - a.y;
            const d = sqrt(dx * dx + dy * dy);
            if (d > want - 2e-3 || d < 1e-3)
                continue;
            if (bpWrap(bpCcw(a.n[0], a.n[1], dx, dy) + 0.05) > a.turn + 0.1 || bpWrap(bpCcw(b.n[0], b.n[1], -dx, -dy) + 0.05) > b.turn + 0.1)
                continue;
            const h = want / 2 / d;
            const mx = (a.x + b.x) / 2;
            const my = (a.y + b.y) / 2;
            struts = append(struts, bpSeg(mx + dy * h, my - dx * h, mx - dy * h, my + dx * h));
        }
    return struts;
}

// Directions (angles) for `count` struts out of a hole at (x, y) inside a cell: toward the cell's
// corners when they are spread well enough round it, else evenly spaced from `start`.
function bpStrutAngles(edges is array, x is number, y is number, count is number, start is number, even is boolean) returns array
{
    const step = BP_TAU / count;
    var plain = [];
    for (var k = 0; k < count; k += 1)
        plain = append(plain, start + k * step);
    if (even || size(edges) < count)
        return plain;
    var angles = [];
    for (var e in edges)
        angles = append(angles, bpWrap(bpAtan2(e.y0 - y, e.x0 - x)));
    var best = [];
    var bestOff = 0.4 * step;
    for (var a in angles)
    {
        var pick = [];
        var worst = 0;
        for (var k = 0; k < count; k += 1)
        {
            var near = 0;
            var off = 100;
            for (var b in angles)
            {
                const g = bpWrap(b - a - k * step + BP_TAU / 2) - BP_TAU / 2;
                if (abs(g) < abs(off))
                {
                    off = g;
                    near = b;
                }
            }
            pick = append(pick, near);
            worst = max(worst, abs(off));
        }
        if (worst < bestOff - 1e-9)
        {
            bestOff = worst;
            best = pick;
        }
    }
    return size(best) == 0 ? plain : best;
}

// Grows a core by the corner radius: the finished pocket outline.
function bpGrow(loop is array, r is number) returns map
{
    var parts = [];
    for (var c in loop)
        if (c.len > 0.01 || (c.arc && abs(c.sw) > 0.1))
            parts = append(parts, c);
    const n = size(parts);
    var body = [];
    if (n == 1 && parts[0].arc && abs(parts[0].sw) > BP_TAU - 1e-6)
    {
        const c = parts[0];
        const whole = bpArc(c.cx, c.cy, c.r + r, 0, BP_TAU);
        return { "ok" : true, "curves" : [whole], "area" : bpArea([whole]) };
    }
    if (n < 2)
        return { "ok" : false, "curves" : [], "area" : 0 };
    for (var c in parts)
    {
        const n0 = bpRight(c, 0);
        const n1 = bpRight(c, 1);
        const m = bpAt(c, 0.5);
        const nm = bpRight(c, 0.5);
        body = append(body, { "arc" : c.arc, "x0" : c.x0 + r * n0[0], "y0" : c.y0 + r * n0[1],
                    "xm" : m[0] + r * nm[0], "ym" : m[1] + r * nm[1], "x1" : c.x1 + r * n1[0], "y1" : c.y1 + r * n1[1] });
    }
    var corner = [];
    for (var i = 0; i < n; i += 1)
    {
        const c = parts[i];
        const j = (i + 1) % n;
        const g = parts[j];
        const n0 = bpRight(c, 1);
        const n1 = bpRight(g, 0);
        const turn = bpCcw(n0[0], n0[1], n1[0], n1[1]);
        if (turn > 3.3 && turn < BP_TAU - 0.025)
            return { "ok" : false, "curves" : [], "area" : 0 }; // a corner pointing inward: never drawn
        if (turn > 3.3 || r * turn < 5e-3)
        {
            const x = (body[i].x1 + body[j].x0) / 2;
            const y = (body[i].y1 + body[j].y0) / 2;
            body[i].x1 = x;
            body[i].y1 = y;
            body[j].x0 = x;
            body[j].y0 = y;
            corner = append(corner, undefined);
        }
        else
        {
            const a = bpAtan2(n0[1], n0[0]) + turn / 2;
            corner = append(corner, [(c.x1 + g.x0) / 2 + r * bpCos(a), (c.y1 + g.y0) / 2 + r * bpSin(a)]);
        }
    }
    var out = [];
    for (var i = 0; i < n; i += 1)
    {
        const b = body[i];
        const g = body[(i + 1) % n];
        // An arc around a sharp corner of the clearance itself shrinks to a point.
        const point = b.arc && abs(b.x1 - b.x0) + abs(b.y1 - b.y0) < 3e-3 && parts[i].len < 7 * r + 0.01 && parts[i].sw < 0 && parts[i].r < r + 3e-3;
        if (point && corner[i] == undefined)
        {
            body[(i + 1) % n].x0 = b.x0;
            body[(i + 1) % n].y0 = b.y0;
            continue;
        }
        if (!point)
            out = append(out, b.arc ? bpArc3(b.x0, b.y0, b.xm, b.ym, b.x1, b.y1) : bpSeg(b.x0, b.y0, b.x1, b.y1));
        if (corner[i] != undefined)
            out = append(out, bpArc3(point ? b.x0 : b.x1, point ? b.y0 : b.y1, corner[i][0], corner[i][1], g.x0, g.y0));
    }
    return { "ok" : true, "curves" : out, "area" : bpArea(out) };
}

// All pockets of one cell. `cell`: poly (counterclockwise corners), rounds (circles), x, y (its
// center), onX / onY (it straddles that mirror line, so whatever is added must be symmetric).
function bpCellPockets(cell is map, plate is map, o is map) returns map
{
    const none = { "pockets" : [], "failed" : 0 };
    const h = o.rib / 2 + o.radius + BP_NUDGE;
    var edges = [];
    var box = [-1e9, -1e9, 1e9, 1e9];
    if (size(cell.poly) > 0)
    {
        const p = bpInset(cell.poly, h);
        if (size(p) < 3)
            return none;
        box = [1e9, 1e9, -1e9, -1e9];
        for (var i = 0; i < size(p); i += 1)
        {
            const q = p[(i + 1) % size(p)];
            edges = append(edges, bpSeg(p[i][0], p[i][1], q[0], q[1]));
            box = [min(box[0], p[i][0]), min(box[1], p[i][1]), max(box[2], p[i][0]), max(box[3], p[i][1])];
        }
    }
    var rounds = [];
    for (var c in cell.rounds)
    {
        const r = c.inside ? c.r - h : c.r + h;
        if (r < 1e-3)
        {
            if (c.inside)
                return none;
            continue;
        }
        rounds = append(rounds, bpArc(c.x, c.y, r, 0.1234, c.inside ? BP_TAU : -BP_TAU));
        if (c.inside)
            box = [max(box[0], c.x - r), max(box[1], c.y - r), min(box[2], c.x + r), min(box[3], c.y + r)];
    }
    if (bpApart(box, plate.box, 0))
        return none;
    // Only what is near this cell matters.
    var field = bpEmptyField();
    var walls = [];
    for (var w in plate.field.walls)
        if (!bpApart(w.box, box, 1e-3))
            walls = append(walls, w);
    var near = [];
    for (var c in plate.field.curves)
        if (!bpApart(c.box, box, 1e-3))
            near = append(near, c);
    field = { "walls" : walls, "curves" : near };
    var loops = [];
    if (size(walls) == 0 && size(rounds) == 0)
    {
        if (bpTurns(plate.solid, edges[0].x0, edges[0].y0) != 1)
            return none;
        loops = [edges];
    }
    else
    {
        var done = false;
        var strutted = []; // spots that already have struts
        for (var pass = 0; pass < 8 && !done; pass += 1)
        {
            const traced = bpTrace(edges, rounds, field, plate.solid);
            if (!traced.ok)
                return { "pockets" : [], "failed" : 1 };
            loops = [];
            var added = [];
            for (var loop in traced.loops)
            {
                const a = bpArea(loop);
                if (a > 0)
                {
                    loops = append(loops, loop);
                    continue;
                }
                if (a > -1e-4)
                    continue;
                // Something stands free inside this pocket (a hole's ring): run struts to it.
                var b = bpBox(loop[0]);
                for (var c in loop)
                {
                    const cb = bpBox(c);
                    b = [min(b[0], cb[0]), min(b[1], cb[1]), max(b[2], cb[2]), max(b[3], cb[3])];
                }
                const x = (b[0] + b[2]) / 2;
                const y = (b[1] + b[3]) / 2;
                const midX = cell.onX && abs(x - cell.x) < 1e-3;
                const midY = cell.onY && abs(y - cell.y) < 1e-3;
                // Work on the first-quadrant twin, so mirrored holes get mirrored struts.
                const fx = cell.onX && x < cell.x && !midX ? -1 : 1;
                const fy = cell.onY && y < cell.y && !midY ? -1 : 1;
                var count = o.strutsPerHole;
                if (midX && midY && count % 2 == 1)
                    count += 1;
                for (var s in strutted)
                    if (abs(s[0] - x) + abs(s[1] - y) < 0.5)
                        count += 2;
                const start = midX ? BP_TAU / 4 : (midY ? 0 : bpAtan2(y * fy - cell.y * fy, x * fx - cell.x * fx));
                const px = cell.x + (x - cell.x) * fx;
                const py = cell.y + (y - cell.y) * fy;
                var reach = 2 * h;
                for (var e in edges)
                    reach = max(reach, sqrt((e.x0 - px) * (e.x0 - px) + (e.y0 - py) * (e.y0 - py)) + 2 * h);
                if (size(edges) == 0)
                    reach = 2 * (box[2] - box[0] + box[3] - box[1]);
                for (var ang in bpStrutAngles(edges, px, py, count, start, midX || midY || size(rounds) > 0))
                    added = append(added, bpSeg(x, y, x + fx * reach * bpCos(ang), y + fy * reach * bpSin(ang)));
                strutted = append(strutted, [x, y]);
            }
            if (size(added) == 0)
                added = bpNecks(loops, o.radius, plate.thin);
            if (size(added) == 0)
                done = true;
            for (var i = 0; i < size(added); i += 1)
                field = bpAddStrut(field, added[i], o.rib / 2 + o.radius + 1e-4 * (1 + (i + 5 * pass) % 13));
        }
        if (!done)
            return { "pockets" : [], "failed" : 1 };
    }
    var pockets = [];
    var failed = 0;
    for (var loop in loops)
    {
        const g = bpGrow(loop, o.radius);
        if (!g.ok)
        {
            if (bpArea(loop) > 0.5)
                failed += 1;
        }
        else if (g.area >= o.minArea)
            pockets = append(pockets, { "curves" : g.curves, "area" : g.area });
    }
    return { "pockets" : pockets, "failed" : failed };
}

function bpMirrorPocket(p is map, mx is number, my is number, flipX is boolean, flipY is boolean) returns map
{
    var out = [];
    for (var i = 0; i < size(p.curves); i += 1)
    {
        const c = p.curves[flipX != flipY ? size(p.curves) - 1 - i : i];
        const sx = flipX ? -1 : 1;
        const sy = flipY ? -1 : 1;
        var m = undefined;
        if (c.arc)
        {
            var a = c.a0;
            if (flipX)
                a = BP_TAU / 2 - a;
            if (flipY)
                a = -a;
            m = bpArc(mx + sx * (c.cx - mx), my + sy * (c.cy - my), c.r, a, flipX != flipY ? -c.sw : c.sw);
        }
        else
            m = bpSeg(mx + sx * (c.x0 - mx), my + sy * (c.y0 - my), mx + sx * (c.x1 - mx), my + sy * (c.y1 - my));
        out = append(out, flipX != flipY ? bpReverse(m) : m);
    }
    return { "curves" : out, "area" : p.area };
}

function bpPocketBox(p is map) returns array
{
    var b = bpBox(p.curves[0]);
    for (var c in p.curves)
    {
        const q = bpBox(c);
        b = [min(b[0], q[0]), min(b[1], q[1]), max(b[2], q[2]), max(b[3], q[3])];
    }
    return b;
}

// Is the drawing the same after mirroring it? axis 0: left-right, 1: up-down.
function bpIsMirrored(curves is array, axis is number, mid is number, tol is number) returns boolean
{
    for (var c in curves)
        for (var t in [0, 0.31, 0.5, 0.77])
        {
            var q = bpAt(c, t);
            q[axis] = 2 * mid - q[axis];
            var found = false;
            for (var k in curves)
            {
                if (bpDist(k, q[0], q[1]) < tol)
                {
                    found = true;
                    break;
                }
            }
            if (!found)
                return false;
        }
    return true;
}
