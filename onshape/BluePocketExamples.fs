FeatureScript 3149;
import(path : "onshape/std/common.fs", version : "3149.0");
import(path : "9df3c768526d9f8be25876a9", version : "");

// BluePocket examples: builds ready-made plates and pockets them, to check BluePocket inside Onshape.
// 0-8: every pattern. 9-17: light struts plus hole to hole struts. 18-26: heavy struts, blind pockets, round plates.
// 27-35: drawn struts, areas kept solid, tubes, a tilted plate, square corners, both sides, spokes.
// To use it in your own document, point the second import at your copy of BluePocket.

annotation { "Feature Type Name" : "BluePocket examples" }
export const bluePocketExamples = defineFeature(function(context is Context, id is Id, definition is map)
    precondition
    {
        annotation { "Name" : "First example" }
        isInteger(definition.first, { (unitless) : [0, 0, 100] } as IntegerBoundSpec);
        annotation { "Name" : "Last example" }
        isInteger(definition.last, { (unitless) : [0, 8, 100] } as IntegerBoundSpec);
        annotation { "Name" : "Pocket them", "Default" : true }
        definition.cut is boolean;
    }
    {
        const patterns = [PocketPattern.HEXAGON, PocketPattern.TRIANGLE, PocketPattern.ISOGRID, PocketPattern.VORONOI, PocketPattern.SQUARE,
                PocketPattern.DIAMOND, PocketPattern.SPOKES, PocketPattern.CIRCLE, PocketPattern.FRAME];
        for (var n = definition.first; n <= definition.last; n += 1)
        {
            if (n >= 27)
            {
                bpSpecial(context, id + ("special" ~ n), n - 27, definition.cut);
                continue;
            }
            const kind = floor(n / 9);
            const pattern = patterns[n % 9];
            const pid = id + ("example" ~ n);
            const at = vector((n % 3) * 270, -floor(n / 3) * 170) * millimeter;
            const pl = plane(vector(at[0], at[1], 0 * millimeter), vector(0, 0, 1), vector(1, 0, 0));
            var sk = newSketchOnPlane(context, pid + "sketch", { "sketchPlane" : pl });
            var holes = [];
            if (pattern == PocketPattern.SPOKES || kind == 2)
            {
                skCircle(sk, "rim", { "center" : vector(70, 70) * millimeter, "radius" : 70 * millimeter });
                holes = [[70, 70, 11]];
                for (var k = 0; k < 6; k += 1)
                    holes = append(holes, [70 + 58 * cos(k * 60 * degree), 70 + 58 * sin(k * 60 * degree), 2.5]);
            }
            else
            {
                const p = [[0, 0], [90, 0], [90, 25], [150, 25], [150, 0], [240, 0], [240, 110], [210, 140], [30, 140], [0, 110]];
                for (var k = 0; k < size(p); k += 1)
                    skLineSegment(sk, "edge" ~ k, { "start" : vector(p[k][0], p[k][1]) * millimeter,
                                "end" : vector(p[(k + 1) % size(p)][0], p[(k + 1) % size(p)][1]) * millimeter });
                holes = [[12, 12, 2.5], [228, 12, 2.5], [35, 128, 2.5], [205, 128, 2.5], [120, 85, 14], [70, 55, 2.1], [170, 55, 2.1], [120, 40, 2.1]];
                if (kind == 1)
                    skFitSpline(sk, "spline", { "points" : [vector(20, 60) * millimeter, vector(40, 75) * millimeter, vector(35, 95) * millimeter,
                                        vector(15, 85) * millimeter, vector(20, 60) * millimeter] });
            }
            for (var k = 0; k < size(holes); k += 1)
                skCircle(sk, "hole" ~ k, { "center" : vector(holes[k][0], holes[k][1]) * millimeter, "radius" : holes[k][2] * millimeter });
            skSolve(sk);
            opExtrude(context, pid + "plate", { "entities" : qContainsPoint(qSketchRegion(pid + "sketch"), planeToWorld(pl, vector(60, 14) * millimeter)),
                        "direction" : vector(0, 0, 1), "endBound" : BoundingType.BLIND, "endDepth" : 6 * millimeter });
            opDeleteBodies(context, pid + "clean", { "entities" : qCreatedBy(pid + "sketch", EntityType.BODY) });
            if (!definition.cut)
                continue;
            const strutSizes = [StrutSize.STANDARD, StrutSize.LIGHT, StrutSize.HEAVY];
            bluePocket(context, pid + "pocket", { "faces" : qCapEntity(pid + "plate", CapType.END, EntityType.FACE), "pattern" : pattern,
                        "size" : 32 * millimeter, "strutSize" : strutSizes[kind % 3], "depthType" : kind == 2 ? PocketDepth.BLIND : PocketDepth.THROUGH,
                        "depth" : 3 * millimeter, "fitted" : true, "strutsPerHole" : 3, "connect" : kind == 1, "connectMax" : 0 * millimeter, "drawn" : qNothing(),
                        "ownWidth" : false, "keep" : qNothing(), "layouts" : 1, "seed" : 7, "relax" : 1, "spokes" : 0, "center" : qNothing(),
                        "symmetry" : PocketSymmetry.AUTO, "align" : true, "angle" : 0 * degree, "minArea" : 60, "bigHole" : 40 * millimeter });
        }
    });

// Odd cases: own struts, solid areas, tubes, tilted plates, several faces, square corners.
function bpSpecial(context is Context, id is Id, n is number, cut is boolean)
{
    const mm = millimeter;
    const tilt = n == 4 ? 37 * degree : 0 * degree;
    const pl = plane(vector((n % 3) * 270, -(9 + floor(n / 3)) * 170, 0) * mm, vector(sin(tilt), 0, cos(tilt)), vector(cos(tilt), 0, -sin(tilt)));
    var sk = newSketchOnPlane(context, id + "sketch", { "sketchPlane" : pl });
    skRectangle(sk, "plate", { "firstCorner" : vector(0, 0) * mm, "secondCorner" : vector(220, 120) * mm });
    skCircle(sk, "hole1", { "center" : vector(30, 30) * mm, "radius" : 2.5 * mm });
    skCircle(sk, "hole2", { "center" : vector(180, 80) * mm, "radius" : 10 * mm });
    skSolve(sk);
    const tube = n == 3 || n == 8;
    opExtrude(context, id + "plate", { "entities" : qContainsPoint(qSketchRegion(id + "sketch"), planeToWorld(pl, vector(5, 5) * mm)),
                "direction" : pl.normal, "endBound" : BoundingType.BLIND, "endDepth" : (tube ? 40 : 6) * mm });
    if (tube)
    {
        var inner = newSketchOnPlane(context, id + "inner", { "sketchPlane" : plane(planeToWorld(pl, vector(0, 0) * mm), vector(1, 0, 0), vector(0, 1, 0)) });
        skRectangle(inner, "core", { "firstCorner" : vector(3, 3) * mm, "secondCorner" : vector(117, 37) * mm });
        skSolve(inner);
        opExtrude(context, id + "core", { "entities" : qSketchRegion(id + "inner"), "direction" : vector(1, 0, 0),
                    "endBound" : BoundingType.BLIND, "endDepth" : 220 * mm });
        opBoolean(context, id + "hollow", { "tools" : qCreatedBy(id + "core", EntityType.BODY), "targets" : qCreatedBy(id + "plate", EntityType.BODY),
                    "operationType" : BooleanOperationType.SUBTRACTION });
    }
    var extra = newSketchOnPlane(context, id + "extra", { "sketchPlane" : pl });
    if (n == 0)
    {
        skLineSegment(extra, "a", { "start" : vector(30, 30) * mm, "end" : vector(180, 80) * mm });
        skLineSegment(extra, "b", { "start" : vector(0, 120) * mm, "end" : vector(220, 0) * mm });
    }
    if (n == 1)
        skArc(extra, "a", { "start" : vector(0, 20) * mm, "mid" : vector(110, 100) * mm, "end" : vector(220, 20) * mm });
    if (n == 2)
    {
        skCircle(extra, "c", { "center" : vector(90, 60) * mm, "radius" : 22 * mm });
        skRectangle(extra, "d", { "firstCorner" : vector(150, -10) * mm, "secondCorner" : vector(200, 30) * mm });
    }
    skSolve(extra);
    if (!cut)
        return;
    const top = qCapEntity(id + "plate", CapType.END, EntityType.FACE);
    const patterns = [PocketPattern.HEXAGON, PocketPattern.VORONOI, PocketPattern.HEXAGON, PocketPattern.ISOGRID, PocketPattern.TRIANGLE,
            PocketPattern.SQUARE, PocketPattern.DIAMOND, PocketPattern.SPOKES, PocketPattern.HEXAGON];
    var faces = top;
    if (n == 6)
        faces = qUnion([top, qCapEntity(id + "plate", CapType.START, EntityType.FACE)]);
    bluePocket(context, id + "pocket", { "faces" : faces, "pattern" : patterns[n], "size" : 32 * mm,
                "strutSize" : n == 5 ? StrutSize.CUSTOM : StrutSize.STANDARD, "rib" : 4 * mm, "margin" : 6 * mm, "ownRing" : true, "ring" : 3 * mm, "radius" : 0 * mm,
                "depthType" : n == 6 ? PocketDepth.BLIND : (n == 8 ? PocketDepth.ALL : PocketDepth.THROUGH), "depth" : 2 * mm,
                "fitted" : true, "strutsPerHole" : 4, "connect" : false, "connectMax" : 0 * mm, "drawn" : n < 2 ? qCreatedBy(id + "extra", EntityType.EDGE) : qNothing(),
                "ownWidth" : n < 2, "strut" : 8 * mm, "keep" : n == 2 ? qSketchRegion(id + "extra") : qNothing(), "layouts" : 4, "seed" : 7, "relax" : 1,
                "spokes" : 7, "center" : n == 7 ? qCreatedBy(id + "nothing", EntityType.VERTEX) : qNothing(),
                "symmetry" : PocketSymmetry.AUTO, "align" : true, "angle" : (n == 8 ? 15 : 0) * degree, "minArea" : 60, "bigHole" : 40 * mm });
    if (n > 2)
        opDeleteBodies(context, id + "clean", { "entities" : qCreatedBy(id + "sketch", EntityType.BODY) });
}
