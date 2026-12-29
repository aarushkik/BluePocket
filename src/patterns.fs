
// ---- The plate ----

const BP_MOD = 65536 * 32768 - 1; // written as a product: the plain number was read as -1 in Onshape

// Next pseudo-random state; state / BP_MOD is between 0 and 1. The same seed gives the same layout.
function bpNext(state is number) returns number
{
    return (state * 48271) % BP_MOD;
}

// Everything the patterns need to know about a face. `edges`: its boundary, any order. `keeps`: edges
// of areas that must stay solid. `struts`: lines and arcs that must stay material.
function bpPlate(edges is array, keeps is array, struts is array, o is map) returns map
{
    const joined = bpLoops(edges);
    if (joined.error != "")
        return { "error" : joined.error };
    const kept = bpLoops(keeps);
    if (kept.error != "")
        return { "error" : "An area to keep solid is not a closed loop." };
    if (size(joined.loops) == 0)
        return { "error" : "The face has no edges." };
    var outer = 0;
    var most = -1;
    for (var i = 0; i < size(joined.loops); i += 1)
    {
        const a = abs(bpArea(joined.loops[i]));
        if (a > most)
        {
            most = a;
            outer = i;
        }
    }
    var field = bpEmptyField();
    var solid = [];
    var holes = [];
    var outline = [];
    var box = [];
    var area = 0;
    for (var i = 0; i < size(joined.loops); i += 1)
    {
        const isOuter = i == outer;
        const raw = joined.loops[i];
        const loop = (bpArea(raw) > 0) == isOuter ? raw : bpFlip(raw);
        const b = bpPocketBox({ "curves" : loop });
        const wide = max(b[2] - b[0], b[3] - b[1]);
        const big = wide > o.bigHole;
        area += bpArea(loop);
        if (isOuter)
        {
            box = b;
            outline = loop;
        }
        else
            holes = append(holes, { "x" : (b[0] + b[2]) / 2, "y" : (b[1] + b[3]) / 2, "r" : wide / 2, "big" : big, "loop" : loop });
        field = bpAddLoop(field, loop, (isOuter || big ? o.margin : o.ring) + o.radius);
        for (var c in bpWeld(loop))
            solid = append(solid, c);
    }
    var extra = struts;
    for (var raw in kept.loops)
    {
        const loop = bpArea(raw) < 0 ? raw : bpFlip(raw);
        field = bpAddLoop(field, loop, o.radius);
        for (var c in bpWeld(loop))
        {
            solid = append(solid, c);
            extra = append(extra, c);
        }
    }
    const mx = (box[0] + box[2]) / 2;
    const my = (box[1] + box[3]) / 2;
    var sx = o.symmetry == "AUTO" || o.symmetry == "X";
    var sy = o.symmetry == "AUTO" || o.symmetry == "Y";
    sx = sx && bpIsMirrored(solid, 0, mx, 2e-3) && bpIsMirrored(extra, 0, mx, 2e-3);
    sy = sy && bpIsMirrored(solid, 1, my, 2e-3) && bpIsMirrored(extra, 1, my, 2e-3);
    var plate = { "error" : "", "field" : field, "solid" : solid, "holes" : holes, "outline" : outline, "box" : box,
        "area" : area, "mx" : mx, "my" : my, "sx" : sx, "sy" : sy };
    var all = struts;
    if (o.connect || o.pattern == "FRAME")
        for (var s in bpHoleStruts(plate, o))
            all = append(all, s);
    // The thinnest a wall between two pockets may be.
    plate.thin = size(all) > 0 ? min(o.rib, o.strut) : o.rib;
    // Widths differ by a hair so struts drawn over each other never share an edge exactly.
    for (var i = 0; i < size(all); i += 1)
        plate.field = bpAddStrut(plate.field, all[i], o.strut / 2 + o.radius + 1e-4 * (1 + i % 17));
    return plate;
}

// Makes each curve start exactly where the one before it ends, so inside and outside are never mixed
// up by rounding.
function bpWeld(loop is array) returns array
{
    var out = loop;
    const n = size(loop);
    for (var i = 0; i < n; i += 1)
    {
        out[(i + 1) % n].x0 = out[i].x1;
        out[(i + 1) % n].y0 = out[i].y1;
    }
    return out;
}

// Struts from hole to hole (each pair with no other hole between them), and for the frame pattern
// also from each hole to the outline when that is close.
function bpHoleStruts(plate is map, o is map) returns array
{
    var nodes = [];
    for (var h in plate.holes)
    {
        var fresh = !h.big;
        for (var q in nodes)
            if (abs(q.x - h.x) + abs(q.y - h.y) < 0.5)
                fresh = false;
        if (fresh)
            nodes = append(nodes, h);
    }
    const n = size(nodes);
    var out = [];
    var ways = []; // directions of the struts at each hole
    for (var q in nodes)
        ways = append(ways, []);
    for (var i = 0; i < n; i += 1)
    {
        const a = nodes[i];
        var nearest = 1e9;
        for (var j = 0; j < n; j += 1)
        {
            const b = nodes[j];
            const d2 = (a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y);
            if (i == j)
                continue;
            nearest = min(nearest, sqrt(d2));
            if (j < i || (o.connectMax > 0 && d2 > o.connectMax * o.connectMax))
                continue;
            var free = true;
            for (var k = 0; k < n && free; k += 1)
                if (k != i && k != j && (nodes[k].x - a.x) * (nodes[k].x - b.x) + (nodes[k].y - a.y) * (nodes[k].y - b.y) < -1e-4 * d2)
                    free = false;
            if (free)
            {
                out = append(out, bpSeg(a.x, a.y, b.x, b.y));
                ways[i] = append(ways[i], [b.x - a.x, b.y - a.y]);
                ways[j] = append(ways[j], [a.x - b.x, a.y - b.y]);
            }
        }
        if (o.pattern != "FRAME")
            continue;
        var best = 1e9;
        var ends = [];
        for (var c in plate.outline)
        {
            const d = bpDist(c, a.x, a.y);
            if (d > best + 1e-3)
                continue;
            if (c.arc && abs(a.x - c.cx) + abs(a.y - c.cy) < 0.01)
            {
                // In the center of a round edge: spread the struts evenly.
                const m = o.strutsPerHole + (plate.sy ? o.strutsPerHole % 2 : 0);
                for (var k = 0; k < m; k += 1)
                {
                    const g = BP_TAU / 4 + k * BP_TAU / m;
                    const t = bpArcT(c, g);
                    if (t >= 0 && t <= 1)
                        ends = append(ends, [c.cx + c.r * bpCos(g), c.cy + c.r * bpSin(g)]);
                }
                best = min(best, d);
                continue;
            }
            const p = bpClosest(c, a.x, a.y);
            if (d < best - 1e-3)
                ends = [p];
            else
                ends = append(ends, p); // a tie: use both, which keeps mirrored plates mirrored
            best = min(best, d);
        }
        if (best < 1.2 * nearest && best > 0.1)
            for (var p in ends)
                if (abs(p[0] - a.x) + abs(p[1] - a.y) > 0.1)
                {
                    out = append(out, bpSeg(a.x, a.y, p[0], p[1]));
                    ways[i] = append(ways[i], [p[0] - a.x, p[1] - a.y]);
                }
    }
    // A hole held from one side only gets a second strut, straight across to the far side.
    const reach = plate.box[2] - plate.box[0] + plate.box[3] - plate.box[1];
    if (o.pattern == "FRAME")
        for (var i = 0; i < n; i += 1)
            if (size(ways[i]) == 1)
            {
                const w = ways[i][0];
                const f = reach / sqrt(w[0] * w[0] + w[1] * w[1]);
                out = append(out, bpSeg(nodes[i].x, nodes[i].y, nodes[i].x - f * w[0], nodes[i].y - f * w[1]));
            }
    return out;
}

function bpClosest(c is map, x is number, y is number) returns array
{
    if (c.arc)
    {
        const t = abs(x - c.cx) + abs(y - c.cy) < 1e-6 ? 0.5 : bpArcT(c, bpAtan2(y - c.cy, x - c.cx));
        if (t >= 0 && t <= 1)
            return bpAt(c, t);
        const d0 = (x - c.x0) * (x - c.x0) + (y - c.y0) * (y - c.y0);
        const d1 = (x - c.x1) * (x - c.x1) + (y - c.y1) * (y - c.y1);
        return d0 < d1 ? [c.x0, c.y0] : [c.x1, c.y1];
    }
    const s = ((x - c.x0) * c.ux + (y - c.y0) * c.uy) / c.len;
    return bpAt(c, s < 0 ? 0 : (s > 1 ? 1 : s));
}

// ---- Patterns: each returns cells. On a mirrored plate only one half (or quarter) is made. ----

function bpPlace(cells is array, plate is map, poly is array, rounds is array, x is number, y is number) returns array
{
    const onX = plate.sx && abs(x - plate.mx) < 1e-5;
    const onY = plate.sy && abs(y - plate.my) < 1e-5;
    if ((plate.sx && !onX && x < plate.mx) || (plate.sy && !onY && y < plate.my))
        return cells;
    return append(cells, { "poly" : poly, "rounds" : rounds, "x" : onX ? plate.mx : x, "y" : onY ? plate.my : y,
                "onX" : onX, "onY" : onY });
}

// How far the n-th layout is shifted, as a part of the pattern's pitch.
function bpPhase(n is number, mirrored is boolean) returns number
{
    const steps = mirrored ? [0, 0.5] : [0, 0.5, 0.25, 0.75];
    return steps[n % size(steps)];
}

// Hexagons, squares, diamonds, even triangles and round holes.
function bpGridCells(plate is map, o is map, layout is number) returns array
{
    const root3 = sqrt(3);
    const s = o.size;
    const hex = o.pattern == "HEXAGON" || o.pattern == "CIRCLE";
    var stepX = s;
    var stepY = s;
    if (hex)
        stepY = s * root3 / 2;
    if (o.pattern == "ISOGRID")
    {
        stepX = 0.75 * s; // half the side of a triangle whose area matches the other patterns
        stepY = 0.75 * s * root3;
    }
    if (o.pattern == "DIAMOND")
    {
        stepX = s / sqrt(2);
        stepY = stepX;
    }
    const px = bpPhase(layout, plate.sx);
    const lockY = plate.sy && (hex || o.pattern == "ISOGRID" || o.pattern == "DIAMOND");
    const py = lockY ? 0 : bpPhase(floor(layout / (plate.sx ? 2 : 4)), plate.sy);
    // The pitch in x repeats every one step (squares, hexagons) or two (triangles, diamonds).
    const wide = (o.pattern == "ISOGRID" || o.pattern == "DIAMOND") ? 2 : 1;
    const x0 = plate.mx + px * stepX * wide;
    const y0 = plate.my + py * stepY;
    const nx = ceil((plate.box[2] - plate.box[0]) / 2 / stepX) + 3;
    const ny = ceil((plate.box[3] - plate.box[1]) / 2 / stepY) + 2;
    var cells = [];
    for (var j = -ny; j <= ny; j += 1)
    {
        const odd = abs(j) % 2 == 1;
        for (var i = -nx; i <= nx; i += 1)
        {
            const flip = (abs(i) % 2 == 1) != odd;
            if (o.pattern == "DIAMOND" && flip)
                continue;
            var x = x0 + i * stepX;
            var y = y0 + j * stepY;
            if (hex && odd)
                x += s / 2;
            if (x < plate.box[0] - 1.5 * s || x > plate.box[2] + 1.5 * s || y < plate.box[1] - 1.5 * s || y > plate.box[3] + 1.5 * s)
                continue;
            var poly = [];
            if (hex)
            {
                const e = s / 2 / root3;
                poly = [[x + s / 2, y - e], [x + s / 2, y + e], [x, y + 2 * e], [x - s / 2, y + e], [x - s / 2, y - e], [x, y - 2 * e]];
            }
            else if (o.pattern == "SQUARE")
                poly = [[x - s / 2, y - s / 2], [x + s / 2, y - s / 2], [x + s / 2, y + s / 2], [x - s / 2, y + s / 2]];
            else if (o.pattern == "DIAMOND")
                poly = [[x + stepX, y], [x, y + stepX], [x - stepX, y], [x, y - stepX]];
            else
            {
                // Rows of triangles between y and y + stepY, pointing up and down in turn. The row
                // below the middle line mirrors the row above it.
                const up = flip == (j < 0);
                poly = up ? [[x - stepX, y], [x + stepX, y], [x, y + stepY]] : [[x + stepX, y + stepY], [x - stepX, y + stepY], [x, y]];
                y = y + stepY / 2;
            }
            cells = bpPlace(cells, plate, poly, [], x, y);
        }
    }
    return cells;
}

// Rings of pockets around a center.
function bpSpokeCells(plate is map, o is map, layout is number) returns array
{
    const c = plate.center;
    var hub = 0;
    for (var h in plate.holes)
        if (abs(h.x - c[0]) + abs(h.y - c[1]) < 0.01)
            hub = max(hub, h.r + (h.big ? o.margin : o.ring) - o.rib / 2);
    var reach = 0;
    for (var e in plate.outline)
        for (var t in [0, 0.25, 0.5, 0.75])
        {
            const p = bpAt(e, t);
            reach = max(reach, sqrt((p[0] - c[0]) * (p[0] - c[0]) + (p[1] - c[1]) * (p[1] - c[1])));
        }
    reach = reach - o.margin + o.rib / 2;
    if (hub <= 0)
        hub = 0.35 * o.size;
    if (reach < hub + o.rib)
        return [];
    const rings = max(1, round((reach - hub) / o.size));
    const w = (reach - hub) / rings;
    var n = o.spokes;
    if (n < 3)
        n = 2 * max(2, round(BP_TAU * (hub + 0.6 * w) / o.size / 2));
    if (plate.sy && n % 2 == 1)
        n += 1;
    const phase = layout % 2 == 0 ? 0 : 0.5;
    const first = BP_TAU / 4 + phase * BP_TAU / n;
    var cells = [];
    for (var k = 0; k < rings; k += 1)
    {
        const r0 = hub + k * w;
        const r1 = r0 + w;
        while (BP_TAU * (r0 + r1) / 2 / n > 1.7 * o.size)
            n = 2 * n;
        const step = BP_TAU / n;
        const far = 1.05 * r1 / bpCos(step / 2);
        for (var i = 0; i < n; i += 1)
        {
            const a0 = first + i * step;
            const am = a0 + step / 2;
            const a1 = a0 + step;
            const poly = [c, [c[0] + far * bpCos(a0), c[1] + far * bpSin(a0)], [c[0] + far * bpCos(a1), c[1] + far * bpSin(a1)]];
            cells = bpPlace(cells, plate, poly, [{ "x" : c[0], "y" : c[1], "r" : r0, "inside" : false },
                        { "x" : c[0], "y" : c[1], "r" : r1, "inside" : true }],
                c[0] + (r0 + r1) / 2 * bpCos(am), c[1] + (r0 + r1) / 2 * bpSin(am));
        }
    }
    return cells;
}

// A point and its mirror images.
function bpImages(plate is map, x is number, y is number) returns array
{
    const flipX = plate.sx && abs(x - plate.mx) > 1e-6;
    const flipY = plate.sy && abs(y - plate.my) > 1e-6;
    var out = [[x, y]];
    if (flipX)
        out = append(out, [2 * plate.mx - x, y]);
    if (flipY)
        out = append(out, [x, 2 * plate.my - y]);
    if (flipX && flipY)
        out = append(out, [2 * plate.mx - x, 2 * plate.my - y]);
    return out;
}

// Is the point in the half or quarter that gets made?
function bpInBase(plate is map, x is number, y is number) returns boolean
{
    return !(plate.sx && x < plate.mx - 1e-6) && !(plate.sy && y < plate.my - 1e-6);
}

function bpGap2(points is array, x is number, y is number) returns number
{
    var g = 1e18;
    for (var q in points)
        g = min(g, (q[0] - x) * (q[0] - x) + (q[1] - y) * (q[1] - y));
    return g;
}

// The region of a box closer to `site` than to any other point. Empty when it is squeezed out.
function bpRegion(points is array, site is array, box is array) returns array
{
    var poly = [[box[0], box[1]], [box[2], box[1]], [box[2], box[3]], [box[0], box[3]]];
    var reach = 1e18;
    for (var q in points)
    {
        const nx = q[0] - site[0];
        const ny = q[1] - site[1];
        const d2 = nx * nx + ny * ny;
        if (d2 < 1e-10 || d2 > reach)
            continue;
        poly = bpClip(poly, (q[0] + site[0]) / 2, (q[1] + site[1]) / 2, nx, ny);
        reach = 0;
        for (var p in poly)
            reach = max(reach, 4.001 * ((p[0] - site[0]) * (p[0] - site[0]) + (p[1] - site[1]) * (p[1] - site[1])));
    }
    return poly;
}

// Organic cells. Every hole that has room sits where `strutsPerHole` ribs meet.
function bpVoronoiCells(plate is map, o is map, layout is number) returns array
{
    const s = o.size;
    const box = [plate.box[0] - 0.4 * s, plate.box[1] - 0.4 * s, plate.box[2] + 0.4 * s, plate.box[3] + 0.4 * s];
    var state = ((o.seed + 977 * layout) * 7919 + 104729) % BP_MOD;
    var seeds = []; // base points: [x, y, movable]
    var all = [];   // with their mirror images
    var taken = []; // [x, y, radius]: only a hole's own seeds may be in here
    for (var h in plate.holes)
    {
        if (o.pattern != "VORONOI" || !bpInBase(plate, h.x, h.y) || h.r + o.ring > 0.45 * s)
            continue;
        const onX = plate.sx && abs(h.x - plate.mx) < 1e-5;
        const onY = plate.sy && abs(h.y - plate.my) < 1e-5;
        const d = max(0.58 * s, 1.6 * (h.r + o.ring));
        var n = o.strutsPerHole;
        if (onX && onY && n % 2 == 1)
            n += 1;
        const centers = bpImages(plate, h.x, h.y);
        var best = [];
        var bestGap = 0.2 * s * s;
        for (var trial = 0; trial < (onX || onY ? 1 : 6); trial += 1)
        {
            state = bpNext(state);
            const a0 = onX ? BP_TAU / 4 : (onY ? 0 : BP_TAU * state / BP_MOD);
            var pts = [];
            var images = [];
            for (var k = 0; k < n; k += 1)
            {
                const x = h.x + d * bpCos(a0 + k * BP_TAU / n);
                const y = h.y + d * bpSin(a0 + k * BP_TAU / n);
                pts = append(pts, [x, y]);
                for (var q in bpImages(plate, x, y))
                    if (bpGap2(images, q[0], q[1]) > 1e-6)
                        images = append(images, q);
            }
            var gap = 1e18;
            for (var i = 0; i < size(images); i += 1)
            {
                const q = images[i];
                gap = min(gap, bpGap2(all, q[0], q[1]));
                for (var j = 0; j < i; j += 1)
                    gap = min(gap, (images[j][0] - q[0]) * (images[j][0] - q[0]) + (images[j][1] - q[1]) * (images[j][1] - q[1]));
                var owners = 0;
                for (var c in centers)
                    if ((c[0] - q[0]) * (c[0] - q[0]) + (c[1] - q[1]) * (c[1] - q[1]) < 1.21 * d * d)
                        owners += 1;
                for (var t in taken)
                    if ((t[0] - q[0]) * (t[0] - q[0]) + (t[1] - q[1]) * (t[1] - q[1]) < t[2] * t[2])
                        owners += 2;
                if (owners != 1)
                    gap = 0;
            }
            for (var c in centers)
                if (bpGap2(all, c[0], c[1]) < 1.21 * d * d)
                    gap = 0;
            if (gap > bestGap)
            {
                bestGap = gap;
                best = images;
            }
        }
        if (size(best) == 0)
            continue;
        for (var c in centers)
            taken = append(taken, [c[0], c[1], 1.1 * d]);
        for (var q in best)
        {
            all = append(all, q);
            if (bpInBase(plate, q[0], q[1]))
                seeds = append(seeds, [q[0], q[1], false]);
        }
    }
    // Fill the rest, each time at the emptiest of a dozen random spots.
    const x0 = plate.sx ? plate.mx : box[0];
    const y0 = plate.sy ? plate.my : box[1];
    const wanted = (box[2] - box[0]) * (box[3] - box[1]) / (s * s);
    for (var i = 0; size(all) < wanted && i < 1000; i += 1)
    {
        var best = [];
        var bestGap = 0;
        for (var trial = 0; trial < 12; trial += 1)
        {
            state = bpNext(state);
            var x = x0 + (box[2] - x0) * state / BP_MOD;
            state = bpNext(state);
            var y = y0 + (box[3] - y0) * state / BP_MOD;
            if (plate.sx && x - plate.mx < 0.3 * s)
                x = plate.mx;
            if (plate.sy && y - plate.my < 0.3 * s)
                y = plate.my;
            const gap = bpFree(taken, x, y) ? bpGap2(all, x, y) : 0;
            if (gap > bestGap)
            {
                bestGap = gap;
                best = [x, y, true];
            }
        }
        if (bestGap < 0.1 * s * s)
            continue;
        seeds = append(seeds, best);
        for (var q in bpImages(plate, best[0], best[1]))
            all = append(all, q);
    }
    // Even the cells out a little.
    for (var pass = 0; pass < o.relax; pass += 1)
    {
        var moved = [];
        var movedAll = [];
        for (var p in seeds)
        {
            var next = p;
            const poly = p[2] ? bpRegion(all, p, box) : [];
            if (size(poly) >= 3)
            {
                const c = bpCentroid(poly);
                var x = (p[0] + c[0]) / 2;
                var y = (p[1] + c[1]) / 2;
                if (plate.sx && (p[0] == plate.mx || x - plate.mx < 0.3 * s))
                    x = p[0];
                if (plate.sy && (p[1] == plate.my || y - plate.my < 0.3 * s))
                    y = p[1];
                if (bpFree(taken, x, y))
                    next = [x, y, true];
            }
            moved = append(moved, next);
            for (var q in bpImages(plate, next[0], next[1]))
                movedAll = append(movedAll, q);
        }
        seeds = moved;
        all = movedAll;
    }
    var cells = [];
    for (var p in seeds)
    {
        const poly = bpRegion(all, p, [box[0] - s, box[1] - s, box[2] + s, box[3] + s]);
        if (size(poly) >= 3)
            cells = bpPlace(cells, plate, poly, [], p[0], p[1]);
    }
    return cells;
}

function bpFree(taken is array, x is number, y is number) returns boolean
{
    for (var t in taken)
        if ((t[0] - x) * (t[0] - x) + (t[1] - y) * (t[1] - y) < t[2] * t[2])
            return false;
    return true;
}

function bpCentroid(p is array) returns array
{
    var a = 0;
    var x = 0;
    var y = 0;
    const o = p[0];
    for (var i = 1; i + 1 < size(p); i += 1)
    {
        const cr = (p[i][0] - o[0]) * (p[i + 1][1] - o[1]) - (p[i][1] - o[1]) * (p[i + 1][0] - o[0]);
        a += cr;
        x += cr * (p[i][0] + p[i + 1][0] - 2 * o[0]);
        y += cr * (p[i][1] + p[i + 1][1] - 2 * o[1]);
    }
    if (a < 1e-9)
        return [o[0], o[1]];
    return [o[0] + x / a / 3, o[1] + y / a / 3];
}

// A mesh node is [x, y, may move left-right, may move up-down].
function bpAddNode(nodes is array, x is number, y is number, gap is number, moveX is boolean, moveY is boolean) returns array
{
    if (bpGap2(nodes, x, y) < gap * gap)
        return nodes;
    return append(nodes, [x, y, moveX, moveY]);
}

// Triangles with their corners on the holes, so struts run from hole to hole and to the border.
function bpTriangleCells(plate is map, o is map, layout is number) returns array
{
    const s = 1.45 * o.size;
    const mx = plate.mx;
    const my = plate.my;
    var nodes = [];
    for (var h in plate.holes)
        if (h.r + o.ring < 0.45 * s && bpInBase(plate, h.x, h.y))
        {
            // Close to a mirror line but not on it: the line itself carries the strut.
            const nearX = plate.sx && h.x - mx > 1e-5 && h.x - mx < 0.25 * s;
            const nearY = plate.sy && h.y - my > 1e-5 && h.y - my < 0.25 * s;
            if (!nearX && !nearY)
                nodes = bpAddNode(nodes, plate.sx && h.x - mx < 1e-5 ? mx : h.x, plate.sy && h.y - my < 1e-5 ? my : h.y, 0.5 * s, false, false);
        }
    // Mirror lines.
    const x0 = plate.sx ? mx : plate.box[0];
    const y0 = plate.sy ? my : plate.box[1];
    const wx = plate.box[2] - x0;
    const wy = plate.box[3] - y0;
    if (plate.sx && plate.sy)
        nodes = bpAddNode(nodes, mx, my, 0.01, false, false);
    if (plate.sx)
    {
        nodes = bpAddNode(nodes, mx, plate.box[3], 0.01, false, false);
        nodes = bpAddNode(nodes, mx, y0, 0.01, false, false);
        const n = max(1, round(wy / s));
        for (var k = 1; k < n; k += 1)
            nodes = bpAddNode(nodes, mx, y0 + wy * k / n, 0.6 * s, false, true);
    }
    if (plate.sy)
    {
        nodes = bpAddNode(nodes, plate.box[2], my, 0.01, false, false);
        nodes = bpAddNode(nodes, x0, my, 0.01, false, false);
        const n = max(1, round(wx / s));
        for (var k = 1; k < n; k += 1)
            nodes = bpAddNode(nodes, x0 + wx * k / n, my, 0.6 * s, true, false);
    }
    // The outline and large cutouts: corners first, then the stretches between them.
    var rims = [plate.outline];
    for (var h in plate.holes)
        if (h.r + o.ring >= 0.45 * s)
            rims = append(rims, h.loop);
    for (var stage in [0, 1])
        for (var rim in rims)
            for (var i = 0; i < size(rim); i += 1)
            {
                const c = rim[i];
                const a = bpRight(rim[(i + size(rim) - 1) % size(rim)], 1);
                const b = bpRight(c, 0);
                const sharp = a[0] * b[0] + a[1] * b[1] < 0.94;
                const n = stage == 0 ? 1 : max(1, round(c.len / s));
                for (var k = 0; k < n; k += 1)
                {
                    if (stage == 0 && !sharp)
                        continue;
                    const p = bpAt(c, k / n);
                    const nearX = plate.sx && p[0] - mx < 0.25 * s;
                    const nearY = plate.sy && p[1] - my < 0.25 * s;
                    if (!nearX && !nearY)
                        nodes = bpAddNode(nodes, p[0], p[1], stage == 0 ? 0.35 * s : 0.6 * s, false, false);
                }
            }
    // The inside: a loose triangular grid.
    var state = ((o.seed + 977 * layout) * 7919 + 104729) % BP_MOD;
    const h = s * sqrt(3) / 2;
    const ny = max(1, round(wy / h));
    const nx = max(1, round(wx / s));
    const shift = 0.5 * (layout % 2);
    for (var j = 0; j <= ny; j += 1)
        for (var i = 0; i <= nx; i += 1)
        {
            state = bpNext(state);
            const x = x0 + wx * (i + shift + (j % 2) / 2 + (state / BP_MOD - 0.5) * 0.15) / nx;
            state = bpNext(state);
            const y = y0 + wy * (j + (state / BP_MOD - 0.5) * 0.15) / ny;
            const nearX = plate.sx && x - mx < 0.45 * s;
            const nearY = plate.sy && y - my < 0.45 * s;
            if (!nearX && !nearY && bpTurns(plate.solid, x, y) == 1)
                nodes = bpAddNode(nodes, x, y, 0.65 * s, true, true);
        }
    // Slide the free nodes toward the middle of their neighbors, which evens the triangles out.
    var mesh = bpMesh(nodes);
    for (var pass = 0; pass < 4; pass += 1)
    {
        var sum = [];
        for (var p in nodes)
            sum = append(sum, [0, 0, 0]);
        for (var t in mesh)
            for (var k in [0, 1, 2])
            {
                const p = nodes[t[(k + 1) % 3]];
                const q = nodes[t[(k + 2) % 3]];
                const g = sum[t[k]];
                sum[t[k]] = [g[0] + p[0] + q[0], g[1] + p[1] + q[1], g[2] + 2];
            }
        for (var i = 0; i < size(nodes); i += 1)
        {
            const p = nodes[i];
            const g = sum[i];
            if (g[2] == 0)
                continue;
            nodes[i] = [p[2] ? (p[0] + 2 * g[0] / g[2]) / 3 : p[0], p[3] ? (p[1] + 2 * g[1] / g[2]) / 3 : p[1], p[2], p[3]];
        }
        mesh = bpMesh(nodes);
    }
    var cells = [];
    for (var poly in bpReachOut(plate, nodes, bpOpenUp(nodes, mesh, 0.72), 0.6 * s))
    {
        const c = bpCentroid(poly);
        cells = bpPlace(cells, plate, poly, [], c[0], c[1]);
    }
    return cells;
}

// Angle at corner i of a polygon, in radians.
function bpAngle(p is array, i is number) returns number
{
    const n = size(p);
    const b = p[i];
    const a = p[(i + n - 1) % n];
    const c = p[(i + 1) % n];
    const ux = c[0] - b[0];
    const uy = c[1] - b[1];
    const vx = a[0] - b[0];
    const vy = a[1] - b[1];
    return bpAtan2(ux * vy - uy * vx, ux * vx + uy * vy);
}

// Struts that meet at a sharp angle run together into a thick lump. This takes out one of each such
// pair, sharpest first, joining the two triangles beside it into one four-sided pocket.
function bpOpenUp(nodes is array, mesh is array, sharp is number) returns array
{
    var polys = [];
    for (var t in mesh)
        polys = append(polys, { "ids" : t, "p" : [nodes[t[0]], nodes[t[1]], nodes[t[2]]], "stuck" : false });
    for (var step = 0; step < size(mesh); step += 1)
    {
        var worst = sharp;
        var at = -1;
        var corner = 0;
        for (var i = 0; i < size(polys); i += 1)
            if (!polys[i].stuck && size(polys[i].ids) == 3)
                for (var k in [0, 1, 2])
                {
                    const a = bpAngle(polys[i].p, k);
                    if (a < worst)
                    {
                        worst = a;
                        at = i;
                        corner = k;
                    }
                }
        if (at < 0)
            break;
        const ids = polys[at].ids;
        // Either of the two struts at the sharp corner can go; keep the result closest to a kite.
        var best = undefined;
        var bestScore = -1;
        for (var k in [corner, (corner + 2) % 3])
        {
            const a = ids[k];
            const b = ids[(k + 1) % 3];
            const apex = ids[(k + 2) % 3];
            for (var j = 0; j < size(polys); j += 1)
            {
                const other = polys[j].ids;
                if (j == at || size(other) != 3)
                    continue;
                var tip = -1;
                for (var m in [0, 1, 2])
                    if (other[m] == b && other[(m + 1) % 3] == a)
                        tip = other[(m + 2) % 3];
                if (tip < 0)
                    continue;
                const quad = [a, tip, b, apex];
                const p = [nodes[a], nodes[tip], nodes[b], nodes[apex]];
                var least = 10;
                var most = 0;
                for (var m in [0, 1, 2, 3])
                {
                    const g = bpAngle(p, m);
                    least = min(least, g);
                    most = max(most, g < 0 ? 10 : g);
                }
                if (most < 2.8 && least > bestScore && least > worst)
                {
                    bestScore = least;
                    best = { "j" : j, "ids" : quad, "p" : p };
                }
            }
        }
        if (best == undefined)
        {
            polys[at].stuck = true;
            continue;
        }
        polys[at] = { "ids" : best.ids, "p" : best.p, "stuck" : true };
        polys[best.j] = { "ids" : [], "p" : [], "stuck" : true };
    }
    var out = [];
    for (var q in polys)
        if (size(q.ids) > 0)
            out = append(out, q);
    return out;
}

// The mesh stops at its outermost corners, but the plate can go on past them (round edges, corners).
// Stretches the outer cells outward, along one line from each outer corner so they never overlap.
function bpReachOut(plate is map, nodes is array, polys is array, far is number) returns array
{
    var inner = {};
    for (var q in polys)
        for (var k = 0; k < size(q.ids); k += 1)
            inner[q.ids[k] * 100000 + q.ids[(k + 1) % size(q.ids)]] = true;
    // Directions from each outer corner to its neighbors on the first and last cell beside it.
    var pull = [];
    for (var p in nodes)
        pull = append(pull, [0, 0]);
    var open = [];
    for (var q in polys)
    {
        const n = size(q.ids);
        var free = [];
        for (var k = 0; k < n; k += 1)
        {
            const a = q.p[k];
            const b = q.p[(k + 1) % n];
            const seam = (plate.sx && a[0] == plate.mx && b[0] == plate.mx) || (plate.sy && a[1] == plate.my && b[1] == plate.my);
            const edge = !seam && inner[q.ids[(k + 1) % n] * 100000 + q.ids[k]] == undefined;
            free = append(free, edge);
            if (!edge)
                continue;
            for (var e in [[k, (k + n - 1) % n], [(k + 1) % n, (k + 2) % n]])
            {
                const from = q.p[e[0]];
                const to = q.p[e[1]];
                const len = sqrt((to[0] - from[0]) * (to[0] - from[0]) + (to[1] - from[1]) * (to[1] - from[1]));
                const old = pull[q.ids[e[0]]];
                pull[q.ids[e[0]]] = [old[0] + (to[0] - from[0]) / len, old[1] + (to[1] - from[1]) / len];
            }
        }
        open = append(open, free);
    }
    var out = [];
    for (var i = 0; i < size(polys); i += 1)
    {
        const q = polys[i];
        var best = q.p;
        for (var reach in [far, far / 2, far / 4, far / 8])
        {
            var p = [];
            for (var k = 0; k < size(q.ids); k += 1)
            {
                const c = q.p[k];
                const before = open[i][(k + size(q.ids) - 1) % size(q.ids)];
                const after = open[i][k];
                if (!before)
                    p = append(p, c);
                if (before || after)
                {
                    var d = pull[q.ids[k]];
                    if (plate.sx && c[0] == plate.mx)
                        d = [0, d[1]];
                    if (plate.sy && c[1] == plate.my)
                        d = [d[0], 0];
                    const len = max(1e-9, sqrt(d[0] * d[0] + d[1] * d[1]));
                    p = append(p, [c[0] - reach * d[0] / len, c[1] - reach * d[1] / len]);
                }
                if (before && !after)
                    p = append(p, c);
            }
            var convex = true;
            for (var k = 0; k < size(p); k += 1)
                if (bpAngle(p, k) < 1e-3)
                    convex = false;
            if (convex)
            {
                best = p;
                break;
            }
        }
        out = append(out, best);
    }
    return out;
}

// Delaunay triangles, as counterclockwise index triples.
function bpMesh(nodes is array) returns array
{
    const n = size(nodes);
    if (n < 3)
        return [];
    var b = [1e18, 1e18, -1e18, -1e18];
    for (var p in nodes)
        b = [min(b[0], p[0]), min(b[1], p[1]), max(b[2], p[0]), max(b[3], p[1])];
    const w = max(1, max(b[2] - b[0], b[3] - b[1]));
    // A tiny nudge settles which way squares are split; the cells use the exact corners.
    var state = 12345;
    var pts = [];
    for (var p in nodes)
    {
        state = bpNext(state);
        const ex = state / BP_MOD * 1e-6;
        state = bpNext(state);
        pts = append(pts, [(p[0] - b[0]) / w + ex, (p[1] - b[1]) / w + state / BP_MOD * 1e-6]);
    }
    pts = append(pts, [-3000, -2000]);
    pts = append(pts, [3001, -2000]);
    pts = append(pts, [0.5, 4000]);
    var tris = [[n, n + 1, n + 2]];
    for (var i = 0; i < n; i += 1)
    {
        const p = pts[i];
        var rim = [];
        var kept = [];
        for (var t in tris)
        {
            const ax = pts[t[0]][0] - p[0];
            const ay = pts[t[0]][1] - p[1];
            const bx = pts[t[1]][0] - p[0];
            const by = pts[t[1]][1] - p[1];
            const cx = pts[t[2]][0] - p[0];
            const cy = pts[t[2]][1] - p[1];
            const det = (ax * ax + ay * ay) * (bx * cy - by * cx) - (bx * bx + by * by) * (ax * cy - ay * cx)
                + (cx * cx + cy * cy) * (ax * by - ay * bx);
            if (det <= 0)
            {
                kept = append(kept, t);
                continue;
            }
            for (var e in [[t[0], t[1]], [t[1], t[2]], [t[2], t[0]]])
            {
                var shared = -1;
                for (var k = 0; k < size(rim); k += 1)
                    if (rim[k][0] == e[1] && rim[k][1] == e[0])
                        shared = k;
                if (shared < 0)
                    rim = append(rim, e);
                else
                    rim[shared] = [-1, -1];
            }
        }
        for (var e in rim)
            if (e[0] >= 0)
                kept = append(kept, [e[0], e[1], i]);
        tris = kept;
    }
    var out = [];
    for (var t in tris)
        if (t[0] < n && t[1] < n && t[2] < n)
        {
            const p = nodes[t[0]];
            const q = nodes[t[1]];
            const r = nodes[t[2]];
            if ((q[0] - p[0]) * (r[1] - p[1]) - (q[1] - p[1]) * (r[0] - p[0]) > 1e-6)
                out = append(out, t);
        }
    return out;
}

// ---- Putting it together ----

function bpCells(plate is map, o is map, layout is number) returns array
{
    if (o.pattern == "VORONOI")
        return bpVoronoiCells(plate, o, layout);
    if (o.pattern == "TRIANGLE")
        return bpTriangleCells(plate, o, layout);
    if (o.pattern == "SPOKES")
        return bpSpokeCells(plate, o, layout);
    if (o.pattern == "FRAME")
    {
        const b = plate.box;
        const e = o.rib + o.radius + 1;
        return bpPlace([], plate, [[b[0] - e, b[1] - e], [b[2] + e, b[1] - e], [b[2] + e, b[3] + e], [b[0] - e, b[3] + e]],
            [], plate.mx, plate.my);
    }
    return bpGridCells(plate, o, layout);
}

// Round holes: the largest circle at the cell's center that keeps every clearance.
function bpCirclePocket(cell is map, plate is map, o is map) returns map
{
    var r = o.size / 2 - o.rib / 2;
    if (bpTurns(plate.solid, cell.x, cell.y) != 1)
        return { "pockets" : [], "failed" : 0 };
    for (var w in plate.field.walls)
        r = min(r, bpDist(w.c, cell.x, cell.y) - w.d + o.radius);
    if (r < o.radius || r < 0.5 || BP_TAU / 2 * r * r < o.minArea)
        return { "pockets" : [], "failed" : 0 };
    return { "pockets" : [{ "curves" : [bpArc(cell.x, cell.y, r, 0, BP_TAU)], "area" : BP_TAU / 2 * r * r }], "failed" : 0 };
}

// Where the spokes meet: the picked point, else the largest hole near the middle, else the middle.
function bpCenter(plate is map, o is map) returns array
{
    if (o.center != undefined)
        return o.center;
    var best = [plate.mx, plate.my];
    var bestR = 0;
    const near = 0.25 * min(plate.box[2] - plate.box[0], plate.box[3] - plate.box[1]);
    for (var h in plate.holes)
        if (abs(h.x - plate.mx) + abs(h.y - plate.my) < near && h.r > bestR + 1e-3)
        {
            bestR = h.r;
            best = [h.x, h.y];
        }
    return best;
}

// All the pockets for a face. Tries `layouts` arrangements and keeps the lightest plate.
function bpPockets(face is map, o is map) returns map
{
    var plate = face;
    if (o.pattern == "SPOKES")
    {
        plate.center = bpCenter(plate, o);
        plate.sx = plate.sx && abs(plate.center[0] - plate.mx) < 1e-3;
        plate.sy = plate.sy && abs(plate.center[1] - plate.my) < 1e-3;
        plate.center = [plate.sx ? plate.mx : plate.center[0], plate.sy ? plate.my : plate.center[1]];
    }
    var best = { "error" : "", "pockets" : [], "removed" : -1, "failed" : 0, "layout" : 0, "mirrorX" : plate.sx, "mirrorY" : plate.sy };
    for (var layout = 0; layout < max(1, o.layouts); layout += 1)
    {
        const cells = bpCells(plate, o, layout);
        if (size(cells) > 900)
            return { "error" : "That would make over 900 pockets. Use a larger pocket size.", "pockets" : [], "removed" : 0, "failed" : 0,
                    "layout" : 0, "mirrorX" : false, "mirrorY" : false };
        var pockets = [];
        var removed = 0;
        var failed = 0;
        for (var cell in cells)
        {
            const made = o.pattern == "CIRCLE" ? bpCirclePocket(cell, plate, o) : bpCellPockets(cell, plate, o);
            const flipX = plate.sx && !cell.onX;
            const flipY = plate.sy && !cell.onY;
            const copies = (flipX ? 2 : 1) * (flipY ? 2 : 1);
            failed += made.failed * copies;
            for (var p in made.pockets)
            {
                pockets = append(pockets, p);
                if (flipX)
                    pockets = append(pockets, bpMirrorPocket(p, plate.mx, plate.my, true, false));
                if (flipY)
                    pockets = append(pockets, bpMirrorPocket(p, plate.mx, plate.my, false, true));
                if (flipX && flipY)
                    pockets = append(pockets, bpMirrorPocket(p, plate.mx, plate.my, true, true));
                removed += p.area * copies;
            }
        }
        if (removed > best.removed)
            best = { "error" : "", "pockets" : pockets, "removed" : removed, "failed" : failed, "layout" : layout,
                    "mirrorX" : plate.sx, "mirrorY" : plate.sy };
    }
    return best;
}
// ==== END OF BLUEPOCKET CORE ====
