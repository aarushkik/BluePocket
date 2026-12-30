FeatureScript 3149;
import(path : "onshape/std/common.fs", version : "3149.0");

// BluePocket: lightening pockets for plates, in one feature.
// Pick a flat face, pick a pattern, done. Holes, slots and edges are kept clear automatically.
// Source, tests and help: https://github.com/aarushkik/BluePocket (MIT license)
//
// Pocketing makes a part weaker. This feature checks shapes and distances, not strength.

export enum PocketPattern
{
    annotation { "Name" : "Hexagons" } HEXAGON,
    annotation { "Name" : "Triangles (hole to hole)" } TRIANGLE,
    annotation { "Name" : "Isogrid (even triangles)" } ISOGRID,
    annotation { "Name" : "Voronoi (organic)" } VORONOI,
    annotation { "Name" : "Squares" } SQUARE,
    annotation { "Name" : "Diamonds" } DIAMOND,
    annotation { "Name" : "Spokes" } SPOKES,
    annotation { "Name" : "Round holes" } CIRCLE,
    annotation { "Name" : "Frame (struts only)" } FRAME
}

export enum StrutSize
{
    annotation { "Name" : "Light (3 mm)" } LIGHT,
    annotation { "Name" : "Standard (5 mm)" } STANDARD,
    annotation { "Name" : "Heavy (8 mm)" } HEAVY,
    annotation { "Name" : "Custom" } CUSTOM
}

export enum PocketDepth
{
    annotation { "Name" : "Through the plate" } THROUGH,
    annotation { "Name" : "Through the whole part" } ALL,
    annotation { "Name" : "Set depth" } BLIND
}

export enum PocketSymmetry
{
    annotation { "Name" : "Automatic" } AUTO,
    annotation { "Name" : "Left-right only" } X,
    annotation { "Name" : "Up-down only" } Y,
    annotation { "Name" : "Off" } NONE
}

annotation { "Feature Type Name" : "BluePocket",
        "Feature Type Description" : "Cuts lightening pockets into flat plates: hexagons, triangles, isogrid, Voronoi, squares, diamonds, spokes, round holes or struts only. Keeps clear of every hole and edge." }
export const bluePocket = defineFeature(function(context is Context, id is Id, definition is map)
    precondition
    {
        annotation { "Name" : "Faces to pocket", "Filter" : EntityType.FACE && GeometryType.PLANE && BodyType.SOLID, "MaxNumberOfPicks" : 25 }
        definition.faces is Query;
        annotation { "Name" : "Pattern", "Default" : PocketPattern.HEXAGON, "UIHint" : UIHint.SHOW_LABEL }
        definition.pattern is PocketPattern;
        annotation { "Name" : "Pocket size", "Description" : "About how far apart the pockets are. Bigger means fewer, larger pockets." }
        isLength(definition.size, { (millimeter) : [4, 32, 1000], (inch) : 1.25 } as LengthBoundSpec);
        annotation { "Name" : "Struts", "Default" : StrutSize.STANDARD, "UIHint" : UIHint.SHOW_LABEL, "Description" : "Sets the strut width and matching borders and corners." }
        definition.strutSize is StrutSize;
        if (definition.strutSize == StrutSize.CUSTOM)
        {
            annotation { "Name" : "Strut width" }
            isLength(definition.rib, { (millimeter) : [0.5, 5, 100], (inch) : 0.2 } as LengthBoundSpec);
            annotation { "Name" : "Border width" }
            isLength(definition.margin, { (millimeter) : [0.2, 6, 200], (inch) : 0.25 } as LengthBoundSpec);
            annotation { "Name" : "Different ring around holes", "Default" : false, "Description" : "Off: as wide as the struts." }
            definition.ownRing is boolean;
            if (definition.ownRing)
            {
                annotation { "Name" : "Ring width" }
                isLength(definition.ring, { (millimeter) : [0.2, 5, 100], (inch) : 0.2 } as LengthBoundSpec);
            }
            annotation { "Name" : "Corner radius", "Description" : "At least the radius of your end mill." }
            isLength(definition.radius, { (millimeter) : [0, 3, 50], (inch) : 0.125 } as LengthBoundSpec);
        }
        annotation { "Name" : "Depth", "Default" : PocketDepth.THROUGH, "UIHint" : UIHint.SHOW_LABEL }
        definition.depthType is PocketDepth;
        if (definition.depthType == PocketDepth.BLIND)
        {
            annotation { "Name" : "Pocket depth" }
            isLength(definition.depth, { (millimeter) : [0.05, 3, 1000], (inch) : 0.125 } as LengthBoundSpec);
        }

        annotation { "Group Name" : "More struts", "Collapsed By Default" : true }
        {
            if (definition.pattern != PocketPattern.CIRCLE)
            {
                annotation { "Name" : "Struts per hole", "Description" : "For holes that end up inside a pocket, and for Voronoi." }
                isInteger(definition.strutsPerHole, { (unitless) : [2, 3, 8] } as IntegerBoundSpec);
            }
            if (definition.pattern != PocketPattern.FRAME)
            {
                annotation { "Name" : "Connect holes", "Default" : false, "Description" : "Adds straight struts from hole to hole." }
                definition.connect is boolean;
            }
            if (definition.pattern == PocketPattern.FRAME || definition.connect)
            {
                annotation { "Name" : "Longest strut", "Description" : "Holes farther apart than this are not connected. 0 means no limit." }
                isLength(definition.connectMax, { (millimeter) : [0, 0, 5000], (inch) : 0 } as LengthBoundSpec);
            }
            annotation { "Name" : "My struts (sketch lines)", "Description" : "Sketch lines or arcs to turn into struts.", "Filter" : EntityType.EDGE && ConstructionObject.NO }
            definition.drawn is Query;
            annotation { "Name" : "Set their width", "Default" : false }
            definition.ownWidth is boolean;
            if (definition.ownWidth)
            {
                annotation { "Name" : "Their width" }
                isLength(definition.strut, { (millimeter) : [0.5, 5, 200], (inch) : 0.2 } as LengthBoundSpec);
            }
            annotation { "Name" : "Keep solid (sketch areas)", "Description" : "Sketch areas where nothing is cut.", "Filter" : EntityType.FACE && GeometryType.PLANE }
            definition.keep is Query;
        }

        annotation { "Group Name" : "Layout", "Collapsed By Default" : true }
        {
            annotation { "Name" : "Layouts to try", "Description" : "Tries this many arrangements and keeps the lightest." }
            isInteger(definition.layouts, { (unitless) : [1, 1, 12] } as IntegerBoundSpec);
            if (definition.pattern == PocketPattern.CIRCLE)
            {
                annotation { "Name" : "Fit holes to edges", "Default" : true, "Description" : "Holes along edges become smooth rounded shapes that follow them. Off keeps every hole a circle." }
                definition.fitted is boolean;
            }
            if (definition.pattern == PocketPattern.VORONOI || definition.pattern == PocketPattern.TRIANGLE)
            {
                annotation { "Name" : "Variation", "Description" : "Each number gives a different arrangement." }
                isInteger(definition.seed, { (unitless) : [1, 7, 9999] } as IntegerBoundSpec);
            }
            if (definition.pattern == PocketPattern.VORONOI)
            {
                annotation { "Name" : "Smoothing" }
                isInteger(definition.relax, { (unitless) : [0, 1, 4] } as IntegerBoundSpec);
            }
            if (definition.pattern == PocketPattern.SPOKES)
            {
                annotation { "Name" : "Number of spokes", "Description" : "0 picks a number that fits the pocket size." }
                isInteger(definition.spokes, { (unitless) : [0, 0, 60] } as IntegerBoundSpec);
                annotation { "Name" : "Center (point or circle)", "Filter" : EntityType.VERTEX || (EntityType.EDGE && GeometryType.CIRCLE), "MaxNumberOfPicks" : 1 }
                definition.center is Query;
            }
            annotation { "Name" : "Symmetry", "Default" : PocketSymmetry.AUTO, "UIHint" : UIHint.SHOW_LABEL }
            definition.symmetry is PocketSymmetry;
            annotation { "Name" : "Follow longest edge", "Default" : true }
            definition.align is boolean;
            annotation { "Name" : "Rotate pattern" }
            isAngle(definition.angle, { (degree) : [-180, 0, 180] } as AngleBoundSpec);
        }

        annotation { "Group Name" : "Limits", "Collapsed By Default" : true }
        {
            annotation { "Name" : "Smallest pocket (mm^2)" }
            isReal(definition.minArea, { (unitless) : [0.5, 60, 100000] } as RealBoundSpec);
            annotation { "Name" : "Large cutout size", "Description" : "Holes wider than this get the full border width instead of the hole ring." }
            isLength(definition.bigHole, { (millimeter) : [1, 40, 5000], (inch) : 1.5 } as LengthBoundSpec);
        }
    }
    {
        const faces = evaluateQuery(context, definition.faces);
        if (size(faces) == 0)
            throw regenError("Pick a flat face to pocket.", ["faces"]);
        const o = bpOptions(definition);

        // Work everything out before cutting anything, so one face's pockets can't upset another's.
        var jobs = [];
        for (var i = 0; i < size(faces); i += 1)
            jobs = append(jobs, bpPlanFace(context, faces[i], definition, o));

        const allSolids = qBodyType(qEverything(EntityType.BODY), BodyType.SOLID);
        const solidCount = size(evaluateQuery(context, allSolids));
        var volumeBefore = 0 * meter^3;
        const parts = evaluateQuery(context, qOwnerBody(qUnion(faces)));
        for (var p in parts)
            volumeBefore += evVolume(context, { "entities" : p });

        var tools = [];
        var sketches = [];
        var pocketCount = 0;
        var skipped = 0;
        var raised = 0;
        for (var i = 0; i < size(jobs); i += 1)
        {
            const job = jobs[i];
            var regions = [];
            for (var k = 0; k < size(job.pockets); k += 1)
            {
                // One sketch per pocket: in a shared sketch Onshape can merge the regions.
                const sketchId = id + ("face" ~ i ~ "pocket" ~ k);
                regions = append(regions, bpDraw(context, sketchId, job.plane, job.pockets[k]));
                sketches = append(sketches, qCreatedBy(sketchId, EntityType.BODY));
            }
            pocketCount += size(job.pockets);
            skipped += job.failed;
            raised = max(raised, job.raised);
            if (size(regions) == 0)
                continue;
            const toolId = id + ("tool" ~ i);
            opExtrude(context, toolId, {
                        "entities" : qUnion(regions), "direction" : -job.plane.normal,
                        "endBound" : BoundingType.BLIND, "endDepth" : job.depth
                    });
            const made = qCreatedBy(toolId, EntityType.BODY);
            if (size(evaluateQuery(context, made)) != size(regions))
                throw regenError("Onshape could not extrude every pocket. Try a slightly different pocket size.", ["size"]);
            tools = append(tools, { "tools" : made, "part" : job.part });
        }
        if (pocketCount == 0)
            throw regenError("No pockets fit on this face. Try lighter struts, or a smaller Smallest pocket under Limits.", ["size", "strutSize"]);
        for (var i = 0; i < size(tools); i += 1)
            opBoolean(context, id + ("cut" ~ i), { "tools" : tools[i].tools, "targets" : tools[i].part,
                        "operationType" : BooleanOperationType.SUBTRACTION });
        opDeleteBodies(context, id + "cleanup", { "entities" : qUnion(sketches) });

        var volumeAfter = 0 * meter^3;
        if (size(evaluateQuery(context, allSolids)) != solidCount)
            throw regenError("The pockets would cut the part into pieces. Use a set depth or a wider border.", ["depthType"]);
        for (var p in parts)
            volumeAfter += evVolume(context, { "entities" : p });
        var message = pocketCount ~ (pocketCount == 1 ? " pocket, " : " pockets, ") ~
            roundToPrecision(100 * (1 - volumeAfter / volumeBefore), 1) ~ "% lighter.";
        if (skipped > 0)
            message = message ~ " " ~ skipped ~ " left solid because no clean pocket fit there.";
        if (raised > 0)
            message = message ~ " Pocket size raised to " ~ roundToPrecision(raised, 1) ~ " mm, because smaller pockets don't fit between these struts.";
        reportFeatureInfo(context, id, message);
    });

function bpOptions(definition is map) returns map
{
    // strut, border, ring, corner radius
    var widths = [5, 6, 5, 3];
    if (definition.strutSize == StrutSize.LIGHT)
        widths = [3, 5, 3, 2];
    if (definition.strutSize == StrutSize.HEAVY)
        widths = [8, 9, 8, 4];
    if (definition.strutSize == StrutSize.CUSTOM)
        widths = [definition.rib / millimeter, definition.margin / millimeter, (definition.ownRing ? definition.ring : definition.rib) / millimeter, definition.radius / millimeter];
    const patterns = { PocketPattern.HEXAGON : "HEXAGON", PocketPattern.TRIANGLE : "TRIANGLE", PocketPattern.ISOGRID : "ISOGRID",
            PocketPattern.VORONOI : "VORONOI", PocketPattern.SQUARE : "SQUARE", PocketPattern.DIAMOND : "DIAMOND",
            PocketPattern.SPOKES : "SPOKES", PocketPattern.CIRCLE : "CIRCLE", PocketPattern.FRAME : "FRAME" };
    const symmetries = { PocketSymmetry.AUTO : "AUTO", PocketSymmetry.X : "X", PocketSymmetry.Y : "Y", PocketSymmetry.NONE : "NONE" };
    return { "pattern" : patterns[definition.pattern], "size" : definition.size / millimeter,
            "rib" : widths[0], "margin" : widths[1], "ring" : widths[2], "radius" : widths[3],
            "strut" : definition.ownWidth ? definition.strut / millimeter : widths[0],
            "strutsPerHole" : definition.pattern == PocketPattern.CIRCLE ? 3 : definition.strutsPerHole,
            "connect" : definition.pattern != PocketPattern.FRAME && definition.connect,
            "connectMax" : (definition.pattern == PocketPattern.FRAME || definition.connect) ? definition.connectMax / millimeter : 0,
            "symmetry" : symmetries[definition.symmetry], "layouts" : definition.layouts,
            "seed" : (definition.pattern == PocketPattern.VORONOI || definition.pattern == PocketPattern.TRIANGLE) ? definition.seed : 7,
            "fitted" : definition.pattern == PocketPattern.CIRCLE && definition.fitted,
            "relax" : definition.pattern == PocketPattern.VORONOI ? definition.relax : 0,
            "spokes" : definition.pattern == PocketPattern.SPOKES ? definition.spokes : 0,
            "minArea" : definition.minArea, "bigHole" : definition.bigHole / millimeter };
}

// Reads one face and works out its pockets.
function bpPlanFace(context is Context, face is Query, definition is map, options is map) returns map
{
    var o = options;
    const part = evaluateQuery(context, qOwnerBody(face))[0];
    var fp = evPlane(context, { "face" : face });
    const edges = evaluateQuery(context, qAdjacent(face, AdjacencyType.EDGE, EntityType.EDGE));
    if (definition.align)
    {
        var longest = 1 * millimeter;
        var axis = fp.x;
        for (var e in edges)
        {
            const curve = evCurveDefinition(context, { "edge" : e });
            if (!(curve is Line))
                continue;
            const length = evLength(context, { "entities" : e });
            if (length > longest + 1e-5 * millimeter)
            {
                longest = length;
                axis = curve.direction;
            }
        }
        // The same way round whichever direction the edge happens to run.
        if (dot(axis, fp.x) < -1e-9 || (abs(dot(axis, fp.x)) < 1e-9 && dot(axis, cross(fp.normal, fp.x)) < 0))
            axis = -axis;
        fp = plane(fp.origin, fp.normal, axis);
    }
    fp = plane(fp.origin, fp.normal, fp.x * cos(definition.angle) + cross(fp.normal, fp.x) * sin(definition.angle));

    var outline = [];
    for (var e in edges)
        outline = concatenateArrays([outline, bpReadEdge(context, e, fp)]);
    var struts = [];
    for (var e in evaluateQuery(context, definition.drawn))
        struts = concatenateArrays([struts, bpReadEdge(context, e, fp)]);
    var keeps = [];
    for (var f in evaluateQuery(context, definition.keep))
        for (var e in evaluateQuery(context, qAdjacent(f, AdjacencyType.EDGE, EntityType.EDGE)))
            keeps = concatenateArrays([keeps, bpReadEdge(context, e, fp)]);
    o.center = undefined;
    if (definition.pattern == PocketPattern.SPOKES)
        for (var c in evaluateQuery(context, definition.center))
        {
            const curve = try silent(evCurveDefinition(context, { "edge" : c }));
            const at = curve is Circle ? curve.coordSystem.origin : evVertexPoint(context, { "vertex" : c });
            const p = worldToPlane(fp, at) / millimeter;
            o.center = [p[0], p[1]];
        }
    const plate = bpPlate(outline, keeps, struts, o);
    if (plate.error != "")
        throw regenError(plate.error, ["faces"]);
    const result = bpPockets(plate, o);
    if (result.error != "")
        throw regenError(result.error, ["size"]);
    return { "part" : part, "plane" : fp, "pockets" : result.pockets, "failed" : result.failed,
            "raised" : result.size > 1.01 * o.size ? result.size : 0, "depth" : bpDepthOf(context, face, part, fp, definition) };
}

// How deep to cut.
function bpDepthOf(context is Context, face is Query, part is Query, fp is Plane, definition is map) returns ValueWithUnits
{
    if (definition.depthType == PocketDepth.BLIND)
        return definition.depth;
    const bounds = evBox3d(context, { "topology" : part, "cSys" : coordSystem(fp), "tight" : true });
    var depth = -bounds.minCorner[2] + 0.1 * millimeter;
    if (definition.depthType == PocketDepth.ALL)
        return depth;
    // The nearest sizeable face looking the other way: the back of the plate, or the inside of a tube.
    const area = evArea(context, { "entities" : face });
    for (var f in evaluateQuery(context, qGeometry(qOwnedByBody(part, EntityType.FACE), GeometryType.PLANE)))
    {
        const other = evPlane(context, { "face" : f });
        if (dot(other.normal, fp.normal) > -0.999999)
            continue;
        const gap = dot(fp.origin - other.origin, fp.normal);
        if (gap > 0.01 * millimeter && gap < depth && evArea(context, { "entities" : f }) > 0.25 * area)
            depth = gap;
    }
    return depth;
}

// An edge as lines and arcs in the face's plane, in millimeters.
function bpReadEdge(context is Context, edge is Query, fp is Plane) returns array
{
    const curve = evCurveDefinition(context, { "edge" : edge });
    var pieces = 12; // splines, ellipses and so on: many short arcs
    if (curve is Line)
        pieces = 1;
    else if (curve is Circle)
    {
        if (abs(dot(curve.coordSystem.zAxis, fp.normal)) > 0.999999)
        {
            const c = worldToPlane(fp, curve.coordSystem.origin) / millimeter;
            const r = curve.radius / millimeter;
            const length = evLength(context, { "entities" : edge }) / millimeter;
            if (abs(length - BP_TAU * r) < 1e-5 * r)
                return [bpArc(c[0], c[1], r, 0, BP_TAU)];
            pieces = length > 3 * r ? 2 : 1;
        }
    }
    var spots = [];
    for (var k = 0; k <= 2 * pieces; k += 1)
        spots = append(spots, k / (2 * pieces));
    var points = [];
    for (var line in evEdgeTangentLines(context, { "edge" : edge, "parameters" : spots }))
        points = append(points, worldToPlane(fp, line.origin) / millimeter);
    var out = [];
    for (var k = 0; k < pieces; k += 1)
    {
        const a = points[2 * k];
        const m = points[2 * k + 1];
        const b = points[2 * k + 2];
        const piece = bpArc3(a[0], a[1], m[0], m[1], b[0], b[1]);
        if (piece.len > 1e-4)
            out = append(out, piece);
    }
    return out;
}

// Draws one pocket and returns its region, after checking Onshape sees the same shape.
function bpDraw(context is Context, id is Id, fp is Plane, pocket is map) returns Query
{
    var sketch = newSketchOnPlane(context, id, { "sketchPlane" : fp });
    const curves = pocket.curves;
    const n = size(curves);
    for (var i = 0; i < n; i += 1)
    {
        const c = curves[i];
        // Start each curve exactly where the last one ended.
        const from = curves[(i + n - 1) % n];
        const start = vector(from.x1, from.y1) * millimeter;
        const end = vector(c.x1, c.y1) * millimeter;
        if (n == 1)
            skCircle(sketch, "circle", { "center" : vector(c.cx, c.cy) * millimeter, "radius" : c.r * millimeter });
        else if (c.arc)
        {
            const m = bpAt(c, 0.5);
            skArc(sketch, "arc" ~ i, { "start" : start, "mid" : vector(m[0], m[1]) * millimeter, "end" : end });
        }
        else
            skLineSegment(sketch, "line" ~ i, { "start" : start, "end" : end });
    }
    skSolve(sketch);
    const regions = evaluateQuery(context, qSketchRegion(id));
    if (size(regions) != 1 || abs(evArea(context, { "entities" : regions[0] }) / millimeter^2 - pocket.area) > 0.01 + 1e-4 * pocket.area)
        throw regenError("Onshape drew a pocket differently than planned, so nothing was cut. Try a slightly different pocket size.", ["size"]);
    return regions[0];
}

function bpCos(a is number) returns number
{
    return cos(a * radian);
}

function bpSin(a is number) returns number
{
    return sin(a * radian);
}

function bpAtan2(y is number, x is number) returns number
{
    if (x == 0 && y == 0)
        return 0;
    return atan2(y, x) / radian;
}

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
        if (c.arc && abs(c.sw) > BP_TAU - 1e-9)
        {
            if ((x - c.cx) * (x - c.cx) + (y - c.cy) * (y - c.cy) < c.r * c.r)
                sum += c.sw > 0 ? 1 : -1;
            continue;
        }
        const side = (c.x1 - c.x0) * (y - c.y0) - (c.y1 - c.y0) * (x - c.x0);
        // The chord crosses the ray going right from the point...
        if (c.y0 <= y && c.y1 > y && side > 0)
            sum += 1;
        if (c.y0 > y && c.y1 <= y && side <= 0)
            sum -= 1;
        // ...or the point is between an arc and its chord.
        if (c.arc && (x - c.cx) * (x - c.cx) + (y - c.cy) * (y - c.cy) < c.r * c.r)
        {
            if (c.sw > 0 && side <= 0)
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
    // A strut is a loop of two: there and back.
    const both = n == 2 && loop[0].arc == loop[1].arc && (!loop[0].arc || (loop[0].cx == loop[1].cx && loop[0].cy == loop[1].cy && loop[0].r == loop[1].r && loop[0].sw * loop[1].sw < 0));
    for (var i = 0; i < n; i += 1)
    {
        const c = loop[i];
        const b = bpBox(c);
        walls = append(walls, { "c" : c, "d" : d, "both" : both, "bounds" : [b[0] - d, b[1] - d, b[2] + d, b[3] + d] });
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
            curves = append(curves, { "c" : off, "bounds" : bpBox(off) });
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
            curves = append(curves, { "c" : arc, "bounds" : bpBox(arc) });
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
        if (x > w.bounds[0] && x < w.bounds[2] && y > w.bounds[1] && y < w.bounds[3] && bpDist(w.c, x, y) < w.d - BP_EPS)
            return false;
    return true;
}

// The pieces of one shrunken cell that keep every clearance. `edges`: its straight sides,
// `rounds`: circles it must stay inside (counterclockwise) or outside (clockwise).
// Returns closed loops: counterclockwise = a pocket core, clockwise = something left standing
// inside one. Where several clearances cross at almost one point, the ends may miss each other by a
// few thousandths of a millimeter: `loose` (1 = exact) is how much further to reach for the next one.
function bpTrace(edges is array, rounds is array, field is map, solid is array, loose is number) returns map
{
    const join = BP_JOIN * loose;
    var curves = [];
    for (var e in edges)
        curves = append(curves, { "c" : e, "bounds" : bpBox(e), "kind" : 0 });
    for (var c in rounds)
        curves = append(curves, { "c" : c, "bounds" : bpBox(c), "kind" : 1 });
    for (var f in field.curves)
        curves = append(curves, { "c" : f.c, "bounds" : f.bounds, "kind" : 2 });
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
            if (bpApart(curves[i].bounds, curves[j].bounds, 1e-4))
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
            if ((ts[k] - from) * c.len < BP_SHORT * loose)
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
    var long = []; // where to start: on specks last, as they may lead nowhere
    var specks = [];
    for (var j = 0; j < size(pieces); j += 1)
    {
        used = append(used, false);
        if ((pieces[j].t1 - pieces[j].t0) * curves[pieces[j].i].c.len < 3 * join)
            specks = append(specks, j);
        else
            long = append(long, j);
    }
    for (var j in specks)
        long = append(long, j);
    var loops = [];
    for (var s in long)
    {
        if (used[s])
            continue;
        var walked = 0;
        var chain = [];
        var cur = s;
        var closed = false;
        while (!closed)
        {
            used[cur] = true;
            chain = append(chain, pieces[cur]);
            const p = pieces[cur];
            walked += (p.t1 - p.t0) * curves[p.i].c.len;
            var best = -1;
            var bestTurn = -100;
            for (var j = 0; j < size(pieces); j += 1)
            {
                if (used[j] && j != s)
                    continue;
                const q = pieces[j];
                if (abs(q.x0 - p.x1) + abs(q.y0 - p.y1) > join)
                    continue;
                if (j == s && walked < 3 * join)
                    continue; // a speck is not a loop
                var turn = bpAtan2(p.r1[0] * q.r0[1] - p.r1[1] * q.r0[0], p.r1[0] * q.r0[0] + p.r1[1] * q.r0[1]);
                if (turn > 3.1415)
                    turn = -turn;
                if (turn > bestTurn)
                {
                    bestTurn = turn;
                    best = j;
                }
            }
            if (best < 0 && walked < 3 * join)
                break; // a speck beside the outline
            if (best < 0)
                return { "ok" : false, "loops" : [] };
            if (best == s)
                closed = true;
            else
                cur = best;
        }
        if (!closed)
            continue;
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

// The struts plus the mirror image of each one that has none yet.
function bpMirrorStruts(struts is array, axis is number, mid is number) returns array
{
    var out = struts;
    for (var s in struts)
    {
        const m = axis == 0 ? bpSeg(2 * mid - s.x0, s.y0, 2 * mid - s.x1, s.y1) : bpSeg(s.x0, 2 * mid - s.y0, s.x1, 2 * mid - s.y1);
        var found = false;
        for (var t in struts)
            if (abs(t.x0 + t.x1 - m.x0 - m.x1) + abs(t.y0 + t.y1 - m.y0 - m.y1) < 0.05 && abs(t.ux * m.uy - t.uy * m.ux) < 0.01)
                found = true;
        if (!found)
            out = append(out, m);
    }
    return out;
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
        if (c.len > 0.005 || (c.arc && abs(c.sw) > 0.1 && r > 5e-3))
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
        if (r > 5e-3 && turn > 3.3 && turn < BP_TAU - 0.025)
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
    // An arc around a sharp corner of the clearance itself shrinks to a point, and so do specks.
    var points = [];
    for (var i = 0; i < n; i += 1)
    {
        const b = body[i];
        const gap = abs(b.x1 - b.x0) + abs(b.y1 - b.y0);
        points = append(points, gap < 3e-3 && (parts[i].len < 0.02 || (b.arc && parts[i].len < 7 * r + 0.01 && parts[i].sw < 0 && parts[i].r < r + 3e-3)));
    }
    for (var i = 0; i < n; i += 1)
    {
        if (!points[i] || corner[i] != undefined)
            continue;
        // The next edge that stays starts where this one did.
        for (var k = 1; k < n; k += 1)
        {
            const j = (i + k) % n;
            body[j].x0 = body[i].x0;
            body[j].y0 = body[i].y0;
            if (!points[j] || corner[j] != undefined)
                break;
        }
    }
    var out = [];
    for (var i = 0; i < n; i += 1)
    {
        const b = body[i];
        const g = body[(i + 1) % n];
        const point = points[i];
        if (point && corner[i] == undefined)
            continue;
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
    var bounds = [-1e9, -1e9, 1e9, 1e9];
    if (size(cell.poly) > 0)
    {
        const p = bpInset(cell.poly, h);
        if (size(p) < 3)
            return none;
        bounds = [1e9, 1e9, -1e9, -1e9];
        for (var i = 0; i < size(p); i += 1)
        {
            const q = p[(i + 1) % size(p)];
            edges = append(edges, bpSeg(p[i][0], p[i][1], q[0], q[1]));
            bounds = [min(bounds[0], p[i][0]), min(bounds[1], p[i][1]), max(bounds[2], p[i][0]), max(bounds[3], p[i][1])];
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
            bounds = [max(bounds[0], c.x - r), max(bounds[1], c.y - r), min(bounds[2], c.x + r), min(bounds[3], c.y + r)];
    }
    if (bpApart(bounds, plate.bounds, 0))
        return none;
    // Only what is near this cell matters.
    var field = bpEmptyField();
    var walls = [];
    for (var w in plate.field.walls)
        if (!bpApart(w.bounds, bounds, 1e-3))
            walls = append(walls, w);
    var near = [];
    for (var c in plate.field.curves)
        if (!bpApart(c.bounds, bounds, 1e-3))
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
            var traced = { "ok" : false, "loops" : [] };
            for (var loose in [1, 4, 12, 30])
                if (!traced.ok)
                    traced = bpTrace(edges, rounds, field, plate.solid, loose);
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
                if (max(b[2] - b[0], b[3] - b[1]) < 0.02)
                    continue; // two clearance lines that only just touch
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
                    reach = 2 * (bounds[2] - bounds[0] + bounds[3] - bounds[1]);
                for (var ang in bpStrutAngles(edges, px, py, count, start, midX || midY || size(rounds) > 0))
                    added = append(added, bpSeg(x, y, x + fx * reach * bpCos(ang), y + fy * reach * bpSin(ang)));
                strutted = append(strutted, [x, y]);
            }
            if (size(added) == 0)
                added = bpNecks(loops, o.radius, plate.thin);
            if (size(added) == 0)
                done = true;
            if (cell.onX)
                added = bpMirrorStruts(added, 0, cell.x);
            if (cell.onY)
                added = bpMirrorStruts(added, 1, cell.y);
            for (var i = 0; i < size(added); i += 1)
                field = bpAddStrut(field, added[i], o.rib / 2 + o.radius + 1e-4 * (1 + (i + 5 * pass) % 13));
        }
        if (!done)
            return { "pockets" : [], "failed" : 1 };
    }
    var pockets = [];
    var failed = 0;
    var closeCall = false;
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
        else if ((cell.onX || cell.onY) && g.area > 0.99 * o.minArea - 0.05)
            closeCall = true;
    }
    if (closeCall)
    {
        // A pocket just under the smallest size may have a mirror twin just over it: leave out both.
        var clear = [];
        for (var p in pockets)
            if (p.area > 1.01 * o.minArea + 0.05)
                clear = append(clear, p);
        pockets = clear;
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
        for (var t in [0, 0.31, 0.5, 0.77, 1])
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
    // The same clearances for the rounder corners of holes that are fitted to the border.
    var soft = bpEmptyField();
    const softer = max(o.radius, (max(o.size, bpLeastSize(o)) - o.rib) / 7);
    var solid = [];
    var holes = [];
    var outline = [];
    var bounds = [];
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
            bounds = b;
            outline = loop;
        }
        else
            holes = append(holes, { "x" : (b[0] + b[2]) / 2, "y" : (b[1] + b[3]) / 2, "r" : wide / 2, "big" : big, "loop" : loop });
        field = bpAddLoop(field, loop, (isOuter || big ? o.margin : o.ring) + o.radius);
        soft = bpAddLoop(soft, loop, (isOuter || big ? o.margin : o.ring) + softer);
        for (var c in bpWeld(loop))
            solid = append(solid, c);
    }
    var extra = struts;
    var solids = [];
    for (var raw in kept.loops)
    {
        const loop = bpArea(raw) < 0 ? raw : bpFlip(raw);
        solids = append(solids, loop);
        field = bpAddLoop(field, loop, o.radius);
        soft = bpAddLoop(soft, loop, softer);
        for (var c in bpWeld(loop))
        {
            solid = append(solid, c);
            extra = append(extra, c);
        }
    }
    const mx = (bounds[0] + bounds[2]) / 2;
    const my = (bounds[1] + bounds[3]) / 2;
    var sx = o.symmetry == "AUTO" || o.symmetry == "X";
    var sy = o.symmetry == "AUTO" || o.symmetry == "Y";
    sx = sx && bpIsMirrored(solid, 0, mx, 2e-3) && bpIsMirrored(extra, 0, mx, 2e-3);
    sy = sy && bpIsMirrored(solid, 1, my, 2e-3) && bpIsMirrored(extra, 1, my, 2e-3);
    var plate = { "error" : "", "field" : field, "soft" : soft, "softer" : softer, "solid" : solid, "holes" : holes, "outline" : outline, "bounds" : bounds,
        "area" : area, "mx" : mx, "my" : my, "sx" : sx, "sy" : sy, "keeps" : solids };
    var all = struts;
    if (o.connect || o.pattern == "FRAME")
        for (var s in bpHoleStruts(plate, o))
            all = append(all, s);
    plate.struts = all;
    // The thinnest a wall between two pockets may be.
    plate.thin = size(all) > 0 ? min(o.rib, o.strut) : o.rib;
    // Widths differ by a hair so struts drawn over each other never share an edge exactly.
    for (var i = 0; i < size(all); i += 1)
    {
        plate.field = bpAddStrut(plate.field, all[i], o.strut / 2 + o.radius + 1e-4 * (1 + i % 17));
        plate.soft = bpAddStrut(plate.soft, all[i], o.strut / 2 + softer + 1e-4 * (1 + i % 17));
    }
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
    var pairs = [];
    var lengths = [];
    var spacing = []; // distance to the nearest other hole
    var ways = []; // directions of the struts at each hole
    var along = [];
    for (var i = 0; i < n; i += 1)
    {
        const a = nodes[i];
        ways = append(ways, []);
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
            if (free && bpHugsEdge(plate, o, a, b))
                along = append(along, [i, j]); // the border itself joins these two
            else if (free)
            {
                pairs = append(pairs, { "i" : i, "j" : j, "c" : bpSeg(a.x, a.y, b.x, b.y) });
                lengths = append(lengths, sqrt(d2));
            }
        }
        spacing = append(spacing, nearest);
    }
    for (var e in along)
    {
        ways[e[0]] = append(ways[e[0]], [nodes[e[1]].x - nodes[e[0]].x, nodes[e[1]].y - nodes[e[0]].y]);
        ways[e[1]] = append(ways[e[1]], [nodes[e[0]].x - nodes[e[1]].x, nodes[e[0]].y - nodes[e[1]].y]);
    }
    // Shortest first, leaving out struts that run close beside one already there: a bundle of them
    // would only make a solid slab. A strut and its mirror images stand or fall together.
    var out = [];
    const gap = o.strut + 2 * o.radius + 0.2 * o.size;
    var done = {};
    var last = -1;
    for (var len in bpSort(lengths))
    {
        if (len == last)
            continue;
        last = len;
        for (var k = 0; k < size(pairs); k += 1)
        {
            if (done[k] != undefined || lengths[k] != len)
                continue;
            const mids = bpImages(plate, (pairs[k].c.x0 + pairs[k].c.x1) / 2, (pairs[k].c.y0 + pairs[k].c.y1) / 2);
            var group = [];
            var alone = true;
            for (var m = 0; m < size(pairs); m += 1)
            {
                if (done[m] != undefined || abs(lengths[m] - len) > 0.01)
                    continue;
                const c = pairs[m].c;
                const turned = abs(abs(c.ux) - abs(pairs[k].c.ux)) + abs(abs(c.uy) - abs(pairs[k].c.uy));
                if (turned > 1e-3 || bpGap2(mids, (c.x0 + c.x1) / 2, (c.y0 + c.y1) / 2) > 1e-4)
                    continue;
                done[m] = true;
                group = append(group, pairs[m]);
                for (var q in out)
                    if (bpBeside(c, q, gap))
                        alone = false;
            }
            if (!alone)
                continue;
            for (var p in group)
            {
                out = append(out, p.c);
                ways[p.i] = append(ways[p.i], [p.c.x1 - p.c.x0, p.c.y1 - p.c.y0]);
                ways[p.j] = append(ways[p.j], [p.c.x0 - p.c.x1, p.c.y0 - p.c.y1]);
            }
        }
    }
    for (var i = 0; i < n && o.pattern == "FRAME"; i += 1)
    {
        const a = nodes[i];
        const nearest = spacing[i];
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
    const reach = plate.bounds[2] - plate.bounds[0] + plate.bounds[3] - plate.bounds[1];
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

// Does a strut from hole to hole run along the border, with no room for a pocket in between?
function bpHugsEdge(plate is map, o is map, a is map, b is map) returns boolean
{
    const near = o.margin + o.strut / 2 + 2 * max(o.radius, sqrt(2 * o.minArea / BP_TAU));
    for (var t in [0, 0.25, 0.5, 0.75, 1])
    {
        var gap = 1e9;
        for (var c in plate.outline)
            gap = min(gap, bpDist(c, a.x + t * (b.x - a.x), a.y + t * (b.y - a.y)));
        if (gap > near)
            return false;
    }
    return true;
}

// Do two struts run in nearly the same direction, side by side, less than `gap` apart?
function bpBeside(a is map, b is map, gap is number) returns boolean
{
    if (abs(a.ux * b.uy - a.uy * b.ux) > 0.35)
        return false;
    for (var k in [[a, b], [b, a]])
    {
        const m = bpAt(k[0], 0.5);
        const e = k[1];
        const t = (m[0] - e.x0) * e.ux + (m[1] - e.y0) * e.uy;
        if (t > 0 && t < e.len && abs((m[1] - e.y0) * e.ux - (m[0] - e.x0) * e.uy) < gap)
            return true;
    }
    return false;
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
                "onX" : onX, "onY" : onY, "site" : [x, y], "sector" : [] });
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
    const nx = ceil((plate.bounds[2] - plate.bounds[0]) / 2 / stepX) + 3;
    const ny = ceil((plate.bounds[3] - plate.bounds[1]) / 2 / stepY) + 2;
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
            if (x < plate.bounds[0] - 1.5 * s || x > plate.bounds[2] + 1.5 * s || y < plate.bounds[1] - 1.5 * s || y > plate.bounds[3] + 1.5 * s)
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
                // Rows of triangles between y and y + stepY, pointing up and down in turn, side against side.
                const up = !flip;
                poly = up ? [[x - stepX, y], [x + stepX, y], [x, y + stepY]] : [[x + stepX, y + stepY], [x - stepX, y + stepY], [x, y]];
                y = y + stepY / 2;
            }
            const before = size(cells);
            cells = bpPlace(cells, plate, poly, [], x, y);
            if (size(cells) > before)
                cells[before].site = bpCentroid(poly);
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
        hub = o.rib / 2;
    if (reach < hub + o.rib)
        return [];
    const rings = max(1, round((reach - hub) / o.size));
    const w = (reach - hub) / rings;
    var n = o.spokes;
    if (n < 3)
        n = 2 * max(2, round(BP_TAU * (hub + 0.75 * w) / o.size / 2));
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
        for (var i = 0; i < n; i += 1)
            cells = bpPlaceSector(cells, plate, first + i * BP_TAU / n, BP_TAU / n, r0, r1);
    }
    return cells;
}

// The part of a ring between radius r0 and r1, from angle a0 over `step`.
function bpPlaceSector(cells is array, plate is map, a0 is number, step is number, r0 is number, r1 is number) returns array
{
    const c = plate.center;
    const far = 1.05 * r1 / bpCos(step / 2);
    const am = a0 + step / 2;
    const a1 = a0 + step;
    const poly = [c, [c[0] + far * bpCos(a0), c[1] + far * bpSin(a0)], [c[0] + far * bpCos(a1), c[1] + far * bpSin(a1)]];
    const before = size(cells);
    var out = bpPlace(cells, plate, poly, [{ "x" : c[0], "y" : c[1], "r" : r0, "inside" : false },
                { "x" : c[0], "y" : c[1], "r" : r1, "inside" : true }],
        c[0] + (r0 + r1) / 2 * bpCos(am), c[1] + (r0 + r1) / 2 * bpSin(am));
    if (size(out) > before)
        out[before].sector = [a0, step, r0, r1];
    return out;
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

// The region of a rectangle closer to `site` than to any other point. Empty when it is squeezed out.
function bpRegion(points is array, site is array, bounds is array) returns array
{
    var poly = [[bounds[0], bounds[1]], [bounds[2], bounds[1]], [bounds[2], bounds[3]], [bounds[0], bounds[3]]];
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
    const bounds = [plate.bounds[0] - 0.4 * s, plate.bounds[1] - 0.4 * s, plate.bounds[2] + 0.4 * s, plate.bounds[3] + 0.4 * s];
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
    const x0 = plate.sx ? plate.mx : bounds[0];
    const y0 = plate.sy ? plate.my : bounds[1];
    const wanted = (bounds[2] - bounds[0]) * (bounds[3] - bounds[1]) / (s * s);
    for (var i = 0; size(all) < wanted && i < 1000; i += 1)
    {
        var best = [];
        var bestGap = 0;
        for (var trial = 0; trial < 12; trial += 1)
        {
            state = bpNext(state);
            var x = x0 + (bounds[2] - x0) * state / BP_MOD;
            state = bpNext(state);
            var y = y0 + (bounds[3] - y0) * state / BP_MOD;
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
            const poly = p[2] ? bpRegion(all, p, bounds) : [];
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
        const poly = bpTidy(bpRegion(all, p, [bounds[0] - s, bounds[1] - s, bounds[2] + s, bounds[3] + s]));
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

// ---------------------------------------------------------------------------------------------
// Triangles: every pocket has three sides, straight or following a round edge, and rounded corners.

// Where two lines [nx, ny, distance from the origin] cross.
function bpMeet(a is array, b is array) returns array
{
    const cr = a[0] * b[1] - a[1] * b[0];
    if (abs(cr) < 1e-9)
        return [1e9, 1e9];
    return [(a[2] * b[1] - b[2] * a[1]) / cr, (a[0] * b[2] - b[0] * a[2]) / cr];
}

// The points of nearby edges a triangle has to stay clear of, as [x, y, how far].
function bpSpots(walls is array, sides is array, o is map) returns array
{
    var out = [];
    var last = undefined;
    for (var w in walls)
    {
        const c = w.c;
        const far = max(w.d - o.radius, 2e-3);
        // A strut is listed once in each direction.
        const again = w.both && last != undefined && last.x0 == c.x1 && last.y0 == c.y1 && last.x1 == c.x0 && last.y1 == c.y0;
        last = again ? undefined : c;
        if (again)
            continue;
        if (!c.arc)
        {
            var t0 = 0;
            var t1 = c.len;
            for (var s in sides)
            {
                const room = s[2] + far - s[0] * c.x0 - s[1] * c.y0;
                const v = s[0] * c.ux + s[1] * c.uy;
                if (abs(v) < 1e-9)
                    t1 = room > 1e-4 ? t1 : -1;
                else if (v > 0)
                    t1 = min(t1, room / v);
                else
                    t0 = max(t0, room / v);
            }
            if (t1 < t0)
                continue;
            out = append(out, [c.x0 + t0 * c.ux, c.y0 + t0 * c.uy, far]);
            if (t1 - t0 > 1e-3)
                out = append(out, [c.x0 + t1 * c.ux, c.y0 + t1 * c.uy, far]);
            continue;
        }
        if (c.sw > 0 && !w.both)
            continue; // the material is inside this arc: only the corners can come too close
        if (c.sw < -3 && !w.both)
        {
            out = append(out, [c.cx, c.cy, c.r + far]);
            continue;
        }
        const n = max(1, ceil(abs(c.sw) / (2 * sqrt(0.1 / max(c.r, 0.1)))));
        for (var i = 0; i <= n; i += 1)
        {
            const p = bpAt(c, i / n);
            var close = true;
            for (var s in sides)
                close = close && s[0] * p[0] + s[1] * p[1] < s[2] + far + 0.06;
            if (close)
                out = append(out, [p[0], p[1], far + 0.05]);
        }
    }
    return out;
}

// Turns one side of a triangle as little as needed to clear some points, keeping the most area.
// The new side stays inside the old one.
function bpTurnSide(line is array, before is array, after is array, spots is array, fixed is boolean) returns array
{
    const a = bpMeet(before, line);
    const b = bpMeet(line, after);
    const top = bpMeet(after, before);
    var best = line;
    var most = 0;
    var from = 0;
    for (var pass in (fixed ? [0] : [0, 1, 2]))
    {
        const step = [0.12, 0.04, 0.0133][pass];
        const mid = from;
        for (var i = (fixed ? 0 : (pass == 0 ? -8 : -2)); i <= (fixed ? 0 : (pass == 0 ? 8 : 2)); i += 1)
        {
            const g = mid + i * step;
            const nx = line[0] * bpCos(g) - line[1] * bpSin(g);
            const ny = line[0] * bpSin(g) + line[1] * bpCos(g);
            var off = min(nx * a[0] + ny * a[1], nx * b[0] + ny * b[1]);
            for (var s in spots)
                off = min(off, nx * s[0] + ny * s[1] - s[2]);
            const h = off - nx * top[0] - ny * top[1];
            const u = nx * (a[0] - top[0]) + ny * (a[1] - top[1]);
            const v = nx * (b[0] - top[0]) + ny * (b[1] - top[1]);
            if (h > 0 && u > 0 && v > 0 && h * h / (u * v) > most)
            {
                most = h * h / (u * v);
                best = [nx, ny, off];
                from = g;
            }
        }
    }
    return most > 0 ? best : [line[0], line[1], -1e9];
}

// A rounded triangle from its three lines. hold[0-2]: points each side clears, hold[3-5]: points
// each corner clears by being rounder, hold[6-8]: a round spot at the corner that the pocket curves
// around. fold: the corner on the mirror line, or -1.
function bpShape(lines is array, hold is array, o is map, fold is number, mirror is array) returns map
{
    const bad = { "ok" : false, "area" : 0 };
    var s = lines;
    for (var k = 0; k < 3; k += 1)
    {
        if (size(hold[k]) == 0)
            continue;
        if (fold >= 0 && k == (fold + 2) % 3)
        {
            const q = s[fold];
            s[k] = [q[0] * mirror[0], q[1] * mirror[1], q[2] + (mirror[0] - 1) * q[0] * mirror[2] + (mirror[1] - 1) * q[1] * mirror[3]];
        }
        else
            s[k] = bpTurnSide(s[k], s[(k + 2) % 3], s[(k + 1) % 3], hold[k], fold >= 0 && k == (fold + 1) % 3);
    }
    if (fold == 1 || fold == 2)
    {
        // The second of the two mirrored sides came first above.
        const q = s[fold];
        const k = (fold + 2) % 3;
        s[k] = [q[0] * mirror[0], q[1] * mirror[1], q[2] + (mirror[0] - 1) * q[0] * mirror[2] + (mirror[1] - 1) * q[1] * mirror[3]];
    }
    var tips = [];
    var area = 0;
    for (var k = 0; k < 3; k += 1)
    {
        const a = s[(k + 2) % 3];
        const b = s[k];
        const cr = a[0] * b[1] - a[1] * b[0];
        const dt = a[0] * b[0] + a[1] * b[1];
        if (cr < 1e-3)
            return bad;
        const v = bpMeet(a, b);
        const m = [(a[0] + b[0]) / (1 + dt), (a[1] + b[1]) / (1 + dt)];
        const f = 2 / (1 + dt) - 1;
        var r = o.radius > 5e-3 ? 1.0001 * o.radius : 0;
        for (var q in hold[3 + k])
        {
            const ux = v[0] - q[0];
            const uy = v[1] - q[1];
            const g = ux * m[0] + uy * m[1] + q[2];
            const e = g * g - f * (ux * ux + uy * uy - q[2] * q[2]);
            if (e > 0)
                r = max(r, (g + sqrt(e)) / f);
        }
        const half = cr / (1 + dt); // tangent of half the turn
        var tip = { "x" : v[0] - r * m[0], "y" : v[1] - r * m[1], "r" : r, "v" : v, "before" : r * half, "after" : r * half, "notch" : undefined };
        if (size(hold[6 + k]) > 1 || (size(hold[6 + k]) == 1 && size(hold[3 + k]) > 0))
            return bad;
        if (size(hold[6 + k]) == 1)
        {
            // How far along both sides the round spot reaches.
            const q = hold[6 + k][0];
            const ux = v[0] - q[0];
            const uy = v[1] - q[1];
            const e = ux * ux + uy * uy - q[2] * q[2];
            if (e >= 0)
                return bad;
            const g0 = ux * a[1] - uy * a[0]; // back along the side before
            const g1 = uy * b[0] - ux * b[1]; // on along the side after
            const t0 = sqrt(g0 * g0 - e) - g0;
            const t1 = sqrt(g1 * g1 - e) - g1;
            const chord = sqrt(t0 * t0 + t1 * t1 + 2 * t0 * t1 * dt);
            const g = min(1, chord / 2 / q[2]);
            const lens = bpAtan2(g, sqrt(1 - g * g));
            tip.notch = q;
            tip.before = t0 + 1.2 * r;
            tip.after = t1 + 1.2 * r;
            area -= t0 * t1 * cr / 2 + q[2] * q[2] * (lens - g * sqrt(1 - g * g)) + 0.5 * r * r;
        }
        else
            area -= r * r * (half - bpAtan2(cr, dt) / 2);
        tips = append(tips, tip);
    }
    var twice = 0;
    var around = 0;
    for (var k = 0; k < 3; k += 1)
    {
        const a = tips[k];
        const b = tips[(k + 1) % 3];
        around += (b.v[1] - a.v[1]) * s[k][0] - (b.v[0] - a.v[0]) * s[k][1];
        // Along the side, from the end of one corner to the start of the next.
        if ((b.v[1] - a.v[1]) * s[k][0] - (b.v[0] - a.v[0]) * s[k][1] < a.after + b.before + 0.01)
            return bad;
        twice += a.v[0] * b.v[1] - a.v[1] * b.v[0];
    }
    // A corner that curves round a spot must leave room for the tool on the other side of the pocket.
    for (var k = 0; k < 3; k += 1)
    {
        const q = tips[k].notch;
        if (q == undefined)
            continue;
        const far = s[(k + 1) % 3];
        if (far[2] - far[0] * q[0] - far[1] * q[1] < q[2] + 2 * o.radius + 0.01)
            return bad;
        const g = tips[(k + 1) % 3].notch;
        if (g != undefined && (g[0] - q[0]) * (g[0] - q[0]) + (g[1] - q[1]) * (g[1] - q[1]) < (g[2] + q[2] + 2 * o.radius) * (g[2] + q[2] + 2 * o.radius))
            return bad;
    }
    // Rounder than this it stops looking like a triangle.
    const most = max(1.6 * o.radius, 0.4 * twice / around);
    for (var t in tips)
        if (t.r > most && t.r > 1.001 * o.radius)
            return bad;
    return { "ok" : true, "sides" : s, "tips" : tips, "area" : area + twice / 2 };
}

// How far a rounded triangle is from a point; negative inside.
function bpShapeGap(shape is map, x is number, y is number) returns number
{
    var far = -1e9;
    for (var t in shape.tips)
        if (t.notch != undefined && abs(t.notch[0] - x) + abs(t.notch[1] - y) < 1e-6)
            return 1e9;
    for (var k = 0; k < 3; k += 1)
    {
        const a = shape.sides[(k + 2) % 3];
        const b = shape.sides[k];
        const t = shape.tips[k];
        const dx = x - t.x;
        const dy = y - t.y;
        if (a[0] * dy - a[1] * dx > 0 && dx * b[1] - dy * b[0] > 0)
            return sqrt(dx * dx + dy * dy) - t.r;
        far = max(far, b[0] * x + b[1] * y - b[2]);
    }
    return far;
}

// The pocket for a triangular cell: the largest rounded triangle that clears everything.
function bpTrianglePocket(cell is map, plate is map, o is map) returns map
{
    const none = { "pockets" : [], "failed" : 0 };
    const p = cell.poly;
    var lines = [];
    for (var k = 0; k < 3; k += 1)
    {
        const a = p[k];
        const b = p[(k + 1) % 3];
        const len = sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1]));
        if (len < 1e-6)
            return none;
        const nx = (b[1] - a[1]) / len;
        const ny = (a[0] - b[0]) / len;
        lines = append(lines, [nx, ny, nx * a[0] + ny * a[1] - o.rib / 2]);
    }
    const c = bpCentroid(p);
    if (bpTurns(plate.solid, c[0], c[1]) != 1 || !bpShape(lines, [[], [], [], [], [], [], [], [], []], o, -1, []).ok)
        return none;
    var e = max(o.margin, o.rib);
    // A round edge reaches out beyond its side.
    for (var k = 0; k < 3; k += 1)
        if (cell.arcs[k] != undefined && cell.arcs[k].sw > 0)
        {
            const b = p[(k + 1) % 3];
            const half2 = ((b[0] - p[k][0]) * (b[0] - p[k][0]) + (b[1] - p[k][1]) * (b[1] - p[k][1])) / 4;
            e += cell.arcs[k].r - sqrt(max(0, cell.arcs[k].r * cell.arcs[k].r - half2));
        }
    const around = [min(p[0][0], min(p[1][0], p[2][0])) - e, min(p[0][1], min(p[1][1], p[2][1])) - e,
            max(p[0][0], max(p[1][0], p[2][0])) + e, max(p[0][1], max(p[1][1], p[2][1])) + e];
    var walls = [];
    for (var w in plate.field.walls)
        if (!bpApart(w.bounds, around, 0))
            walls = append(walls, w);
    // A cell across a mirror line keeps its two halves the same.
    var fold = -1;
    var mirror = [];
    if (cell.onX || cell.onY)
    {
        if (cell.onX && cell.onY)
            return none;
        for (var k = 0; k < 3; k += 1)
            if (abs(p[k][cell.onX ? 0 : 1] - (cell.onX ? plate.mx : plate.my)) < 1e-6)
                fold = k;
        if (fold < 0)
            return none;
        mirror = cell.onX ? [-1, 1, plate.mx, plate.my] : [1, -1, plate.mx, plate.my];
    }
    var best = none;
    var most = 0;
    // First with a side bent along a round edge, then with straight sides only.
    for (var bend in [0, 1, 2, 3])
    {
        const edge = bend < 3 ? cell.arcs[bend] : undefined;
        if ((bend < 3 && edge == undefined) || (bend == 3 && most > 0))
            continue;
        var others = [];
        for (var w in walls)
            if (edge == undefined || !w.c.arc || abs(w.c.cx - edge.cx) + abs(w.c.cy - edge.cy) + abs(w.c.r - edge.r) > 1e-6)
                others = append(others, w);
        const spots = bpSpots(others, lines, o);
        var hold = [[], [], [], [], [], [], [], [], []];
        var shape = bpShape(lines, hold, o, fold, mirror);
        for (var step = 0; step < 14 && shape.ok; step += 1)
        {
            var worst = 1e-4;
            var spot = undefined;
            for (var q in spots)
            {
                const close = q[2] - bpShapeGap(shape, q[0], q[1]);
                if (close > worst)
                {
                    worst = close;
                    spot = q;
                }
            }
            if (spot == undefined)
                break;
            var next = { "ok" : false, "area" : 0 };
            var held = hold;
            for (var k = 0; k < 9; k += 1)
            {
                var trial = hold;
                trial[k] = append(trial[k], spot);
                if (fold >= 0)
                {
                    // The same on the other side of the mirror line.
                    const twin = [spot[0] * mirror[0] + (1 - mirror[0]) * mirror[2], spot[1] * mirror[1] + (1 - mirror[1]) * mirror[3], spot[2]];
                    const m = k < 3 ? (2 * fold + 5 - k) % 3 : (k < 6 ? 3 : 6) + (2 * fold + 9 - k) % 3;
                    if (m != k || abs(twin[0] - spot[0]) + abs(twin[1] - spot[1]) > 1e-6)
                        trial[m] = append(trial[m], twin);
                }
                const made = bpShape(lines, trial, o, fold, mirror);
                if (made.ok && made.area > next.area && spot[2] - bpShapeGap(made, spot[0], spot[1]) < 1e-4)
                {
                    next = made;
                    held = trial;
                }
            }
            shape = next;
            hold = held;
        }
        if (!shape.ok)
            continue;
        const curves = bpShapeCurves(shape, bend, edge, o);
        if (size(curves) == 0 || (edge != undefined && bpReach(curves, lines, bend) > 1e-3))
            continue;
        const area = bpArea(curves);
        if (area >= o.minArea && area > most && bpIsClear(plate, walls, curves, o))
        {
            most = area;
            best = { "pockets" : [{ "curves" : curves, "area" : area }], "failed" : 0 };
        }
    }
    return best;
}

// How far curves reach across the lines of a triangle, other than line `skip`.
function bpReach(curves is array, lines is array, skip is number) returns number
{
    var most = -1e9;
    for (var k in [0, 1, 2])
    {
        if (k == skip)
            continue;
        const s = lines[k];
        for (var c in curves)
        {
            most = max(most, s[0] * c.x0 + s[1] * c.y0 - s[2]);
            if (c.arc && c.sw > 0)
            {
                const t = bpArcT(c, bpAtan2(s[1], s[0]));
                if (t > 0 && t < 1)
                    most = max(most, s[0] * c.cx + s[1] * c.cy + c.r - s[2]);
            }
        }
    }
    return most;
}

// The pocket of a triangular cell. Where the ring of a hole reaches into it, the pocket curves around
// that ring if this saves much more than a plain rounded triangle.
function bpTriangleMake(cell is map, plate is map, o is map) returns map
{
    const plain = bpTrianglePocket(cell, plate, o);
    const p = cell.poly;
    const e = o.rib / 2;
    var around = 0;
    for (var k in [0, 1, 2])
        around += sqrt((p[(k + 1) % 3][0] - p[k][0]) * (p[(k + 1) % 3][0] - p[k][0]) + (p[(k + 1) % 3][1] - p[k][1]) * (p[(k + 1) % 3][1] - p[k][1]));
    // The pocket between three struts, with nothing else in the way.
    const area = bpPolyArea(p);
    const inner = 2 * area / around;
    if (inner < e)
        return plain;
    var open = area * (inner - e) * (inner - e) / (inner * inner) - o.radius * o.radius * (around * around / 4 / area - BP_TAU / 2);
    for (var k in [0, 1, 2])
    {
        const c = cell.arcs[k];
        if (c == undefined)
            continue;
        // The slice between a side and the round edge along it.
        const r = c.sw > 0 ? c.r - c.far : c.r + c.far;
        const u = p[k];
        const v = p[(k + 1) % 3];
        const turn = bpAtan2(abs((u[0] - c.cx) * (v[1] - c.cy) - (u[1] - c.cy) * (v[0] - c.cx)), (u[0] - c.cx) * (v[0] - c.cx) + (u[1] - c.cy) * (v[1] - c.cy));
        open += (c.sw > 0 ? 0.5 : -0.5) * r * r * (turn - bpSin(turn));
    }
    if (open <= 0)
        return plain;
    const have = size(plain.pockets) > 0 ? plain.pockets[0].area : 0;
    if (have > 0.96 * open)
        return plain;
    var whole = cell;
    // A side along the round edge of the plate: let that edge itself be the limit.
    var poly = [];
    for (var k in [0, 1, 2])
    {
        poly = append(poly, p[k]);
        const c = cell.arcs[k];
        const b = p[(k + 1) % 3];
        if (c == undefined || c.sw < 0 || size(cell.arcs) != 3)
            continue;
        // Where the tangents of the strut along it meet.
        const n0 = [p[k][0] - c.cx, p[k][1] - c.cy];
        const n1 = [b[0] - c.cx, b[1] - c.cy];
        if (n0[0] * n1[0] + n0[1] * n1[1] < -0.2 * c.r * c.r || n0[0] * n1[1] - n0[1] * n1[0] < 1e-6)
            continue;
        poly = append(poly, bpMeet([n0[0], n0[1], n0[0] * p[k][0] + n0[1] * p[k][1]], [n1[0], n1[1], n1[0] * b[0] + n1[1] * b[1]]));
    }
    whole.poly = poly;
    const bent = bpCellPockets(whole, plate, o);
    var cut = 0;
    for (var b in bent.pockets)
        cut += b.area;
    // It stays a triangle, with three straight sides apart from curves around holes and round edges,
    // unless that would leave a lot solid.
    if (cut < 2 * have)
        for (var b in bent.pockets)
            if (bpSides(b.curves, 0.25 * sqrt(b.area)) > 3)
                return plain;
    if (bent.failed > 0 || cut < max((cell.filler == true ? 0.1 : 0.45) * open, 1.04 * have))
        return plain;
    return bent;
}

// How many different straight lines the longer edges of a pocket lie on.
function bpSides(curves is array, least is number) returns number
{
    var lines = [];
    for (var c in curves)
    {
        if (c.arc || c.len < least)
            continue;
        const d = c.uy * c.x0 - c.ux * c.y0;
        var known = false;
        for (var l in lines)
            known = known || (abs(l[0] - c.ux) + abs(l[1] - c.uy) < 0.02 && abs(l[2] - d) < 0.1);
        if (!known)
            lines = append(lines, [c.ux, c.uy, d]);
    }
    return size(lines);
}

// The outline of a rounded triangle. Side `bend`, if any, follows the round edge `edge`.
// Its edges are lines [nx, ny, distance] or circles { cx, cy, r, inside }, joined by rounded corners.
function bpShapeCurves(shape is map, bend is number, edge, o is map) returns array
{
    var edges = [];
    var joins = []; // the corner before each edge: [radius, a point it is near]
    for (var k = 0; k < 3; k += 1)
    {
        const t = shape.tips[k];
        if (t.notch != undefined)
        {
            edges = append(edges, { "cx" : t.notch[0], "cy" : t.notch[1], "r" : t.notch[2], "inside" : false });
            joins = append(joins, [t.r, shape.tips[(k + 2) % 3].v]);
            joins = append(joins, [t.r, shape.tips[(k + 1) % 3].v]);
        }
        else
            joins = append(joins, [t.r, [t.x, t.y]]);
        if (edge != undefined && k == bend)
            edges = append(edges, { "cx" : edge.cx, "cy" : edge.cy, "r" : edge.sw > 0 ? edge.r - edge.far : edge.r + edge.far, "inside" : edge.sw > 0 });
        else
            edges = append(edges, { "line" : shape.sides[k] });
    }
    const n = size(edges);
    var tips = [];
    for (var i = 0; i < n; i += 1)
    {
        const tip = bpJoin(edges[(i + n - 1) % n], edges[i], joins[i][0], joins[i][1]);
        if (size(tip) == 0)
            return [];
        tips = append(tips, tip);
    }
    var out = [];
    for (var i = 0; i < n; i += 1)
    {
        // A corner is [x, y, radius, direction it starts in, direction it ends in, turn].
        const a = tips[i];
        const b = tips[(i + 1) % n];
        const e = edges[i];
        if (a[2] > 0)
            out = append(out, bpArc(a[0], a[1], a[2], bpAtan2(a[3][1], a[3][0]), a[5]));
        const x0 = a[0] + a[2] * a[4][0];
        const y0 = a[1] + a[2] * a[4][1];
        const x1 = b[0] + b[2] * b[3][0];
        const y1 = b[1] + b[2] * b[3][1];
        if (e.line != undefined)
        {
            if ((y1 - y0) * e.line[0] - (x1 - x0) * e.line[1] < 0.01)
                return [];
            out = append(out, bpSeg(x0, y0, x1, y1));
            continue;
        }
        const a0 = bpAtan2(y0 - e.cy, x0 - e.cx);
        const a1 = bpAtan2(y1 - e.cy, x1 - e.cx);
        const sw = e.inside ? bpWrap(a1 - a0) : -bpWrap(a0 - a1);
        if (abs(sw) > 2.8 || e.r * abs(sw) < 0.01)
            return [];
        out = append(out, bpArc(e.cx, e.cy, e.r, a0, sw));
    }
    return out;
}

// The rounded corner between two edges of a pocket, the one nearest to a point.
function bpJoin(a is map, b is map, r is number, near is array) returns array
{
    var at = [];
    if (a.line != undefined && b.line != undefined)
        at = bpMeet([a.line[0], a.line[1], a.line[2] - r], [b.line[0], b.line[1], b.line[2] - r]);
    else if (a.line == undefined && b.line == undefined)
    {
        // Two round edges.
        const ra = a.inside ? a.r - r : a.r + r;
        const rb = b.inside ? b.r - r : b.r + r;
        const dx = b.cx - a.cx;
        const dy = b.cy - a.cy;
        const d = sqrt(dx * dx + dy * dy);
        if (d < 1e-6 || ra <= 0 || rb <= 0)
            return [];
        const m = (d * d + ra * ra - rb * rb) / (2 * d);
        const h2 = ra * ra - m * m;
        if (h2 <= 0)
            return [];
        var most = 1e18;
        for (var h in [sqrt(h2), -sqrt(h2)])
        {
            const p = [a.cx + (m * dx - h * dy) / d, a.cy + (m * dy + h * dx) / d];
            const g = (p[0] - near[0]) * (p[0] - near[0]) + (p[1] - near[1]) * (p[1] - near[1]);
            if (g < most)
            {
                most = g;
                at = p;
            }
        }
    }
    else
    {
        const s = a.line != undefined ? a.line : b.line;
        const c = a.line != undefined ? b : a;
        const reach = c.inside ? c.r - r : c.r + r;
        const h = s[2] - r - s[0] * c.cx - s[1] * c.cy;
        const q2 = reach * reach - h * h;
        if (reach <= 0 || q2 <= 0)
            return [];
        var most = 1e18;
        for (var q in [sqrt(q2), -sqrt(q2)])
        {
            const p = [c.cx + h * s[0] - q * s[1], c.cy + h * s[1] + q * s[0]];
            const g = (p[0] - near[0]) * (p[0] - near[0]) + (p[1] - near[1]) * (p[1] - near[1]);
            if (g < most)
            {
                most = g;
                at = p;
            }
        }
    }
    var ways = [];
    for (var e in [a, b])
    {
        if (e.line != undefined)
        {
            ways = append(ways, [e.line[0], e.line[1]]);
            continue;
        }
        const f = (e.inside ? 1 : -1) / max(1e-9, sqrt((at[0] - e.cx) * (at[0] - e.cx) + (at[1] - e.cy) * (at[1] - e.cy)));
        ways = append(ways, [(at[0] - e.cx) * f, (at[1] - e.cy) * f]);
    }
    const turn = bpAtan2(ways[0][0] * ways[1][1] - ways[0][1] * ways[1][0], ways[0][0] * ways[1][0] + ways[0][1] * ways[1][1]);
    return turn < 0.02 ? [] : [at[0], at[1], r, ways[0], ways[1], turn];
}

// Whether an outline keeps its distance from everything near it and is all inside the plate.
function bpIsClear(plate is map, walls is array, curves is array, o is map) returns boolean
{
    if (bpTurns(plate.solid, curves[0].x0, curves[0].y0) != 1)
        return false;
    const b = bpPocketBox({ "curves" : curves });
    for (var w in walls)
    {
        if (bpApart(w.bounds, b, 0))
            continue;
        const far = max(w.d - o.radius, 2e-3);
        if (bpTurns(curves, w.c.x0, w.c.y0) != 0)
            return false;
        for (var c in curves)
            if (bpGapTo(c, w.c) < far - 1e-3)
                return false;
    }
    return true;
}

// The distance between two curves, 0 where they cross.
function bpGapTo(a is map, b is map) returns number
{
    for (var h in bpHits(a, b))
        if (h[0] >= 0 && h[0] <= 1 && h[1] >= 0 && h[1] <= 1)
            return 0;
    var g = min(min(bpDist(a, b.x0, b.y0), bpDist(a, b.x1, b.y1)), min(bpDist(b, a.x0, a.y0), bpDist(b, a.x1, a.y1)));
    if (a.arc && b.arc)
    {
        const dx = b.cx - a.cx;
        const dy = b.cy - a.cy;
        const d = sqrt(dx * dx + dy * dy);
        if (d < 1e-7)
            return g;
        for (var f in [a.r / d, -a.r / d])
        {
            const t = bpArcT(a, bpAtan2(dy * f, dx * f));
            if (t >= 0 && t <= 1)
                g = min(g, bpDist(b, a.cx + dx * f, a.cy + dy * f));
        }
    }
    else if (a.arc)
    {
        const p = bpClosest(b, a.cx, a.cy);
        g = min(g, bpDist(a, p[0], p[1]));
    }
    else if (b.arc)
    {
        const p = bpClosest(a, b.cx, b.cy);
        g = min(g, bpDist(b, p[0], p[1]));
    }
    return g;
}

// The part of a curve between two places along it.
function bpPart(c is map, t0 is number, t1 is number) returns map
{
    if (t0 == 0 && t1 == 1)
        return c;
    if (c.arc)
        return bpArc(c.cx, c.cy, c.r, c.a0 + c.sw * t0, c.sw * (t1 - t0));
    const a = bpAt(c, t0);
    const b = bpAt(c, t1);
    return bpSeg(a[0], a[1], b[0], b[1]);
}

// The runs of a loop on the side of the mirror lines that gets worked out.
function bpRuns(plate is map, loop is array) returns map
{
    var parts = [];
    var gaps = 0;
    for (var c in loop)
    {
        var ts = [0, 1];
        for (var axis in [0, 1])
        {
            if (!(axis == 0 ? plate.sx : plate.sy))
                continue;
            const mid = axis == 0 ? plate.mx : plate.my;
            const line = axis == 0 ? bpSeg(mid, plate.bounds[1] - 1, mid, plate.bounds[3] + 1) : bpSeg(plate.bounds[0] - 1, mid, plate.bounds[2] + 1, mid);
            for (var h in bpHits(c, line))
                if (h[0] * c.len > 1e-4 && (1 - h[0]) * c.len > 1e-4)
                    ts = append(ts, h[0]);
        }
        ts = bpSort(ts);
        for (var i = 0; i + 1 < size(ts); i += 1)
        {
            if ((ts[i + 1] - ts[i]) * c.len < 1e-5)
                continue;
            const part = bpPart(c, ts[i], ts[i + 1]);
            const m = bpAt(part, 0.5);
            const kept = bpInBase(plate, m[0], m[1]);
            gaps += kept ? 0 : 1;
            parts = append(parts, kept ? part : undefined);
        }
    }
    if (gaps == 0)
        return { "closed" : true, "runs" : [parts] };
    // Start just after a gap.
    var from = 0;
    for (var i = 0; i < size(parts); i += 1)
        if (parts[i] == undefined)
            from = i;
    var runs = [];
    var run = [];
    for (var i = 1; i <= size(parts); i += 1)
    {
        const c = parts[(from + i) % size(parts)];
        if (c != undefined)
            run = append(run, c);
        else if (size(run) > 0)
        {
            runs = append(runs, run);
            run = [];
        }
    }
    return { "closed" : false, "runs" : runs };
}

// Where struts meet at the bend from curve a to curve b: set back from both by d.
function bpBend(a is map, b is map, d is number, s is number) returns array
{
    const n0 = bpRight(a, 1);
    const n1 = bpRight(b, 0);
    const cr = n0[0] * n1[1] - n0[1] * n1[0];
    const dt = n0[0] * n1[0] + n0[1] * n1[1];
    var x = (a.x1 + b.x0) / 2;
    var y = (a.y1 + b.y0) / 2;
    if (abs(a.x1 - b.x0) + abs(a.y1 - b.y0) > 1e-3)
    {
        // Short edges in between, such as a rounded or cut corner: use the corner they replace.
        if (abs(cr) < 0.3 || dt < -0.85)
            return [];
        const p = bpMeet([n0[0], n0[1], n0[0] * a.x1 + n0[1] * a.y1], [n1[0], n1[1], n1[0] * b.x0 + n1[1] * b.y0]);
        const u = (p[0] - a.x1) * -n0[1] + (p[1] - a.y1) * n0[0];
        const v = (p[0] - b.x0) * n1[1] - (p[1] - b.y0) * n1[0];
        if (u < -0.01 || v < -0.01 || max(u, v) > 0.8 * s)
            return [];
        x = p[0];
        y = p[1];
    }
    const f = d / max(0.35, 1 + dt);
    return [x - f * (n0[0] + n1[0]), y - f * (n0[1] + n1[1])];
}

// The corners of the triangles, and the edges between them that have to stay.
function bpTriangleNodes(plate is map, o is map, layout is number, s is number) returns map
{
    const mx = plate.mx;
    const my = plate.my;
    // Closer together than this, two corners leave no room for a pocket between their struts.
    const tight = min(0.45 * s, max(0.3 * s, 2.3 * (o.rib / 2 + o.radius + 0.5)));
    var nodes = [];
    var slides = []; // the curve a corner may slide along, or undefined; free ones have an empty map
    var ties = []; // [corner, corner, round edge between them or undefined]
    var turns = {}; // corners of the plate where a pocket would not be a clean triangle: the hole there, or []
    var loose = []; // holes that are not a corner themselves
    var rims = [{ "loop" : plate.outline, "far" : o.margin }];
    var hubs = [];
    for (var h in plate.holes)
    {
        const far = h.big ? o.margin : o.ring;
        if (h.r + far > 0.6 * s)
            rims = append(rims, { "loop" : h.loop, "far" : far });
        else
            hubs = append(hubs, h);
    }
    for (var loop in plate.keeps)
        rims = append(rims, { "loop" : loop, "far" : 0 });
    // Corners of the outline and of large holes, set in the middle of the strut along them.
    var edges = []; // long edges: [curve, set-back, clearance, corner at the start, corner at the end]
    for (var rim in rims)
    {
        const d = rim.far - o.rib / 2;
        const cut = bpRuns(plate, rim.loop);
        for (var run in cut.runs)
        {
            const n = size(run);
            var around = 0;
            for (var c in run)
                around += c.len;
            var long = [];
            for (var i = 0; i < n; i += 1)
                if (run[i].len >= min(0.5 * s, 0.24 * around))
                    long = append(long, i);
            if (size(long) == 0)
                long = [0];
            var stops = []; // before each long edge: the corner where the last one ends and where it starts
            const m = size(long);
            for (var j = 0; j <= m; j += 1)
            {
                // The bend before long edge j.
                var at = [];
                if (!cut.closed && (j == 0 || j == m))
                {
                    // On a mirror line.
                    const c = j == 0 ? run[0] : run[n - 1];
                    const x = j == 0 ? c.x0 : c.x1;
                    const y = j == 0 ? c.y0 : c.y1;
                    const q = bpRight(c, j == 0 ? 0 : 1);
                    const onX = plate.sx && abs(x - mx) < 1e-3;
                    const f = d / max(0.35, onX ? abs(q[1]) : abs(q[0]));
                    at = onX ? [mx, y - f * (q[1] > 0 ? 1 : -1)] : [x - f * (q[0] > 0 ? 1 : -1), my];
                }
                else if (j < m || !cut.closed)
                    at = bpBend(run[long[(j + m - 1) % m]], run[long[j % m]], d, s);
                else
                {
                    stops = append(stops, stops[0]);
                    continue;
                }
                var places = size(at) == 0 ? [] : [at];
                // How far the edge turns here, and whether the corner is cut off or rounded.
                var sharp = false;
                var blunt = false;
                var way = [];
                if (size(at) > 0 && (cut.closed || (j > 0 && j < m)))
                {
                    const a = run[long[(j + m - 1) % m]];
                    const b = run[long[j % m]];
                    const n0 = bpRight(a, 1);
                    const n1 = bpRight(b, 0);
                    const dt = n0[0] * n1[0] + n0[1] * n1[1];
                    sharp = n0[0] * n1[1] - n0[1] * n1[0] > 0 && dt > -0.3 && dt < 0.87;
                    way = [-n0[0] - n1[0], -n0[1] - n1[1]];
                    blunt = abs(a.x1 - b.x0) + abs(a.y1 - b.y0) > 1.2 * (o.margin + o.radius);
                }
                if (size(at) == 0)
                {
                    // No clear corner: use the ones where the plate turns inward, if any.
                    const from = long[(j + m - 1) % m];
                    for (var i = from; i != long[j % m]; i = (i + 1) % n)
                    {
                        const n0 = bpRight(run[i], 1);
                        const n1 = bpRight(run[(i + 1) % n], 0);
                        if (n0[0] * n1[1] - n0[1] * n1[0] < -0.3)
                            places = append(places, bpBend(run[i], run[(i + 1) % n], d, s));
                    }
                }
                if (size(places) == 0)
                {
                    // Halfway along the short edges.
                    const a = run[long[(j + m - 1) % m]];
                    const from = long[(j + m - 1) % m];
                    var len = 0;
                    for (var i = (from + 1) % n; i != long[j % m]; i = (i + 1) % n)
                        len += run[i].len;
                    var left = len / 2;
                    at = [a.x1, a.y1];
                    for (var i = (from + 1) % n; i != long[j % m]; i = (i + 1) % n)
                    {
                        if (left >= 0 && left <= run[i].len)
                        {
                            const p = bpAt(run[i], left / run[i].len);
                            const q = bpRight(run[i], left / run[i].len);
                            at = [p[0] - d * q[0], p[1] - d * q[1]];
                        }
                        left -= run[i].len;
                    }
                    places = [at];
                }
                var ids = [];
                for (var p in [places[0], places[size(places) - 1]])
                {
                    // Share a corner that is already there.
                    var id = -1;
                    for (var i = 0; i < size(nodes); i += 1)
                        if ((nodes[i][0] - p[0]) * (nodes[i][0] - p[0]) + (nodes[i][1] - p[1]) * (nodes[i][1] - p[1]) < 0.09 * s * s && id < 0)
                            id = i;
                    if (id < 0)
                    {
                        id = size(nodes);
                        nodes = append(nodes, p);
                        slides = append(slides, undefined);
                    }
                    ids = append(ids, id);
                }
                if (sharp)
                {
                    // The hole nearest to the corner, if it is in the corner.
                    var best = 0.45 * s;
                    var spot = blunt ? [] : undefined;
                    for (var h in hubs)
                    {
                        const g = sqrt((h.x - at[0]) * (h.x - at[0]) + (h.y - at[1]) * (h.y - at[1]));
                        if (g < best && max(bpDist(run[long[(j + m - 1) % m]], h.x, h.y), bpDist(run[long[j % m]], h.x, h.y)) - d < tight)
                        {
                            best = g;
                            spot = [h.x, h.y];
                        }
                    }
                    if (spot != undefined)
                        turns[ids[0]] = { "hole" : spot, "way" : way };
                }
                stops = append(stops, ids);
            }
            for (var j = 0; j < m; j += 1)
                edges = append(edges, { "c" : run[long[j]], "d" : d, "far" : rim.far, "from" : stops[j][1], "to" : stops[j + 1][0], "ts" : [] });
        }
    }
    // Holes. Those along an edge hang on the strut there, the others are corners. Holes close
    // together share one.
    var used = {};
    for (var i = 0; i < size(hubs); i += 1)
    {
        if (used[i] != undefined)
            continue;
        var near = tight;
        var at = -1;
        for (var k = 0; k < size(edges); k += 1)
        {
            var g = 1e9;
            for (var p in bpImages(plate, hubs[i].x, hubs[i].y))
                g = min(g, bpDist(edges[k].c, p[0], p[1]) - edges[k].d);
            if (g < near)
            {
                near = g;
                at = k;
            }
        }
        if (at >= 0)
        {
            const h = hubs[i];
            if (!bpInBase(plate, h.x, h.y))
                continue;
            loose = append(loose, [h.x, h.y, h.r + o.ring]);
            const c = edges[at].c;
            const p = bpClosest(c, h.x, h.y);
            const t = c.arc ? bpArcT(c, bpAtan2(p[1] - c.cy, p[0] - c.cx)) : ((p[0] - c.x0) * c.ux + (p[1] - c.y0) * c.uy) / c.len;
            const q = bpRight(c, t);
            const x = p[0] - edges[at].d * q[0];
            const y = p[1] - edges[at].d * q[1];
            if (t > 0 && t < 1 && bpGap2(nodes, x, y) > max(tight * tight, 0.06 * s * s) && !(plate.sx && x - mx < tight / 2) && !(plate.sy && y - my < tight / 2))
            {
                // A hole with a corner of its own has its own struts.
                for (var k = 0; k < size(nodes); k += 1)
                    if (turns[k] != undefined && size(turns[k].hole) > 0 && turns[k].hole[0] == h.x && turns[k].hole[1] == h.y)
                        turns[k].hole = [];
                edges[at].ts = append(edges[at].ts, [t, size(nodes)]);
                nodes = append(nodes, [x, y]);
                slides = append(slides, { "c" : c, "d" : edges[at].d, "t" : t, "still" : true });
            }
            continue;
        }
        // Everything close to this hole, as long as it stays small enough to go around.
        var b = [hubs[i].x - hubs[i].r, hubs[i].y - hubs[i].r, hubs[i].x + hubs[i].r, hubs[i].y + hubs[i].r];
        var mine = [i];
        used[i] = true;
        for (var pass = 0; pass < 6; pass += 1)
        {
            var more = false;
            for (var k = 0; k < size(hubs); k += 1)
            {
                const h = hubs[k];
                if (used[k] != undefined)
                    continue;
                var close = false;
                for (var m in mine)
                    close = close || (hubs[m].x - h.x) * (hubs[m].x - h.x) + (hubs[m].y - h.y) * (hubs[m].y - h.y) < tight * tight;
                const wide = [min(b[0], h.x - h.r), min(b[1], h.y - h.r), max(b[2], h.x + h.r), max(b[3], h.y + h.r)];
                if (!close || max(wide[2] - wide[0], wide[3] - wide[1]) / 2 + o.ring > 0.38 * s)
                    continue;
                b = wide;
                used[k] = true;
                mine = append(mine, k);
                more = true;
            }
            if (!more)
                break;
        }
        var x = (b[0] + b[2]) / 2;
        var y = (b[1] + b[3]) / 2;
        const onX = plate.sx && abs(x - mx) < tight / 2;
        const onY = plate.sy && abs(y - my) < tight / 2;
        x = onX ? mx : x;
        y = onY ? my : y;
        if (!bpInBase(plate, x, y))
            continue;
        var wide = 0;
        for (var m in mine)
        {
            const h = hubs[m];
            wide = max(wide, sqrt((h.x - x) * (h.x - x) + (h.y - y) * (h.y - y)) + h.r + o.ring);
        }
        if (bpGap2(nodes, x, y) < tight * tight)
        {
            loose = append(loose, [x, y, wide]);
            continue;
        }
        if (size(mine) == 1 && (x != hubs[i].x || y != hubs[i].y))
            loose = append(loose, [hubs[i].x, hubs[i].y, hubs[i].r + o.ring]);
        nodes = append(nodes, [x, y]);
        slides = append(slides, undefined);
        // Straight across from its mirror image, if that is near.
        if (plate.sx && !onX && x - mx < 0.45 * s && bpGap2(nodes, mx, y) > 0.04 * s * s)
        {
            nodes = append(nodes, [mx, y]);
            slides = append(slides, undefined);
        }
        if (plate.sy && !onY && y - my < 0.45 * s && bpGap2(nodes, x, my) > 0.04 * s * s)
        {
            nodes = append(nodes, [x, my]);
            slides = append(slides, undefined);
        }
    }
    // Along the edges.
    for (var e in edges)
    {
        const c = e.c;
        var ts = [0];
        var ids = [e.from];
        var left = e.ts;
        for (var k = 0; k < size(e.ts); k += 1)
        {
            var least = -1;
            for (var i = 0; i < size(left); i += 1)
                if (left[i][0] > ts[size(ts) - 1] && (least < 0 || left[i][0] < left[least][0]))
                    least = i;
            if (least < 0)
                continue;
            ts = append(ts, left[least][0]);
            ids = append(ids, left[least][1]);
        }
        ts = append(ts, 1);
        ids = append(ids, e.to);
        for (var k = 0; k + 1 < size(ts); k += 1)
        {
            const f = c.arc ? (c.sw > 0 ? (c.r - e.d) / c.r : (c.r + e.d) / c.r) : 1;
            const len = (ts[k + 1] - ts[k]) * c.len * f;
            const n = max(max(1, round(len / (c.arc && c.sw < 0 ? 0.75 * s : s))), c.arc ? ceil(abs(c.sw) * (ts[k + 1] - ts[k]) / 1.6) : 1);
            var last = ids[k];
            for (var i = 1; i <= n; i += 1)
            {
                var id = ids[k + 1];
                if (i < n)
                {
                    const t = ts[k] + (ts[k + 1] - ts[k]) * i / n;
                    const p = bpAt(c, t);
                    const q = bpRight(c, t);
                    const x = p[0] - e.d * q[0];
                    const y = p[1] - e.d * q[1];
                    if (bpGap2(nodes, x, y) < 0.1 * s * s)
                        continue;
                    id = size(nodes);
                    nodes = append(nodes, [x, y]);
                    slides = append(slides, { "c" : c, "d" : e.d, "t" : t });
                }
                if (id != last)
                    ties = append(ties, [last, id, c.arc ? { "cx" : c.cx, "cy" : c.cy, "r" : c.r, "sw" : c.sw, "far" : e.far } : undefined]);
                last = id;
            }
        }
    }
    // Along the mirror lines.
    for (var axis in [0, 1])
    {
        if (!(axis == 0 ? plate.sx : plate.sy))
            continue;
        const mid = axis == 0 ? mx : my;
        var on = [];
        for (var p in nodes)
            if (p[axis] == mid)
                on = append(on, p[1 - axis]);
        if (axis == 0 ? plate.sy : plate.sx)
            if (bpGap2(nodes, mx, my) > 0.1 * s * s && bpTurns(plate.solid, mx, my) == 1)
            {
                nodes = append(nodes, [mx, my]);
                slides = append(slides, undefined);
                on = append(on, axis == 0 ? my : mx);
            }
        on = bpSort(on);
        for (var i = 0; i + 1 < size(on); i += 1)
        {
            const m = (on[i] + on[i + 1]) / 2;
            const n = max(1, round((on[i + 1] - on[i]) / s));
            if (n == 1 || bpTurns(plate.solid, axis == 0 ? mid : m, axis == 0 ? m : mid) != 1)
                continue;
            const c = axis == 0 ? bpSeg(mid, on[i], mid, on[i + 1]) : bpSeg(on[i], mid, on[i + 1], mid);
            for (var k = 1; k < n; k += 1)
            {
                const v = on[i] + (on[i + 1] - on[i]) * k / n;
                if (bpGap2(nodes, axis == 0 ? mid : v, axis == 0 ? v : mid) < 0.16 * s * s)
                    continue;
                nodes = append(nodes, axis == 0 ? [mid, v] : [v, mid]);
                slides = append(slides, { "c" : c, "d" : 0, "t" : k / n });
            }
        }
    }
    // A strut into every corner of the plate that has a hole or is cut off, to the corner of
    // triangles that lies best: near, and halfway between the two edges.
    for (var at = 0; at < size(nodes); at += 1)
    {
        if (turns[at] == undefined)
            continue;
        const c = nodes[at];
        const way = turns[at].way;
        var best = 1.7;
        var to = -1;
        for (var i = 0; i < size(nodes); i += 1)
        {
            const dx = nodes[i][0] - c[0];
            const dy = nodes[i][1] - c[1];
            const d = sqrt(dx * dx + dy * dy);
            if (d < 0.35 * s || d > 1.7 * s)
                continue;
            const off = abs(bpAtan2(way[0] * dy - way[1] * dx, way[0] * dx + way[1] * dy));
            const score = 0.6 * d / s + 1.6 * off;
            if (off < 0.6 && score < best && bpTurns(plate.solid, (c[0] + nodes[i][0]) / 2, (c[1] + nodes[i][1]) / 2) == 1)
            {
                best = score;
                to = i;
            }
        }
        if (to >= 0)
            ties = append(ties, [at, to, undefined]);
    }
    // Along struts that were asked for.
    for (var c in plate.struts)
    {
        var ts = [];
        var ids = [];
        for (var i = 0; i < size(nodes); i += 1)
        {
            const p = nodes[i];
            if (bpDist(c, p[0], p[1]) > 0.1 * s)
                continue;
            const t = c.arc ? bpArcT(c, bpAtan2(p[1] - c.cy, p[0] - c.cx)) : ((p[0] - c.x0) * c.ux + (p[1] - c.y0) * c.uy) / c.len;
            ts = append(ts, t);
            ids = append(ids, i);
        }
        var places = [0, 1];
        for (var g in plate.struts)
            for (var h in bpHits(c, g))
                if (h[0] > 0 && h[0] < 1 && h[1] >= 0 && h[1] <= 1)
                    places = append(places, h[0]);
        for (var stage in [0, 1])
        {
            if (stage == 1)
            {
                places = [];
                const all = bpSort(ts);
                for (var i = 0; i + 1 < size(all); i += 1)
                {
                    const n = max(1, round((all[i + 1] - all[i]) * c.len / s));
                    for (var k = 1; k < n; k += 1)
                        places = append(places, all[i] + (all[i + 1] - all[i]) * k / n);
                }
            }
            for (var t in places)
            {
                const p = bpAt(c, t);
                if (!bpInBase(plate, p[0], p[1]) || bpGap2(nodes, p[0], p[1]) < 0.1 * s * s || bpTurns(plate.solid, p[0], p[1]) != 1)
                    continue;
                // Not beside an edge: the struts there have their own corners.
                var beside = false;
                for (var e in edges)
                    beside = beside || bpDist(e.c, p[0], p[1]) < e.d + 0.2 * s;
                if (beside)
                    continue;
                ts = append(ts, t);
                ids = append(ids, size(nodes));
                nodes = append(nodes, p);
                slides = append(slides, stage == 0 ? undefined : { "c" : c, "d" : 0, "t" : t });
            }
        }
        const all = bpSort(ts);
        var last = -1;
        for (var i = 0; i < size(all); i += 1)
            for (var k = 0; k < size(ts); k += 1)
                if (ts[k] == all[i] && ids[k] != last)
                {
                    const p = i > 0 ? bpAt(c, max(0, min(1, (all[i - 1] + all[i]) / 2))) : undefined;
                    if (last >= 0 && bpTurns(plate.solid, p[0], p[1]) == 1)
                        ties = append(ties, [last, ids[k], undefined]);
                    last = ids[k];
                }
    }
    // The inside: a loose triangular grid.
    var state = ((o.seed + 977 * layout) * 7919 + 104729) % BP_MOD;
    const x0 = plate.sx ? mx : plate.bounds[0];
    const y0 = plate.sy ? my : plate.bounds[1];
    const wx = plate.bounds[2] - x0;
    const wy = plate.bounds[3] - y0;
    const ny = max(1, round(wy / (s * sqrt(3) / 2)));
    const nx = max(1, round(wx / s));
    for (var j = 0; j <= ny; j += 1)
        for (var i = 0; i <= nx; i += 1)
        {
            state = bpNext(state);
            const x = x0 + wx * (i + 0.5 * (layout % 2) + (j % 2) / 2 + (state / BP_MOD - 0.5) * 0.15) / nx;
            state = bpNext(state);
            const y = y0 + wy * (j + (state / BP_MOD - 0.5) * 0.15) / ny;
            if ((plate.sx && x - mx < 0.45 * s) || (plate.sy && y - my < 0.45 * s) || bpGap2(nodes, x, y) < 0.56 * s * s || bpTurns(plate.solid, x, y) != 1)
                continue;
            nodes = append(nodes, [x, y]);
            slides = append(slides, {});
        }
    return { "nodes" : nodes, "slides" : slides, "ties" : ties, "loose" : loose, "hubs" : hubs, "turns" : turns };
}

// What a triangle of struts is worth: about the area of its pocket, or less than nothing if
// there is no room for one.
function bpWorth(a is array, b is array, c is array, o is map, s is number) returns number
{
    const area = ((b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])) / 2;
    if (area < 1e-6)
        return -1e9 + 1e5 * area; // the more it is inside out, the worse
    const u = sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1]));
    const v = sqrt((c[0] - b[0]) * (c[0] - b[0]) + (c[1] - b[1]) * (c[1] - b[1]));
    const w = sqrt((a[0] - c[0]) * (a[0] - c[0]) + (a[1] - c[1]) * (a[1] - c[1]));
    const half = (u + v + w) / 2;
    const inner = area / half;
    const room = inner - o.rib / 2;
    if (room < 1.03 * o.radius + 0.05)
        return -0.4 * area;
    const open = area * room * room / (inner * inner) - o.radius * o.radius * (half * half / area - BP_TAU / 2);
    // Long thin or very large ones count for less.
    const long = max(u, max(v, w)) / s;
    // So do sharp corners: struts that meet at a small angle run together into a solid lump.
    const sharp = 2 * area * min(u, min(v, w)) / (u * v * w); // sine of the smallest angle
    return open - (long > 1.8 ? 0.35 * s * s * (long - 1.8) : 0) - 0.1 * max(0, open - 0.45 * s * s) - BP_SHARP * s * s * max(0, 0.6 - sharp);
}

const BP_SHARP = 0.25; // how much sharp corners count against a layout
const BP_LONG = 1.8; // sides of a triangle, for a pocket size of 1

// What a triangle is worth, looking at its real pocket if a loose hole is near it.
function bpWorthOf(plate is map, o is map, nodes is array, t is array, loose is array, s is number) returns number
{
    const a = nodes[t[0]];
    const b = nodes[t[1]];
    const c = nodes[t[2]];
    const worth = bpWorth(a, b, c, o, s);
    if (worth <= 0)
        return worth;
    for (var h in loose)
    {
        var out = -1e9;
        for (var e in [[a, b], [b, c], [c, a]])
        {
            const dx = e[1][0] - e[0][0];
            const dy = e[1][1] - e[0][1];
            out = max(out, ((h[0] - e[0][0]) * dy - (h[1] - e[0][1]) * dx) / sqrt(dx * dx + dy * dy));
        }
        if (out > h[2] - o.rib / 2 - 0.01)
            continue;
        const m = bpCentroid([a, b, c]);
        const made = bpTrianglePocket({ "poly" : [a, b, c], "arcs" : [undefined, undefined, undefined], "x" : m[0], "y" : m[1], "onX" : false, "onY" : false }, plate, o);
        if (size(made.pockets) == 0)
            return -0.4 * bpPolyArea([a, b, c]);
        return min(worth, made.pockets[0].area);
    }
    return worth;
}

// Lays out triangles of struts: a mesh between the corners, evened out until little is left solid.
function bpTriangleCells(plate is map, o is map, layout is number) returns array
{
    const s = BP_LONG * o.size;
    const plan = bpTriangleNodes(plate, o, layout, s);
    var nodes = plan.nodes;
    var tris = bpMesh(nodes);
    if (size(tris) > 900)
        return tris;
    const big = 100000;
    var side = {}; // the triangle to the left of each edge
    for (var i = 0; i < size(tris); i += 1)
        for (var k in [0, 1, 2])
            side[tris[i][k] * big + tris[i][(k + 1) % 3]] = i;
    // Put back edges of the plate and struts that the mesh cuts across.
    var tied = {};
    var bent = {};
    for (var tie in plan.ties)
    {
        const a = tie[0];
        const b = tie[1];
        const p = nodes[a];
        const q = nodes[b];
        bent[a * big + b] = tie[2];
        for (var step = 0; step < 40 && side[a * big + b] == undefined && side[b * big + a] == undefined; step += 1)
        {
            var flipped = false;
            for (var i = 0; i < size(tris) && !flipped; i += 1)
                for (var k in [0, 1, 2])
                {
                    const u = tris[i][k];
                    const v = tris[i][(k + 1) % 3];
                    const j = side[v * big + u];
                    if (flipped || j == undefined || u == a || u == b || v == a || v == b || u > v)
                        continue;
                    if (bpSide(p, q, nodes[u]) * bpSide(p, q, nodes[v]) >= 0 || bpSide(nodes[u], nodes[v], p) * bpSide(nodes[u], nodes[v], q) >= 0)
                        continue;
                    const c = tris[i][(k + 2) % 3];
                    const d = bpThird(tris[j], u, v);
                    if (bpSide(nodes[u], nodes[d], nodes[c]) < 1e-6 || bpSide(nodes[d], nodes[v], nodes[c]) < 1e-6)
                        continue;
                    // Only when it gets the edge closer: the new one crosses it less.
                    if ((c != a && c != b && d != a && d != b) && step % 2 == 0 && bpSide(p, q, nodes[c]) * bpSide(p, q, nodes[d]) < 0)
                        continue;
                    tris[i] = [u, d, c];
                    tris[j] = [d, v, c];
                    side[u * big + v] = undefined;
                    side[v * big + u] = undefined;
                    side[u * big + d] = i;
                    side[d * big + c] = i;
                    side[c * big + u] = i;
                    side[d * big + v] = j;
                    side[v * big + c] = j;
                    side[c * big + d] = j;
                    flipped = true;
                }
            if (!flipped)
                break;
        }
        tied[a * big + b] = true;
        tied[b * big + a] = true;
    }
    var live = [];
    for (var t in tris)
    {
        // In the plate, or in a hole that struts lead to.
        const c = bpCentroid([nodes[t[0]], nodes[t[1]], nodes[t[2]]]);
        var ok = bpTurns(plate.solid, c[0], c[1]) == 1;
        if (!ok)
            for (var h in plan.hubs)
                ok = ok || ((h.x - c[0]) * (h.x - c[0]) + (h.y - c[1]) * (h.y - c[1]) < 2 * h.r * h.r && bpTurns(h.loop, c[0], c[1]) != 0);
        live = append(live, ok);
    }
    var worth = [];
    for (var i = 0; i < size(tris); i += 1)
        worth = append(worth, live[i] ? bpWorthOf(plate, o, nodes, tris[i], plan.loose, s) : min(0, bpWorth(nodes[tris[i][0]], nodes[tris[i][1]], nodes[tris[i][2]], o, s) + 1e8));
    for (var pass = 0; pass < 5; pass += 1)
    {
        // Swap a strut for the other diagonal wherever that opens up more.
        for (var sweep = 0; sweep < 3; sweep += 1)
        {
            var changed = false;
            for (var i = 0; i < size(tris); i += 1)
                for (var k in [0, 1, 2])
                {
                    const u = tris[i][k];
                    const v = tris[i][(k + 1) % 3];
                    const j = side[v * big + u];
                    if (j == undefined || !live[i] || !live[j] || tied[u * big + v] != undefined)
                        continue;
                    const c = tris[i][(k + 2) % 3];
                    const d = bpThird(tris[j], u, v);
                    if (bpSide(nodes[u], nodes[d], nodes[c]) < 1e-3 || bpSide(nodes[d], nodes[v], nodes[c]) < 1e-3)
                        continue;
                    const old = worth[i] + worth[j];
                    if (bpWorth(nodes[u], nodes[d], nodes[c], o, s) + bpWorth(nodes[d], nodes[v], nodes[c], o, s) < old + 1e-3)
                        continue;
                    const w0 = bpWorthOf(plate, o, nodes, [u, d, c], plan.loose, s);
                    const w1 = bpWorthOf(plate, o, nodes, [d, v, c], plan.loose, s);
                    if (w0 + w1 < old + 1e-3)
                        continue;
                    worth[i] = w0;
                    worth[j] = w1;
                    tris[i] = [u, d, c];
                    tris[j] = [d, v, c];
                    side[u * big + v] = undefined;
                    side[v * big + u] = undefined;
                    side[u * big + d] = i;
                    side[d * big + c] = i;
                    side[c * big + u] = i;
                    side[d * big + v] = j;
                    side[v * big + c] = j;
                    side[c * big + d] = j;
                    changed = true;
                    break;
                }
            if (!changed)
                break;
        }
        if (pass == 4)
            break;
        // Take out a corner where that opens up solid triangles: its struts move to a neighbor.
        if (pass < 3)
            for (var i = 0; i < size(tris); i += 1)
            {
                if (!live[i])
                    continue;
                var best = undefined;
                var most = 1e-3;
                for (var k in [0, 1, 2])
                    for (var turn in [1, 2])
                    {
                        const a = tris[i][k];
                        const b = tris[i][(k + turn) % 3];
                        const slide = plan.slides[a];
                        if (slide == undefined || (slide.c != undefined && tied[a * big + b] == undefined))
                            continue;
                        // A hole on an edge keeps its strut, unless another one lands beside it.
                        if (slide.still == true && (nodes[a][0] - nodes[b][0]) * (nodes[a][0] - nodes[b][0]) + (nodes[a][1] - nodes[b][1]) * (nodes[a][1] - nodes[b][1]) > 0.12 * s * s)
                            continue;
                        var gain = 0;
                        for (var j = 0; j < size(tris) && gain > -1e8; j += 1)
                        {
                            const t = tris[j];
                            if (t[0] != a && t[1] != a && t[2] != a)
                                continue;
                            gain -= worth[j];
                            if (t[0] == b || t[1] == b || t[2] == b)
                                continue;
                            const w = bpWorth(nodes[t[0] == a ? b : t[0]], nodes[t[1] == a ? b : t[1]], nodes[t[2] == a ? b : t[2]], o, s);
                            gain += live[j] ? w : min(0, w + 1e8);
                        }
                        if (gain > most)
                        {
                            most = gain;
                            best = [a, b];
                        }
                    }
                if (best == undefined)
                    continue;
                const a = best[0];
                const b = best[1];
                var kept = [];
                var alive = [];
                var values = [];
                for (var j = 0; j < size(tris); j += 1)
                {
                    const t = tris[j];
                    const has = t[0] == a || t[1] == a || t[2] == a;
                    if (has)
                        for (var k in [0, 1, 2])
                            for (var e in [[t[k], t[(k + 1) % 3]], [t[(k + 1) % 3], t[k]]])
                                if (tied[e[0] * big + e[1]] != undefined && e[0] == a && e[1] != b)
                                {
                                    tied[b * big + e[1]] = true;
                                    tied[e[1] * big + b] = true;
                                    const c = bent[a * big + e[1]];
                                    bent[b * big + e[1]] = c != undefined ? c : bent[e[1] * big + a];
                                }
                    if (has && (t[0] == b || t[1] == b || t[2] == b))
                        continue;
                    const next = has ? [t[0] == a ? b : t[0], t[1] == a ? b : t[1], t[2] == a ? b : t[2]] : t;
                    kept = append(kept, next);
                    alive = append(alive, live[j]);
                    values = append(values, has && live[j] ? bpWorthOf(plate, o, nodes, next, plan.loose, s) : worth[j]);
                }
                tris = kept;
                live = alive;
                worth = values;
                side = {};
                for (var j = 0; j < size(tris); j += 1)
                    for (var k in [0, 1, 2])
                        side[tris[j][k] * big + tris[j][(k + 1) % 3]] = j;
                i = -1;
            }
        // Slide corners the same way.
        var fans = [];
        for (var i = 0; i < size(nodes); i += 1)
            fans = append(fans, []);
        for (var i = 0; i < size(tris); i += 1)
            for (var k in [0, 1, 2])
                fans[tris[i][k]] = append(fans[tris[i][k]], i);
        const step = [0.16, 0.12, 0.07, 0.035][pass] * s;
        for (var n = 0; n < size(nodes); n += 1)
        {
            const slide = plan.slides[n];
            if (slide == undefined || slide.still == true || size(fans[n]) == 0)
                continue;
            const p = nodes[n];
            var spots = [];
            if (slide.c == undefined)
                for (var d in [[1, 0], [0.5, 0.866], [-0.5, 0.866], [-1, 0], [-0.5, -0.866], [0.5, -0.866]])
                    spots = append(spots, [p[0] + step * d[0], p[1] + step * d[1]]);
            else
                for (var f in [-step, step])
                {
                    const c = slide.c;
                    const t = (c.arc ? bpArcT(c, bpAtan2(p[1] - c.cy, p[0] - c.cx)) : ((p[0] - c.x0) * c.ux + (p[1] - c.y0) * c.uy) / c.len) + f / c.len;
                    if (t <= 0 || t >= 1)
                        continue;
                    const q = bpAt(c, t);
                    const r = bpRight(c, t);
                    spots = append(spots, [!c.arc && c.x0 == c.x1 ? p[0] : q[0] - slide.d * r[0], !c.arc && c.y0 == c.y1 ? p[1] : q[1] - slide.d * r[1]]);
                }
            var most = 1e-3;
            for (var i in fans[n])
                most += worth[i];
            var best = undefined;
            for (var q in spots)
            {
                nodes[n] = q;
                var sum = 0;
                for (var i in fans[n])
                {
                    const w = bpWorth(nodes[tris[i][0]], nodes[tris[i][1]], nodes[tris[i][2]], o, s);
                    sum += live[i] ? w : min(0, w + 1e8);
                }
                if (sum > most)
                {
                    most = sum;
                    best = q;
                }
            }
            nodes[n] = best == undefined ? p : best;
            if (best != undefined)
                for (var i in fans[n])
                    worth[i] = live[i] ? bpWorthOf(plate, o, nodes, tris[i], plan.loose, s) : min(0, bpWorth(nodes[tris[i][0]], nodes[tris[i][1]], nodes[tris[i][2]], o, s) + 1e8);
        }
    }
    // The single strut into a corner runs through the hole there.
    var ways = {};
    for (var i = 0; i < size(tris); i += 1)
        for (var k in [0, 1, 2])
        {
            const c = tris[i][k];
            const d = tris[i][(k + 1) % 3];
            if (plan.turns[c] != undefined && size(plan.turns[c].hole) > 0 && side[d * big + c] != undefined)
                ways[c] = ways[c] == undefined ? d : -1;
        }
    // Where the corner of each triangle beside such a strut goes. If it is far off on one side, both stay.
    // (Again after a change: an end that stays changes where a strut between two such corners runs.)
    var moved = {};
    var again = true;
    for (var stage = 0; stage < 40 && again; stage += 1)
    {
        again = false;
        for (var i = 0; i < size(tris); i += 1)
            for (var k in [0, 1, 2])
            {
                const c = tris[i][k];
                const d = ways[c];
                if (d == undefined || d < 0 || !live[i])
                    continue;
                const last = tris[i][(k + 1) % 3] == d; // which side the strut is on
                const other = nodes[tris[i][(k + (last ? 2 : 1)) % 3]];
                const h = plan.turns[c].hole;
                const p = ways[d] == c ? plan.turns[d].hole : nodes[d];
                // Only if that hardly turns the strut.
                const ax = nodes[d][0] - nodes[c][0];
                const ay = nodes[d][1] - nodes[c][1];
                const q = bpMeet([h[1] - p[1], p[0] - h[0], (h[1] - p[1]) * p[0] + (p[0] - h[0]) * p[1]],
                        [nodes[c][1] - other[1], other[0] - nodes[c][0], (nodes[c][1] - other[1]) * other[0] + (other[0] - nodes[c][0]) * other[1]]);
                if (abs(bpAtan2(ax * (p[1] - h[1]) - ay * (p[0] - h[0]), ax * (p[0] - h[0]) + ay * (p[1] - h[1]))) > 0.35
                    || abs(q[0] - nodes[c][0]) + abs(q[1] - nodes[c][1]) > 0.4 * s)
                {
                    ways[c] = -1;
                    again = true;
                }
                moved[i * 3 + k] = q;
            }
    }
    // Two triangles never lie over each other: if they do, a moved corner goes back, or else the
    // smaller one is left out.
    var drop = {};
    for (var tries = 0; tries < 200; tries += 1)
    {
        var shapes = [];
        for (var i = 0; i < size(tris); i += 1)
        {
            var poly = [];
            for (var k in [0, 1, 2])
            {
                const d = ways[tris[i][k]];
                poly = append(poly, d == undefined || d < 0 ? nodes[tris[i][k]] : moved[i * 3 + k]);
            }
            shapes = append(shapes, live[i] && drop[i] == undefined && bpPolyArea(poly) >= 1e-6 ? poly : []);
        }
        var fine = true;
        for (var i = 0; i < size(tris) && fine; i += 1)
            for (var j = 0; j < i && fine; j += 1)
            {
                if (size(shapes[i]) == 0 || size(shapes[j]) == 0 || !bpOver(shapes[i], shapes[j]))
                    continue;
                fine = false;
                var back = false;
                for (var t in [i, j])
                    for (var c in tris[t])
                    {
                        const d = ways[c];
                        if (d == undefined || d < 0)
                            continue;
                        if (ways[d] == c)
                            ways[d] = -1;
                        ways[c] = -1;
                        back = true;
                    }
                if (!back)
                    drop[bpPolyArea(shapes[i]) < bpPolyArea(shapes[j]) ? i : j] = true;
            }
        if (fine)
            break;
    }
    var cells = [];
    for (var i = 0; i < size(tris); i += 1)
    {
        if (!live[i] || drop[i] != undefined)
            continue;
        var poly = [];
        var arcs = [];
        for (var k in [0, 1, 2])
        {
            const u = tris[i][k];
            const v = tris[i][(k + 1) % 3];
            poly = append(poly, nodes[u]);
            var c = bent[u * big + v] != undefined ? bent[u * big + v] : bent[v * big + u];
            const beyond = side[v * big + u];
            if (beyond != undefined && live[beyond])
                c = undefined;
            if (c != undefined)
            {
                // Only if both corners are on the strut along the edge.
                const r = c.sw > 0 ? c.r - c.far + o.rib / 2 : c.r + c.far - o.rib / 2;
                for (var e in [u, v])
                    if (c != undefined && abs(sqrt((nodes[e][0] - c.cx) * (nodes[e][0] - c.cx) + (nodes[e][1] - c.cy) * (nodes[e][1] - c.cy)) - r) > 2e-3)
                        c = undefined;
                // And only if no other triangle is out there.
                if (c != undefined && c.sw > 0)
                    for (var q in nodes)
                        if (c != undefined && bpSide(nodes[u], nodes[v], q) < -1e-3 && (q[0] - c.cx) * (q[0] - c.cx) + (q[1] - c.cy) * (q[1] - c.cy) < (r - 0.01) * (r - 0.01))
                            c = undefined;
            }
            arcs = append(arcs, c);
        }
        for (var k in [0, 1, 2])
        {
            const c = tris[i][k];
            const d = ways[c];
            if (d == undefined || d < 0)
                continue;
            poly[k] = moved[i * 3 + k];
        }
        if (bpPolyArea(poly) < 1e-6 || bpPolyArea(poly) > 1e6)
            continue;
        for (var cell in bpUnfold(plate, o, poly, arcs, s))
            cells = append(cells, cell);
    }
    return cells;
}

// Whether two triangles, both counterclockwise, lie over each other.
function bpOver(a is array, b is array) returns boolean
{
    for (var k in [0, 1])
        if (max(a[0][k], max(a[1][k], a[2][k])) < min(b[0][k], min(b[1][k], b[2][k])) + 1e-4 || max(b[0][k], max(b[1][k], b[2][k])) < min(a[0][k], min(a[1][k], a[2][k])) + 1e-4)
            return false;
    for (var pair in [[a, b], [b, a]])
        for (var e in [[0, 1], [1, 2], [2, 0]])
        {
            const p = pair[0][e[0]];
            const q = pair[0][e[1]];
            const far = max(bpSide(p, q, pair[1][0]), max(bpSide(p, q, pair[1][1]), bpSide(p, q, pair[1][2])));
            if (far < 1e-4 * (abs(q[0] - p[0]) + abs(q[1] - p[1])))
                return false;
        }
    return true;
}

// Which side of the line from a to b a point is on: positive on the left.
function bpSide(a is array, b is array, p is array) returns number
{
    return (b[0] - a[0]) * (p[1] - a[1]) - (b[1] - a[1]) * (p[0] - a[0]);
}

function bpThird(t is array, u is number, v is number) returns number
{
    return t[0] != u && t[0] != v ? t[0] : (t[1] != u && t[1] != v ? t[1] : t[2]);
}

// The cell for a triangle. One that leans on a mirror line with a square corner joins its mirror
// image, if that leaves less solid.
function bpUnfold(plate is map, o is map, poly is array, arcs is array, s is number) returns array
{
    const c = bpCentroid(poly);
    const half = bpTriangleCell(plate, poly, arcs, c[0], c[1]);
    for (var axis in [0, 1])
    {
        if (!(axis == 0 ? plate.sx : plate.sy))
            continue;
        const mid = axis == 0 ? plate.mx : plate.my;
        for (var k in [0, 1, 2])
        {
            const w = poly[k];
            const a = poly[(k + 1) % 3];
            const b = poly[(k + 2) % 3];
            if (abs(a[axis] - mid) > 1e-6 || abs(b[axis] - mid) > 1e-6 || w[axis] - mid > 0.8 * s || w[axis] - mid < 1e-3)
                continue;
            for (var foot in [0, 1])
            {
                const p = foot == 0 ? a : b;
                const arc = foot == 0 ? arcs[k] : arcs[(k + 2) % 3];
                if ((arc == undefined && abs(p[1 - axis] - w[1 - axis]) > 1e-6) || bpTurns(plate.solid, p[0], p[1]) != 1)
                    continue;
                const twin = axis == 0 ? [2 * mid - w[0], w[1]] : [w[0], 2 * mid - w[1]];
                const tip = foot == 0 ? b : a;
                const whole = foot == 0 ? [w, twin, tip] : [twin, w, tip];
                const x = axis == 0 ? mid : (whole[0][0] + whole[1][0] + whole[2][0]) / 3;
                const y = axis == 1 ? mid : (whole[0][1] + whole[1][1] + whole[2][1]) / 3;
                const cell = bpTriangleCell(plate, whole, [arc, undefined, undefined], x, y);
                if (size(cell) == 0 || cell[0].onX == cell[0].onY)
                    continue;
                const one = bpTrianglePocket(cell[0], plate, o);
                const two = size(half) > 0 ? bpTrianglePocket(half[0], plate, o) : one;
                if (size(one.pockets) > 0 && (size(two.pockets) == 0 || one.pockets[0].area > 2 * two.pockets[0].area))
                    return cell;
            }
        }
    }
    return half;
}

function bpTriangleCell(plate is map, poly is array, arcs is array, x is number, y is number) returns array
{
    var out = [];
    for (var cell in bpPlace([], plate, poly, [], x, y))
    {
        var made = cell;
        made.arcs = arcs;
        out = append(out, made);
    }
    return out;
}

// The largest triangle in a convex region. On a mirror line, its two halves match.
function bpLargestTriangle(plate is map, p is array, onX is boolean, onY is boolean) returns array
{
    const n = size(p);
    var best = [];
    var most = 0;
    if (onX && onY)
        return [];
    if (onX || onY)
    {
        const axis = onX ? 0 : 1;
        const mid = onX ? plate.mx : plate.my;
        // Tips: where the region meets the mirror line.
        var tips = [];
        for (var i = 0; i < n; i += 1)
        {
            const a = p[i];
            const b = p[(i + 1) % n];
            if ((a[axis] - mid) * (b[axis] - mid) <= 0 && abs(a[axis] - b[axis]) > 1e-9)
                tips = append(tips, a[1 - axis] + (b[1 - axis] - a[1 - axis]) * (mid - a[axis]) / (b[axis] - a[axis]));
        }
        for (var tip in tips)
            for (var q in p)
            {
                const wide = q[axis] - mid;
                if (wide * abs(q[1 - axis] - tip) > most)
                {
                    most = wide * abs(q[1 - axis] - tip);
                    const twin = axis == 0 ? [2 * mid - q[0], q[1]] : [q[0], 2 * mid - q[1]];
                    const top = axis == 0 ? [mid, tip] : [tip, mid];
                    best = bpSide(q, twin, top) > 0 ? [q, twin, top] : [twin, q, top];
                }
            }
        return best;
    }
    for (var i = 0; i < n; i += 1)
        for (var j = i + 1; j < n; j += 1)
            for (var k = j + 1; k < n; k += 1)
                if (bpSide(p[i], p[j], p[k]) > most)
                {
                    most = bpSide(p[i], p[j], p[k]);
                    best = [p[i], p[j], p[k]];
                }
    return best;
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
        return bpWholeCell(plate, o);
    return bpGridCells(plate, o, layout);
}

// One cell over the whole plate.
function bpWholeCell(plate is map, o is map) returns array
{
    const b = plate.bounds;
    const e = o.rib + o.radius + 1;
    return bpPlace([], plate, [[b[0] - e, b[1] - e], [b[2] + e, b[1] - e], [b[2] + e, b[3] + e], [b[0] - e, b[3] + e]],
        [], plate.mx, plate.my);
}

// Round holes. In the open each sits in the middle of its cell; next to an edge or a hole it slides
// and grows to use the room there is.
function bpCirclePocket(cell is map, plate is map, o is map, search is boolean) returns map
{
    const none = { "pockets" : [], "failed" : 0 };
    const even = o.size / 2 - o.rib / 2;
    var bounds = [1e9, 1e9, -1e9, -1e9];
    for (var p in cell.poly)
        bounds = [min(bounds[0], p[0]), min(bounds[1], p[1]), max(bounds[2], p[0]), max(bounds[3], p[1])];
    if (even < 0.5 || bpApart(bounds, plate.bounds, 0))
        return none;
    var edges = [];
    for (var i = 0; i < size(cell.poly); i += 1)
    {
        const a = cell.poly[i];
        const b = cell.poly[(i + 1) % size(cell.poly)];
        edges = append(edges, bpSeg(a[0], a[1], b[0], b[1]));
    }
    var walls = [];
    for (var w in plate.field.walls)
        if (!bpApart(w.bounds, bounds, 0))
            walls = append(walls, w);
    var x = cell.x;
    var y = cell.y;
    var r = bpTurns(plate.solid, x, y) == 1 ? bpRoom(edges, walls, o, x, y, even) : 0;
    if (r < even - 1e-6 && !search)
        return none;
    if (r < even - 1e-6)
    {
        // Start from the best of a few spots, then walk uphill.
        const most = 1.15 * even;
        r = 0;
        var spots = [[cell.x, cell.y]];
        for (var p in cell.poly)
            for (var f in [0.3, 0.6])
                spots = append(spots, [cell.x + f * (p[0] - cell.x), cell.y + f * (p[1] - cell.y)]);
        for (var p in spots)
        {
            const px = cell.onX ? cell.x : p[0];
            const py = cell.onY ? cell.y : p[1];
            const room = bpRoom(edges, walls, o, px, py, most);
            if (room > r + 1e-6 && bpTurns(plate.solid, px, py) == 1)
            {
                r = room;
                x = px;
                y = py;
            }
        }
        if (r <= 0)
            return none;
        var step = o.size / 5;
        for (var pass = 0; pass < 60 && step > 0.02 && r < most - 1e-6; pass += 1)
        {
            var bx = x;
            var by = y;
            var br = r + 1e-4;
            for (var d in [[1, 0], [0, 1], [-1, 0], [0, -1], [0.7, 0.7], [-0.7, 0.7], [-0.7, -0.7], [0.7, -0.7]])
            {
                const px = cell.onX ? x : x + d[0] * step;
                const py = cell.onY ? y : y + d[1] * step;
                const room = bpRoom(edges, walls, o, px, py, most);
                if (room > br && bpTurns(plate.solid, px, py) == 1)
                {
                    br = room;
                    bx = px;
                    by = py;
                }
            }
            if (bx == x && by == y)
                step = step / 2;
            else
                r = br;
            x = bx;
            y = by;
        }
    }
    if (r < o.radius || r < 0.5 || BP_TAU / 2 * r * r < o.minArea)
        return none;
    return { "pockets" : [{ "curves" : [bpArc(x, y, r, 0, BP_TAU)], "area" : BP_TAU / 2 * r * r }], "failed" : 0 };
}

// The largest circle at (x, y) that keeps every clearance and half a rib to the cell's sides.
function bpRoom(edges is array, walls is array, o is map, x is number, y is number, most is number) returns number
{
    var r = min(most, bpDepth(edges, x, y) - o.rib / 2);
    for (var w in walls)
        if (r > 0 && x > w.bounds[0] - r && x < w.bounds[2] + r && y > w.bounds[1] - r && y < w.bounds[3] + r)
            r = min(r, bpDist(w.c, x, y) - w.d + o.radius);
    return r;
}

// ---- Adapting to the plate: no solid leftovers where a cell is too small to cut ----

function bpMake(cell is map, plate is map, o is map) returns map
{
    var made = { "pockets" : [], "failed" : 0 };
    if (o.pattern == "TRIANGLE")
        made = bpTriangleMake(cell, plate, o);
    else if (o.pattern != "CIRCLE")
        made = bpCellPockets(cell, plate, o);
    else
    {
        made = bpCirclePocket(cell, plate, o, !o.fitted);
        // Where no full circle fits, or the cell was stretched to the border, one smooth rounded pocket
        // follows the border instead. (0.87 is the area of a regular cell of size 1.)
        if (o.fitted && (size(made.pockets) == 0 || bpPolyArea(cell.poly) > 0.88 * o.size * o.size))
        {
            const near = { "field" : plate.soft, "bounds" : plate.bounds, "solid" : plate.solid, "thin" : plate.thin };
            var smooth = o;
            smooth.radius = plate.softer;
            const other = bpCellPockets(cell, near, smooth);
            if (other.failed == 0 && size(other.pockets) == 1 && (size(made.pockets) == 0 || other.pockets[0].area > 1.1 * made.pockets[0].area))
                made = other;
            else if (size(made.pockets) == 0)
                made = bpCirclePocket(cell, plate, o, true);
        }
    }
    var area = 0;
    for (var p in made.pockets)
        area += p.area;
    return { "cell" : cell, "pockets" : made.pockets, "failed" : made.failed, "area" : area,
            "copies" : (plate.sx && !cell.onX ? 2 : 1) * (plate.sy && !cell.onY ? 2 : 1) };
}

// Drops corners that repeat, which would give an edge with no clear direction.
function bpTidy(p is array) returns array
{
    var out = [];
    for (var q in p)
        if (size(out) == 0 || abs(q[0] - out[size(out) - 1][0]) + abs(q[1] - out[size(out) - 1][1]) > 1e-5)
            out = append(out, q);
    while (size(out) > 1 && abs(out[0][0] - out[size(out) - 1][0]) + abs(out[0][1] - out[size(out) - 1][1]) <= 1e-5)
        out = subArray(out, 0, size(out) - 1);
    return out;
}

function bpAdapt(cells is array, plate is map, o is map) returns array
{
    var items = [];
    for (var cell in cells)
        items = append(items, bpMake(cell, plate, o));
    if (o.pattern == "FRAME" || o.size <= o.rib)
        return items;
    // A pocket smaller than `weak` is worth giving up for larger ones beside it.
    const full = (o.pattern == "CIRCLE" ? 0.78 : 0.9) * (o.size - o.rib) * (o.size - o.rib);
    var any = false;
    for (var item in items)
        any = any || item.area > 0;
    if (!any && o.pattern != "CIRCLE" && o.pattern != "TRIANGLE")
    {
        // Too small a plate for any cell of the pattern: open it up as one, if that stays pocket sized.
        for (var cell in bpWholeCell(plate, o))
        {
            const made = bpMake(cell, plate, o);
            var most = 0;
            for (var p in made.pockets)
                most = max(most, p.area);
            if (most > 0 && most < 2 * full && made.failed == 0)
                return [made];
        }
        return items;
    }
    if (o.pattern == "TRIANGLE")
    {
        // Too small a plate for the mesh: look for room everywhere.
        var places = items;
        if (!any)
        {
            const x0 = plate.sx ? plate.mx : plate.bounds[0];
            const y0 = plate.sy ? plate.my : plate.bounds[1];
            const wx = (plate.bounds[2] - x0) / 3;
            const wy = (plate.bounds[3] - y0) / 3;
            if (max(wx, wy) < o.size)
                for (var i in [0, 1, 2])
                    for (var j in [0, 1, 2])
                    {
                        const x = x0 + i * wx;
                        const y = y0 + j * wy;
                        for (var cell in bpPlace([], plate, [[x, y], [x + wx, y], [x + wx, y + wy], [x, y + wy]], [], x + wx / 2, y + wy / 2))
                            places = append(places, { "cell" : cell, "pockets" : [], "failed" : 0, "area" : 0, "copies" : 1 });
                    }
        }
        // Also look along the edge of the plate, where corners get cut off.
        for (var c in plate.outline)
            for (var t in [0, 0.5])
            {
                const q = bpAt(c, t);
                const m = bpRight(c, t);
                const d = o.margin + 0.15 * o.size;
                const x = q[0] - d * m[0];
                const y = q[1] - d * m[1];
                if (!bpInBase(plate, x, y))
                    continue;
                for (var cell in bpPlace([], plate, [], [], x, y))
                    places = append(places, { "cell" : cell, "pockets" : [], "failed" : 0, "area" : 0, "copies" : 1 });
            }
        return bpFill(items, places, plate, o, full);
    }
    if (o.pattern == "SPOKES")
        return bpFill(bpJoinCells(items, plate, o, full), items, plate, o, full);
    return bpFill(bpSpreadCells(items, plate, o, full), items, plate, o, full);
}

// Is the item within `far` of a point or one of its mirror images?
function bpNear(item is map, images is array, far is number) returns boolean
{
    return bpGap2(images, item.cell.site[0], item.cell.site[1]) < far * far;
}

// The item again, with its cell stretched to everything closer to it than to any other site.
function bpStretch(item is map, sites is array, plate is map, o is map) returns map
{
    const b = plate.bounds;
    const e = o.size + o.rib + o.radius;
    const poly = bpTidy(bpRegion(sites, item.cell.site, [b[0] - e, b[1] - e, b[2] + e, b[3] + e]));
    if (size(poly) < 3 || bpPolyArea(poly) < bpPolyArea(item.cell.poly) + 0.01)
        return item;
    var cell = item.cell;
    cell.poly = poly;
    const made = bpMake(cell, plate, o);
    return made.failed > item.failed || made.area <= item.area ? item : made;
}

// Cuts what the pattern left solid though a pocket fits: around clusters of holes, in the hub of the
// spokes, between circles and the border. Always the most open spot first.
function bpFill(items is array, cells is array, plate is map, o is map, full is number) returns array
{
    const round = o.pattern == "CIRCLE" && !o.fitted;
    const even = o.size / 2 - o.rib / 2;
    const smallest = sqrt(2 * o.minArea / BP_TAU);
    const least = round ? max(0.35 * even, max(o.radius, max(0.5, smallest)) + 1e-6) : max(1.02 * o.radius, max(0.5, 0.8 * smallest));
    var out = items;
    var cut = [];
    for (var item in items)
        for (var p in item.pockets)
            for (var q in bpCutImages(plate, item.cell, p))
                cut = append(cut, q);
    // Look in every cell that is mostly solid.
    var starts = [];
    var seen = {};
    for (var item in cells)
    {
        const mid = [item.cell.x, item.cell.y];
        if (item.area > (round ? 0.999 * BP_TAU / 2 * even * even : 9 * full))
            continue;
        if (bpDistTo(plate.bounds, mid) > 0.7 * o.size)
            continue;
        var points = [mid];
        const n = size(item.cell.poly);
        for (var k = 0; k < n; k += 1)
        {
            const a = item.cell.poly[k];
            const b = item.cell.poly[(k + 1) % n];
            points = append(points, a);
            points = append(points, [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2]);
            points = append(points, [(a[0] + mid[0]) / 2, (a[1] + mid[1]) / 2]);
        }
        // The two most open points of the cell are enough to climb from.
        var top = [undefined, undefined];
        const low = (o.pattern == "TRIANGLE" ? -0.5 : -0.25) * o.rib;
        var room = [low, low];
        const reach = o.size + o.rib;
        const walls = bpNearby(plate.field.walls, mid, reach, 0);
        const near = bpNearby(cut, mid, reach, o.rib);
        for (var q in points)
        {
            var x = q[0];
            var y = q[1];
            if (plate.sx)
                x = abs(x - plate.mx) < 0.3 * least ? plate.mx : plate.mx + abs(x - plate.mx);
            if (plate.sy)
                y = abs(y - plate.my) < 0.3 * least ? plate.my : plate.my + abs(y - plate.my);
            // (The walls and pockets near the cell are only those near its mirror image if it is one.)
            const same = abs(x - q[0]) + abs(y - q[1]) < 0.7 * least;
            if (!same)
                continue;
            // Cells share their corners: look only once.
            const key = floor(20 * x + 0.5) * 1000000 + floor(20 * y + 0.5);
            if (seen[key] != undefined && seen[key] <= room[1])
                continue;
            const r = bpFreeRoom(plate, walls, near, o, x, y, even, room[1]);
            seen[key] = r;
            if (r <= room[1] || bpGap2(starts, x, y) < 0.01 * o.size * o.size || bpTurns(plate.solid, x, y) != 1)
                continue;
            if (r > room[0])
            {
                top = [[x, y], top[0]];
                room = [r, room[0]];
            }
            else
            {
                top[1] = [x, y];
                room[1] = r;
            }
        }
        for (var q in top)
            if (q != undefined)
                starts = append(starts, q);
    }
    var spots = [];
    for (var q in starts)
    {
        const spot = bpClimb(plate, cut, o, q[0], q[1], even, least);
        if (spot[2] >= least && bpGap2(spots, spot[0], spot[1]) > 0.02 * least * least)
            spots = append(spots, spot);
    }
    // Largest first; the others then settle for what is left.
    for (var step = 0; step < size(starts) && size(spots) > 0; step += 1)
    {
        var at = 0;
        for (var i = 1; i < size(spots); i += 1)
            if (spots[i][2] > spots[at][2] + 1e-6)
                at = i;
        const c = spots[at];
        var cell = { "poly" : round ? [] : bpOpenCell(plate, cut, o, c), "rounds" : [], "x" : c[0], "y" : c[1], "site" : [c[0], c[1]],
                "onX" : plate.sx && c[0] == plate.mx, "onY" : plate.sy && c[1] == plate.my, "filler" : true, "arcs" : [undefined, undefined, undefined] };
        if (o.pattern == "TRIANGLE")
            cell.poly = bpLargestTriangle(plate, cell.poly, cell.onX, cell.onY);
        var made = { "cell" : cell, "pockets" : [], "failed" : 0, "area" : 0 };
        if (round)
        {
            made.area = BP_TAU / 2 * c[2] * c[2];
            made.pockets = [{ "curves" : [bpArc(c[0], c[1], c[2], 0, BP_TAU)], "area" : made.area }];
            made.copies = (plate.sx && !cell.onX ? 2 : 1) * (plate.sy && !cell.onY ? 2 : 1);
        }
        else if (size(cell.poly) > 2)
        {
            // Pockets that curve round this spot: follow them exactly.
            var base = plate;
            for (var p in bpNearby(cut, c, o.size, o.rib))
            {
                var bent = false;
                for (var e in p.curves)
                    bent = bent || (e.arc && (c[0] - e.cx) * (c[0] - e.cx) + (c[1] - e.cy) * (c[1] - e.cy) < e.r * e.r);
                if (!bent)
                    continue;
                const loop = bpFlip(p.curves);
                base.field = bpAddLoop(base.field, loop, o.rib + o.radius);
                if (o.fitted)
                    base.soft = bpAddLoop(base.soft, loop, o.rib + plate.softer);
            }
            made = bpMake(cell, base, o);
        }
        const before = size(cut);
        if (made.failed == 0 && made.area >= o.minArea)
        {
            out = append(out, made);
            for (var p in made.pockets)
                for (var q in bpCutImages(plate, cell, p))
                    cut = append(cut, q);
        }
        const fresh = subArray(cut, before, size(cut));
        var next = [];
        for (var i = 0; i < size(spots); i += 1)
        {
            if (i == at)
                continue;
            var spot = spots[i];
            const r = spot[2] + o.rib;
            const zone = [spot[0] - r, spot[1] - r, spot[0] + r, spot[1] + r];
            var hit = false;
            for (var f in fresh)
                hit = hit || !bpApart(f.bounds, zone, 0);
            if (hit)
                spot = bpClimb(plate, cut, o, spot[0], spot[1], even, least);
            if (spot[2] >= least && (!hit || bpGap2(next, spot[0], spot[1]) > 0.02 * least * least))
                next = append(next, spot);
        }
        spots = next;
    }
    return out;
}

// A pocket and its mirror images, with their bounds.
function bpCutImages(plate is map, cell is map, pocket is map) returns array
{
    var out = [];
    for (var flipX in [false, true])
        for (var flipY in [false, true])
        {
            if ((flipX && (!plate.sx || cell.onX)) || (flipY && (!plate.sy || cell.onY)))
                continue;
            const p = (flipX || flipY) ? bpMirrorPocket(pocket, plate.mx, plate.my, flipX, flipY) : pocket;
            out = append(out, { "curves" : p.curves, "bounds" : bpPocketBox(p) });
        }
    return out;
}

// The convex region round an open spot that stays clear of every hole, strut and pocket near it.
function bpOpenCell(plate is map, cut is array, o is map, spot is array) returns array
{
    const x = spot[0];
    const y = spot[1];
    const e = 0.75 * o.size + o.rib / 2;
    const around = [x - e, y - e, x + e, y + e];
    var poly = [];
    for (var k = 0; k < 8; k += 1)
        poly = append(poly, [x + e * bpCos((k + 0.5) * BP_TAU / 8), y + e * bpSin((k + 0.5) * BP_TAU / 8)]);
    if (plate.sx && x != plate.mx)
        poly = bpClip(poly, plate.mx, y, -1, 0);
    if (plate.sy && y != plate.my)
        poly = bpClip(poly, x, plate.my, 0, -1);
    // [curve, how far the edge of the region stays from it]
    var limits = [];
    for (var p in cut)
        if (!bpApart(p.bounds, around, o.rib))
            for (var c in p.curves)
                limits = append(limits, [c, o.rib / 2]);
    for (var w in plate.field.walls)
        if (!bpApart(w.bounds, around, 0))
            limits = append(limits, [w.c, w.d - o.radius - o.rib / 2]);
    for (var limit in limits)
    {
        const c = limit[0];
        // Seen from outside its circle an arc is all behind its nearest point. Seen from inside, or
        // from the side, it goes in pieces; bpFill adds the exact curve for those.
        const inside = c.arc && (x - c.cx) * (x - c.cx) + (y - c.cy) * (y - c.cy) < c.r * c.r;
        var n = 1;
        if (c.arc)
        {
            const t = bpArcT(c, bpAtan2(y - c.cy, x - c.cx));
            if (inside || t < 0 || t > 1)
                n = ceil(abs(c.sw) / 0.3);
        }
        for (var k = 0; k < n && size(poly) > 2; k += 1)
        {
            const piece = n == 1 ? c : bpArc(c.cx, c.cy, c.r, c.a0 + c.sw * k / n, c.sw / n);
            if (inside)
            {
                const m = bpAt(piece, 0.5);
                const ux = (m[0] - c.cx) / c.r;
                const uy = (m[1] - c.cy) / c.r;
                poly = bpClip(poly, m[0] - limit[1] * ux, m[1] - limit[1] * uy, ux, uy);
                continue;
            }
            const q = bpClosest(piece, x, y);
            const dx = q[0] - x;
            const dy = q[1] - y;
            const d = sqrt(dx * dx + dy * dy);
            if (d < 1e-6)
                return [];
            const t = (d - limit[1]) / d;
            if (t > 0 && t * d < 1.1 * e)
                poly = bpClip(poly, x + t * dx, y + t * dy, dx / d, dy / d);
            else if (t <= 0)
                return [];
        }
    }
    if (size(poly) < 3)
        return [];
    poly = bpTidy(poly);
    // On a mirror line both halves must match: keep what the region and its mirror image share.
    for (var axis in [0, 1])
    {
        const mid = axis == 0 ? plate.mx : plate.my;
        if (!(axis == 0 ? plate.sx : plate.sy) || spot[axis] != mid)
            continue;
        const half = poly;
        for (var k = 0; k < size(half) && size(poly) > 2; k += 1)
        {
            var g = half[(k + 1) % size(half)];
            var h = half[k];
            g[axis] = 2 * mid - g[axis];
            h[axis] = 2 * mid - h[axis];
            const len = sqrt((h[0] - g[0]) * (h[0] - g[0]) + (h[1] - g[1]) * (h[1] - g[1]));
            if (len > 1e-6)
                poly = bpClip(poly, g[0], g[1], (h[1] - g[1]) / len, (g[0] - h[0]) / len);
        }
    }
    return size(poly) > 2 ? poly : [];
}

// How far a point is outside a box.
function bpDistTo(zone is array, p is array) returns number
{
    return max(max(zone[0] - p[0], p[0] - zone[2]), max(zone[1] - p[1], p[1] - zone[3]));
}

// The walls or pockets that reach within `reach` of a point.
function bpNearby(things is array, at is array, reach is number, gap is number) returns array
{
    const around = [at[0] - reach, at[1] - reach, at[0] + reach, at[1] + reach];
    var out = [];
    for (var t in things)
        if (!bpApart(t.bounds, around, gap))
            out = append(out, t);
    return out;
}

// Moves a circle uphill from (x, y) to where it can be largest, clear of everything: [x, y, radius].
function bpClimb(plate is map, cut is array, o is map, x0 is number, y0 is number, most is number, least is number) returns array
{
    const reach = 0.6 * o.size;
    const around = [x0 - reach - most, y0 - reach - most, x0 + reach + most, y0 + reach + most];
    var walls = [];
    for (var w in plate.field.walls)
        if (!bpApart(w.bounds, around, 0))
            walls = append(walls, w);
    var near = [];
    for (var p in cut)
        if (!bpApart(p.bounds, around, o.rib))
            near = append(near, p);
    const onX = plate.sx && x0 == plate.mx;
    const onY = plate.sy && y0 == plate.my;
    var x = x0;
    var y = y0;
    var r = bpFreeRoom(plate, walls, near, o, x, y, most, -1e9);
    if (r < -1.5 * o.rib)
        return [x, y, r]; // well inside a pocket or a hole
    var step = o.size / 8;
    const fine = max(0.05, o.size / 200);
    for (var pass = 0; pass < 40 && step > fine && r < most - 1e-6; pass += 1)
    {
        var bx = x;
        var by = y;
        var br = r + 1e-3;
        for (var d in [[1, 0], [0, 1], [-1, 0], [0, -1], [0.7, 0.7], [-0.7, 0.7], [-0.7, -0.7], [0.7, -0.7]])
        {
            const px = onX ? x : x + d[0] * step;
            const py = onY ? y : y + d[1] * step;
            if (abs(px - x0) > reach || abs(py - y0) > reach)
                continue;
            const room = bpFreeRoom(plate, walls, near, o, px, py, most, br);
            if (room > br && bpTurns(plate.solid, px, py) == 1)
            {
                br = room;
                bx = px;
                by = py;
            }
        }
        if (bx == x && by == y)
        {
            step = step / 2;
            if (r + 1 * step < least)
                break; // it will never get there
        }
        else
            r = br;
        x = bx;
        y = by;
    }
    return [x, y, r];
}

// Is (x, y) inside a pocket? A point exactly level with a corner can be misread, so look a hair
// above and below as well.
function bpWithin(curves is array, x is number, y is number) returns boolean
{
    return bpTurns(curves, x, y) == 1 || bpTurns(curves, x, y + 7e-4) == 1 || bpTurns(curves, x, y - 5e-4) == 1;
}

// The largest circle at (x, y) clear of the walls, the pockets and its own mirror images.
// Negative inside a pocket or closer to something than allowed. Stops looking once it is no more than `enough`.
function bpFreeRoom(plate is map, walls is array, cut is array, o is map, x is number, y is number, most is number, enough is number) returns number
{
    var r = most;
    if (plate.sx && x != plate.mx)
        r = min(r, x - plate.mx - o.rib / 2);
    if (plate.sy && y != plate.my)
        r = min(r, y - plate.my - o.rib / 2);
    for (var w in walls)
    {
        const e = max(r, 0);
        if (x > w.bounds[0] - e && x < w.bounds[2] + e && y > w.bounds[1] - e && y < w.bounds[3] + e)
        {
            r = min(r, bpDist(w.c, x, y) - w.d + o.radius);
            if (r <= enough)
                return r;
        }
    }
    for (var p in cut)
    {
        const e = max(r, 0) + o.rib;
        if (x < p.bounds[0] - e || x > p.bounds[2] + e || y < p.bounds[1] - e || y > p.bounds[3] + e)
            continue;
        var d = 1e9;
        for (var c in p.curves)
        {
            d = min(d, bpDist(c, x, y));
            if (d - o.rib <= enough)
                return d - o.rib;
        }
        if (x > p.bounds[0] && x < p.bounds[2] && y > p.bounds[1] && y < p.bounds[3] && bpWithin(p.curves, x, y))
            d = -d;
        r = min(r, d - o.rib);
        if (r <= enough)
            return r;
    }
    return r;
}

function bpPolyArea(p is array) returns number
{
    var a = 0;
    for (var i = 1; i + 1 < size(p); i += 1)
        a += (p[i][0] - p[0][0]) * (p[i + 1][1] - p[0][1]) - (p[i][1] - p[0][1]) * (p[i + 1][0] - p[0][0]);
    return a / 2;
}

// Hexagons, squares, diamonds, even triangles and Voronoi cells all hold the points closest to their
// site. So when a site is taken out, its neighbors share the space evenly and stay convex.
function bpSpreadCells(items is array, plate is map, o is map, full is number) returns array
{
    const far = 3 * o.size;
    var kept = [];
    var gone = [];
    var sites = [];
    for (var item in items)
        for (var q in bpImages(plate, item.cell.site[0], item.cell.site[1]))
            if (item.area > 0)
                sites = append(sites, q);
            else
                gone = append(gone, q);
    for (var item in items)
        if (item.area > 0)
            kept = append(kept, bpNear(item, gone, far) ? bpStretch(item, sites, plate, o) : item);
    // Slivers, smallest first: give one up when its neighbors gain more than it held.
    var tried = 0;
    for (var step = 0; step < size(items); step += 1)
    {
        var at = -1;
        var least = 0.3 * full;
        for (var i = 0; i < size(kept); i += 1)
            if (kept[i].area > tried && kept[i].area < least)
            {
                at = i;
                least = kept[i].area;
            }
        if (at < 0)
            break;
        tried = least;
        const images = bpImages(plate, kept[at].cell.site[0], kept[at].cell.site[1]);
        var rest = [];
        for (var q in sites)
            if (bpGap2(images, q[0], q[1]) > 1e-9)
                rest = append(rest, q);
        var next = [];
        var gain = -kept[at].area * kept[at].copies;
        for (var i = 0; i < size(kept); i += 1)
        {
            if (i == at)
                continue;
            var item = kept[i];
            if (bpNear(item, images, far))
            {
                const wide = bpStretch(item, rest, plate, o);
                if (wide.area <= max(2 * full, item.area))
                {
                    gain += (wide.area - item.area) * item.copies;
                    item = wide;
                }
            }
            next = append(next, item);
        }
        if (gain > 0)
        {
            kept = next;
            sites = rest;
        }
    }
    return kept;
}

// Triangles and spokes: a small leftover is joined to the neighbor that gains the most.
function bpJoinCells(items is array, plate is map, o is map, full is number) returns array
{
    var kept = items;
    var again = true;
    for (var pass = 0; pass < 4 && again; pass += 1)
    {
        again = false;
        for (var d = 0; d < size(kept); d += 1)
        {
            const small = kept[d];
            if (small.area >= 0.3 * full)
                continue;
            var best = undefined;
            var at = -1;
            var gain = 0;
            for (var i = 0; i < size(kept); i += 1)
            {
                const item = kept[i];
                if (i == d || item.cell.onX != small.cell.onX || item.cell.onY != small.cell.onY)
                    continue;
                const cells = bpJoinSectors(item.cell, small.cell, plate);
                if (size(cells) != 1)
                    continue;
                // Two empty outer sectors may join up to match the one inside them, which can then take both.
                const empty = small.area == 0 && item.area == 0;
                if (empty)
                {
                    var matched = false;
                    for (var k in kept)
                        if (k.area > 0 && !matched)
                            matched = size(bpJoinSectors(k.cell, cells[0], plate)) == 1;
                    if (!matched)
                        continue;
                }
                const made = bpMake(cells[0], plate, o);
                const more = empty ? made.area + 1e-6 : made.area - item.area - small.area;
                if (more > gain && made.failed <= item.failed + small.failed && made.area < max(2.4 * full, item.area * 1.3))
                {
                    gain = more;
                    best = made;
                    at = i;
                }
            }
            if (at < 0)
                continue;
            kept[at] = best;
            kept[d] = kept[size(kept) - 1];
            kept = subArray(kept, 0, size(kept) - 1);
            again = true;
            d -= 1;
        }
    }
    return kept;
}

// Two sectors side by side in a ring, or one outside the other, as one. Empty when they do not match.
function bpJoinSectors(a is map, b is map, plate is map) returns array
{
    for (var k in [[a.sector, b.sector], [b.sector, a.sector]])
    {
        const s = k[0];
        const t = k[1];
        if (abs(s[2] - t[2]) < 1e-6 && abs(s[3] - t[3]) < 1e-6 && s[1] + t[1] < 2.2 && bpWrap(t[0] - s[0] - s[1] + 1e-6) < 2e-6)
            return bpPlaceSector([], plate, s[0], s[1] + t[1], s[2], s[3]);
        if (abs(s[3] - t[2]) < 1e-6 && abs(s[1] - t[1]) < 1e-6 && bpWrap(t[0] - s[0] + 1e-6) < 2e-6)
            return bpPlaceSector([], plate, s[0], s[1], s[2], t[3]);
    }
    return [];
}

// Where the spokes meet: the picked point, else the largest hole near the middle, else the middle.
function bpCenter(plate is map, o is map) returns array
{
    if (o.center != undefined)
        return o.center;
    var best = [plate.mx, plate.my];
    var bestR = 0;
    const near = 0.25 * min(plate.bounds[2] - plate.bounds[0], plate.bounds[3] - plate.bounds[1]);
    for (var h in plate.holes)
        if (abs(h.x - plate.mx) + abs(h.y - plate.my) < near && h.r > bestR + 1e-3)
        {
            bestR = h.r;
            best = [h.x, h.y];
        }
    return best;
}

// All the pockets for a face. Tries `layouts` arrangements and keeps the lightest plate.
function bpPockets(face is map, options is map) returns map
{
    var o = options;
    if (o.pattern == "FRAME")
        return bpPocketsAt(face, o);
    // Too small a size would leave nothing but struts: start from the smallest that can be cut, and
    // go up while still nothing fits.
    o.size = max(o.size, bpLeastSize(o));
    var made = bpPocketsAt(face, o);
    // Where no triangle of this size fits, smaller ones may.
    for (var f in (o.pattern == "TRIANGLE" ? [0.7, 0.5, 0.35] : []))
        if (made.error == "" && size(made.pockets) == 0)
        {
            var small = o;
            small.size = max(f * o.size, bpLeastSize(o));
            made = bpPocketsAt(face, small);
        }
    const most = max(face.bounds[2] - face.bounds[0], face.bounds[3] - face.bounds[1]);
    for (var i = 0; i < 12 && made.error == "" && size(made.pockets) == 0 && o.size < most; i += 1)
    {
        o.size = 1.3 * o.size;
        made = bpPocketsAt(face, o);
    }
    return made;
}

// The smallest pocket size whose regular cells still hold a pocket with these struts and corners.
function bpLeastSize(o is map) returns number
{
    if (o.pattern == "CIRCLE")
        return o.rib + 2.04 * max(0.5, max(o.radius, sqrt(2 * o.minArea / BP_TAU)));
    if (o.pattern == "FRAME")
        return 0;
    // Area of the cell shape and the radius of the circle inside it, for a size of 1.
    const shapes = { "HEXAGON" : [3.46, 0.5], "SQUARE" : [4, 0.5], "DIAMOND" : [4, 0.5], "ISOGRID" : [5.2, 0.433],
            "TRIANGLE" : [5.2, 0.39], "VORONOI" : [3.6, 0.44], "SPOKES" : [4.2, 0.42] };
    const k = shapes[o.pattern][0];
    const inner = max(1.05 * o.radius + 0.1, sqrt((1.05 * o.minArea + (k - BP_TAU / 2) * o.radius * o.radius) / k));
    return (inner + o.rib / 2) / shapes[o.pattern][1];
}

function bpPocketsAt(face is map, o is map) returns map
{
    var plate = face;
    if (o.pattern == "SPOKES")
    {
        plate.center = bpCenter(plate, o);
        plate.sx = plate.sx && abs(plate.center[0] - plate.mx) < 1e-3;
        plate.sy = plate.sy && abs(plate.center[1] - plate.my) < 1e-3;
        plate.center = [plate.sx ? plate.mx : plate.center[0], plate.sy ? plate.my : plate.center[1]];
    }
    var best = { "error" : "", "pockets" : [], "removed" : -1, "failed" : 0, "layout" : 0, "size" : o.size, "mirrorX" : plate.sx, "mirrorY" : plate.sy };
    for (var layout = 0; layout < max(1, o.layouts); layout += 1)
    {
        const cells = bpCells(plate, o, layout);
        if (size(cells) > 900)
            return { "error" : "That would make over 900 pockets. Use a larger pocket size.", "pockets" : [], "removed" : 0, "failed" : 0,
                    "layout" : 0, "size" : o.size, "mirrorX" : false, "mirrorY" : false };
        var pockets = [];
        var removed = 0;
        var failed = 0;
        for (var made in bpAdapt(cells, plate, o))
        {
            const flipX = plate.sx && !made.cell.onX;
            const flipY = plate.sy && !made.cell.onY;
            failed += made.failed * made.copies;
            for (var p in made.pockets)
            {
                pockets = append(pockets, p);
                if (flipX)
                    pockets = append(pockets, bpMirrorPocket(p, plate.mx, plate.my, true, false));
                if (flipY)
                    pockets = append(pockets, bpMirrorPocket(p, plate.mx, plate.my, false, true));
                if (flipX && flipY)
                    pockets = append(pockets, bpMirrorPocket(p, plate.mx, plate.my, true, true));
                removed += p.area * made.copies;
            }
        }
        if (removed > best.removed)
            best = { "error" : "", "pockets" : pockets, "removed" : removed, "failed" : failed, "layout" : layout, "size" : o.size,
                    "mirrorX" : plate.sx, "mirrorY" : plate.sy };
    }
    return best;
}
// ==== END OF BLUEPOCKET CORE ====
