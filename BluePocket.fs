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
            annotation { "Name" : "Ring around holes" }
            isLength(definition.ring, { (millimeter) : [0.2, 3, 100], (inch) : 0.125 } as LengthBoundSpec);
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
    var widths = [5, 6, 3, 3];
    if (definition.strutSize == StrutSize.LIGHT)
        widths = [3, 5, 2, 2];
    if (definition.strutSize == StrutSize.HEAVY)
        widths = [8, 9, 4, 4];
    if (definition.strutSize == StrutSize.CUSTOM)
        widths = [definition.rib / millimeter, definition.margin / millimeter, definition.ring / millimeter, definition.radius / millimeter];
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
    for (var i = 0; i < n; i += 1)
    {
        const c = loop[i];
        const b = bpBox(c);
        walls = append(walls, { "c" : c, "d" : d, "bounds" : [b[0] - d, b[1] - d, b[2] + d, b[3] + d] });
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
    const softer = max(o.radius, (max(o.size, bpLeastSize(o)) - o.rib) / 4);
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
    for (var raw in kept.loops)
    {
        const loop = bpArea(raw) < 0 ? raw : bpFlip(raw);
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
        "area" : area, "mx" : mx, "my" : my, "sx" : sx, "sy" : sy };
    var all = struts;
    if (o.connect || o.pattern == "FRAME")
        for (var s in bpHoleStruts(plate, o))
            all = append(all, s);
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
            if (free)
            {
                pairs = append(pairs, { "i" : i, "j" : j, "c" : bpSeg(a.x, a.y, b.x, b.y) });
                lengths = append(lengths, sqrt(d2));
            }
        }
        spacing = append(spacing, nearest);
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
    const x0 = plate.sx ? mx : plate.bounds[0];
    const y0 = plate.sy ? my : plate.bounds[1];
    const wx = plate.bounds[2] - x0;
    const wy = plate.bounds[3] - y0;
    if (plate.sx && plate.sy)
        nodes = bpAddNode(nodes, mx, my, 0.01, false, false);
    if (plate.sx)
    {
        nodes = bpAddNode(nodes, mx, plate.bounds[3], 0.01, false, false);
        nodes = bpAddNode(nodes, mx, y0, 0.01, false, false);
        const n = max(1, round(wy / s));
        for (var k = 1; k < n; k += 1)
            nodes = bpAddNode(nodes, mx, y0 + wy * k / n, 0.6 * s, false, true);
    }
    if (plate.sy)
    {
        nodes = bpAddNode(nodes, plate.bounds[2], my, 0.01, false, false);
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
    var extras = [];
    for (var i = 0; i < size(polys); i += 1)
    {
        const q = polys[i];
        var best = q.p;
        var reached = 0;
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
            var fits = true;
            for (var k = 0; k < size(p); k += 1)
                if (bpAngle(p, k) < 1e-3)
                    fits = false;
            if (fits && size(p) > size(q.ids))
            {
                var others = out;
                for (var j = i + 1; j < size(polys); j += 1)
                    others = append(others, polys[j].p);
                fits = bpIsFree(plate, others, p);
            }
            if (fits)
            {
                best = p;
                reached = reach;
                break;
            }
        }
        out = append(out, best);
        // What is left past a side that could not be stretched all the way becomes a cell of its own.
        for (var k = 0; k < size(q.ids) && reached < far; k += 1)
        {
            if (!open[i][k])
                continue;
            const m = (k + 1) % size(q.ids);
            var d = [];
            for (var e in [k, m])
            {
                var v = pull[q.ids[e]];
                if (plate.sx && q.p[e][0] == plate.mx)
                    v = [0, v[1]];
                if (plate.sy && q.p[e][1] == plate.my)
                    v = [v[0], 0];
                const len = max(1e-9, sqrt(v[0] * v[0] + v[1] * v[1]));
                d = append(d, [v[0] / len, v[1] / len]);
            }
            var choices = [];
            for (var reach in [2 * far, far, far / 2])
            {
                if (reach <= reached)
                    continue;
                const p = [[q.p[k][0] - reached * d[0][0], q.p[k][1] - reached * d[0][1]], [q.p[k][0] - reach * d[0][0], q.p[k][1] - reach * d[0][1]],
                        [q.p[m][0] - reach * d[1][0], q.p[m][1] - reach * d[1][1]], [q.p[m][0] - reached * d[1][0], q.p[m][1] - reached * d[1][1]]];
                if (min(min(bpAngle(p, 0), bpAngle(p, 1)), min(bpAngle(p, 2), bpAngle(p, 3))) > 1e-3)
                    choices = append(choices, p);
            }
            extras = append(extras, choices);
        }
    }
    for (var choices in extras)
        for (var p in choices)
            if (bpIsFree(plate, out, p))
            {
                out = append(out, p);
                break;
            }
    return out;
}

// Does convex polygon p stay off all the others, and off the far side of the mirror lines?
function bpIsFree(plate is map, others is array, p is array) returns boolean
{
    const c = bpCentroid(p);
    for (var axis in [0, 1])
    {
        const mid = axis == 0 ? plate.mx : plate.my;
        if (!(axis == 0 ? plate.sx : plate.sy) || abs(c[axis] - mid) < 1e-5)
            continue;
        for (var v in p)
            if (v[axis] < mid - 1e-5)
                return false;
    }
    for (var q in others)
    {
        var piece = p;
        for (var k = 0; k < size(q) && size(piece) > 2; k += 1)
        {
            const g = q[k];
            const h = q[(k + 1) % size(q)];
            piece = bpClip(piece, g[0], g[1], h[1] - g[1], g[0] - h[0]);
        }
        if (size(piece) > 2 && bpPolyArea(piece) > 1e-3)
            return false;
    }
    return true;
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
    if (o.pattern != "CIRCLE")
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
    if (!any && o.pattern != "CIRCLE")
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
    if (o.pattern == "TRIANGLE" || o.pattern == "SPOKES")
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
    const least = round ? max(0.35 * even, max(o.radius, max(0.5, smallest)) + 1e-6) : max(1.02 * o.radius, max(0.5, max(0.8 * smallest, 0.2 * even)));
    var out = items;
    var cut = [];
    for (var item in items)
        for (var p in item.pockets)
            for (var q in bpCutImages(plate, item.cell, p))
                cut = append(cut, q);
    // Look in every cell that is mostly solid.
    var starts = [];
    for (var item in cells)
    {
        const mid = [item.cell.x, item.cell.y];
        if (item.area > (round ? 0.999 * BP_TAU / 2 * even * even : 0.5 * full))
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
        var room = [-0.5 * o.rib, -0.5 * o.rib];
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
            const r = same ? bpFreeRoom(plate, walls, near, o, x, y, even, room[1]) : -1e9;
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
        const cell = { "poly" : round ? [] : bpOpenCell(plate, cut, o, c), "rounds" : [], "x" : c[0], "y" : c[1], "site" : [c[0], c[1]],
                "onX" : plate.sx && c[0] == plate.mx, "onY" : plate.sy && c[1] == plate.my };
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
        if (made.area > 0 && made.failed == 0 && (round || made.area > 0.08 * full))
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
            if (r + 6 * step < least)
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
            d = min(d, bpDist(c, x, y));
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
                const cells = o.pattern == "SPOKES" ? bpJoinSectors(item.cell, small.cell, plate) : bpJoinPolys(item.cell, small.cell, plate);
                if (size(cells) != 1)
                    continue;
                // Two empty outer sectors may join up to match the one inside them, which can then take both.
                const empty = o.pattern == "SPOKES" && small.area == 0 && item.area == 0;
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

// Convex cell `a` with as much of its neighbor `b` as keeps it convex. Empty when they share no side.
function bpJoinPolys(a is map, b is map, plate is map) returns array
{
    const p = a.poly;
    const q = b.poly;
    const n = size(p);
    const m = size(q);
    for (var i = 0; i < n; i += 1)
        for (var j = 0; j < m; j += 1)
        {
            const p1 = p[(i + 1) % n];
            const q1 = q[(j + 1) % m];
            if (abs(p[i][0] - q1[0]) + abs(p[i][1] - q1[1]) > 1e-6 || abs(p1[0] - q[j][0]) + abs(p1[1] - q[j][1]) > 1e-6)
                continue;
            var piece = q;
            for (var k = 0; k < n && size(piece) > 2; k += 1)
            {
                if (k == i)
                    continue;
                const g = p[k];
                const h = p[(k + 1) % n];
                piece = bpClip(piece, g[0], g[1], h[1] - g[1], g[0] - h[0]);
            }
            piece = bpTidy(piece);
            if (size(piece) < 3)
                return [];
            // Walk around `a`, putting the corners of the piece where the shared side was.
            const sx = p1[0] - p[i][0];
            const sy = p1[1] - p[i][1];
            const len = sqrt(sx * sx + sy * sy);
            var extra = [];
            var start = 0;
            for (var k = 0; k < size(piece); k += 1)
            {
                const v = piece[k];
                const w = piece[(k + 1) % size(piece)];
                const dv = ((v[0] - p[i][0]) * sy - (v[1] - p[i][1]) * sx) / len;
                const dw = ((w[0] - p[i][0]) * sy - (w[1] - p[i][1]) * sx) / len;
                if (dv <= 1e-5 && dw > 1e-5)
                    start = k + 1;
            }
            for (var k = 0; k < size(piece); k += 1)
            {
                const v = piece[(start + k) % size(piece)];
                if (((v[0] - p[i][0]) * sy - (v[1] - p[i][1]) * sx) / len > 1e-5)
                    extra = append(extra, v);
            }
            var poly = [];
            for (var k = 0; k < n; k += 1)
            {
                poly = append(poly, p[k]);
                if (k == i)
                    for (var v in extra)
                        poly = append(poly, v);
            }
            poly = bpTidy(poly);
            const c = bpCentroid(poly);
            var out = a;
            out.poly = poly;
            out.x = a.onX ? a.x : c[0];
            out.y = a.onY ? a.y : c[1];
            return [out];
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
