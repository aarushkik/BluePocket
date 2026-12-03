FeatureScript 2180;
import(path : "onshape/std/geometry.fs", version : "2180.0");
import(path : "onshape/std/sketch.fs", version : "2180.0");

// Natural Voronoi plate pockets. Local numerical geometry tests accompany this
// file; compilation/regeneration in Onshape has NOT been performed.
// For a single prismatic plate. Apply AFTER all holes and slots are modeled.
// Only boundaries visible on the selected face are protected automatically.
// Geometry constraints are not a structural rating or load-path optimization.

export enum PlateSymmetry
{
    annotation { "Name" : "Auto: use matching axes" } AUTO,
    annotation { "Name" : "Off" } OFF,
    annotation { "Name" : "Mirror X (verified)" } X,
    annotation { "Name" : "Mirror Y (verified)" } Y,
    annotation { "Name" : "Both axes (verified)" } BOTH
}

annotation { "Feature Type Name" : "Natural Voronoi pockets" }
export const naturalVoronoi = defineFeature(function(context is Context, id is Id, definition is map)
    precondition
    {
        annotation { "Name" : "Plate face", "Filter" : EntityType.FACE && GeometryType.PLANE, "MaxNumberOfPicks" : 1 }
        definition.face is Query;
        annotation { "Name" : "Cell spacing" }
        isLength(definition.cellSize, { (millimeter) : [10, 38, 150] } as LengthBoundSpec);
        annotation { "Name" : "Minimum rib width" }
        isLength(definition.rib, { (millimeter) : [1, 5, 30] } as LengthBoundSpec);
        annotation { "Name" : "Border and hole margin" }
        isLength(definition.margin, { (millimeter) : [1, 7, 50] } as LengthBoundSpec);
        annotation { "Name" : "Pocket corner radius" }
        isLength(definition.radius, { (millimeter) : [0, 3, 15] } as LengthBoundSpec);
        annotation { "Name" : "Adapt radius at clipped corners", "Default" : true }
        definition.adaptRadius is boolean;
        annotation { "Name" : "Maximum pocket diagonal" }
        isLength(definition.maxSpan, { (millimeter) : [10, 80, 250] } as LengthBoundSpec);
        annotation { "Name" : "Minimum pocket area (mm^2)" }
        isReal(definition.minArea, { (unitless) : [1, 30, 1000] } as RealBoundSpec);
        annotation { "Name" : "Seed" }
        isInteger(definition.seed, { (unitless) : [1, 7, 9999] } as IntegerBoundSpec);
        annotation { "Name" : "Gentle relaxation passes" }
        isInteger(definition.relax, { (unitless) : [0, 1, 3] } as IntegerBoundSpec);
        annotation { "Name" : "Wrap pockets around holes", "Default" : true }
        definition.splitAtHoles is boolean;
        annotation { "Name" : "Symmetry", "Default" : PlateSymmetry.AUTO }
        definition.symmetry is PlateSymmetry;
        annotation { "Name" : "Auto-align to longest straight edge", "Default" : true }
        definition.autoAlign is boolean;
        annotation { "Name" : "Pattern / symmetry axis angle" }
        isAngle(definition.axisAngle, { (degree) : [-180, 0, 180] } as AngleBoundSpec);
        annotation { "Name" : "Through plate", "Default" : true }
        definition.throughAll is boolean;
        if (!definition.throughAll)
        {
            annotation { "Name" : "Pocket depth" }
            isLength(definition.depth, { (millimeter) : [0.1, 2, 100] } as LengthBoundSpec);
        }
        annotation { "Name" : "Flip cut direction", "Default" : false }
        definition.flipDirection is boolean;
    }
    {
        if (definition.margin < definition.rib)
            throw regenError("Use a border / hole margin at least as wide as the ribs.", ["margin"]);
        // Freeze pre-existing body identities before any helper geometry exists.
        const inputBodies = qUnion(evaluateQuery(context, qEverything(EntityType.BODY)));
        const original = evaluateQuery(context, qOwnerBody(definition.face));
        if (size(original) != 1)
            throw regenError("Select one face of one solid plate.", ["face"]);
        const target = original[0];
        const beforeVolume = evVolume(context, { "entities" : target });
        if (beforeVolume <= 0 * meter^3)
            throw regenError("Select a solid plate, not a sketch or sheet.", ["face"]);
        var fp = evPlane(context, { "face" : definition.face });
        if (definition.autoAlign)
        {
            var longest = 5 * millimeter;
            var axis = fp.x;
            for (var e in evaluateQuery(context, qAdjacent(definition.face, AdjacencyType.EDGE, EntityType.EDGE)))
            {
                const curve = evCurveDefinition(context, { "edge" : e });
                if (curve is Line)
                {
                    const length = evLength(context, { "entities" : e });
                    if (length > longest + 1e-7 * millimeter)
                    {
                        longest = length;
                        axis = curve.direction;
                    }
                }
            }
            // Canonical sign, so reversing an edge does not flip the random layout.
            if (dot(axis, fp.x) < -1e-9 || (abs(dot(axis, fp.x)) < 1e-9 && dot(axis, cross(fp.normal, fp.x)) < 0))
                axis = -axis;
            fp = plane(fp.origin, fp.normal, axis);
        }
        fp = plane(fp.origin, fp.normal, fp.x * cos(definition.axisAngle) +
                cross(fp.normal, fp.x) * sin(definition.axisAngle));
        const cs = coordSystem(fp);
        const bb = evBox3d(context, { "topology" : definition.face, "cSys" : cs, "tight" : true });
        const lo = vector(bb.minCorner[0], bb.minCorner[1]) / meter;
        const hi = vector(bb.maxCorner[0], bb.maxCorner[1]) / meter;
        const center = (lo + hi) / 2;
        const center3 = planeToWorld(fp, center * meter);
        const mirrorX = mirrorAcross(plane(center3, fp.x));
        const mirrorY = mirrorAcross(plane(center3, cross(fp.normal, fp.x)));
        const edges = qAdjacent(definition.face, AdjacencyType.EDGE, EntityType.EDGE);
        var direction = -fp.normal;
        if (definition.flipDirection)
            direction = fp.normal;
        const bodyBox = evBox3d(context, { "topology" : target, "cSys" : cs, "tight" : true });
        const depth = definition.throughAll ?
                (bodyBox.maxCorner[2] - bodyBox.minCorner[2] + 1 * millimeter) : definition.depth;

        // The actual face, including ALL inner wires, is the clipping mask.
        // No guessed circles for slots, no convex-hull approximation of L plates.
        const maskId = id + "mask";
        opExtrude(context, maskId, {
                    "entities" : definition.face, "direction" : direction,
                    "endBound" : BoundingType.BLIND, "endDepth" : depth
                });
        var mask = qCreatedBy(maskId, EntityType.BODY);
        var sx = false;
        var sy = false;
        if (definition.symmetry != PlateSymmetry.OFF)
        {
            sx = matchesMirror(context, id + "checkX", mask, mirrorX, depth);
            sy = matchesMirror(context, id + "checkY", mask, mirrorY, depth);
            if ((definition.symmetry == PlateSymmetry.X || definition.symmetry == PlateSymmetry.BOTH) && !sx)
                throw regenError("Outline and holes do not match across X. Use Auto, Off, or adjust the axis angle.", ["symmetry"]);
            if ((definition.symmetry == PlateSymmetry.Y || definition.symmetry == PlateSymmetry.BOTH) && !sy)
                throw regenError("Outline and holes do not match across Y. Use Auto, Off, or adjust the axis angle.", ["symmetry"]);
            if (definition.symmetry == PlateSymmetry.X)
                sy = false;
            if (definition.symmetry == PlateSymmetry.Y)
                sx = false;
        }
        // Negative offset shrinks the outside and expands holes simultaneously.
        // Some crowded/thin topologies cannot be offset by the CAD kernel. Fail
        // explicitly in that case; never fall back to an unprotected rectangle.
        const offsetOK = try silent(offsetMask(context, id + "insetMask", {
                        "moveFaces" : qNonCapEntity(maskId, EntityType.FACE),
                        "offsetDistance" : -definition.margin, "reFillet" : false
                    }));
        if (offsetOK != true || size(evaluateQuery(context, mask)) == 0)
            throw regenError("The exact face inset failed. A narrow neck or crowded holes may be smaller than twice the margin. Split the face into pocketing regions or reduce the margin deliberately.", ["margin", "face"]);

        const mult = (sx ? 2 : 1) * (sy ? 2 : 1);
        var seeds = makeSeeds(lo, hi, definition.cellSize / meter, definition.seed, sx, sy);
        // Mirrored seed pairs put a cell edge exactly on each mirror axis: one long
        // straight rib. Seeds ON the axis (cells that straddle it) break that line up.
        // Order: ordinary orbits (mult each), then x-axis orbits, then y-axis orbits.
        const nRegular = size(seeds);
        const axisX = sx ? axisSeeds(lo, hi, definition.cellSize / meter, definition.seed, true, sy, seeds) : [];
        seeds = concatenateArrays([seeds, axisX]);
        const axisY = sy ? axisSeeds(lo, hi, definition.cellSize / meter, definition.seed + 1, false, sx, seeds) : [];
        seeds = concatenateArrays([seeds, axisY]);
        const nAxisX = size(axisX);
        const xStep = sy ? 2 : 1; // orbit size of a seed on the x-mirror axis
        const yStep = sx ? 2 : 1;
        var baseIndices = [];
        for (var i = 0; i < nRegular; i += mult)
            baseIndices = append(baseIndices, i);
        var onAxis = {};
        for (var i = nRegular; i < nRegular + nAxisX; i += xStep)
        {
            baseIndices = append(baseIndices, i);
            onAxis[i] = true;
        }
        for (var i = nRegular + nAxisX; i < size(seeds); i += yStep)
        {
            baseIndices = append(baseIndices, i);
            onAxis[i] = true;
        }
        const mid = (lo + hi) / 2;
        for (var pass = 0; pass < definition.relax; pass += 1)
        {
            var moved = [];
            for (var i in baseIndices)
            {
                const polygon = cellPolygon(seeds, i, lo, hi);
                var p = (seeds[i] + centroid(polygon)) / 2;
                if (i < nRegular)
                    moved = concatenateArrays([moved, seedOrbit(p, lo, hi, sx, sy)]);
                else if (i < nRegular + nAxisX)
                {
                    // Slides along the axis only; never onto the other mirror axis.
                    p = vector(mid[0], abs(p[1] - mid[1]) < 1e-4 ? seeds[i][1] : p[1]);
                    moved = concatenateArrays([moved, seedOrbit(p, lo, hi, false, sy)]);
                }
                else
                {
                    p = vector(abs(p[0] - mid[0]) < 1e-4 ? seeds[i][0] : p[0], mid[1]);
                    moved = concatenateArrays([moved, seedOrbit(p, lo, hi, sx, false)]);
                }
            }
            seeds = moved;
        }
        // Independent sketches prevent unrelated pocket wires from resolving
        // into a single region. Keep exact region identities for extrusion.
        var pocketRegions = [];
        var pocketSketchBodies = [];
        var drawn = 0;
        var wrappedHoles = 0;
        const inset = (definition.rib / 2 + definition.radius) / meter;
        // A hole in the middle of a cell would leave its ring as an island inside the
        // pocket, and that pocket is then rejected (a big solid patch). Instead, cut
        // the cell into wedges from the hole to the cell's corners: the ring stays,
        // with ribs running out from it, like the plate lab layouts.
        const holes = definition.splitAtHoles ? holeCenters(context, definition.face, cs, lo, hi) : [];
        for (var i in baseIndices)
        {
            var parts = [cellPolygon(seeds, i, lo, hi)];
            // Wedges in a straddling cell wouldn't be mirror images of each other.
            for (var h in (onAxis[i] == true ? [] : holes))
            {
                var next = [];
                for (var part in parts)
                {
                    const core = insetPolygon(part, inset);
                    var pieces = [part];
                    if (size(part) >= 3 && size(core) >= 3 && insideConvex(core, h))
                        pieces = wedges(part, h);
                    if (size(pieces) > 1)
                        wrappedHoles += 1;
                    for (var piece in pieces)
                        next = append(next, piece);
                }
                parts = next;
            }
            for (var k = 0; k < size(parts); k += 1)
            {
                const p = cleanPolygon(insetPolygon(parts[k], inset));
                if (size(p) < 3 || area(p) < 1e-12)
                    continue;
                const pocketSketchId = id + ("pocketSketch" ~ i ~ "w" ~ k);
                const region = pocketRegion(context, pocketSketchId, fp, p, definition.radius / meter);
                pocketRegions = append(pocketRegions, region);
                pocketSketchBodies = append(pocketSketchBodies, qCreatedBy(pocketSketchId, EntityType.BODY));
                drawn += 1;
            }
        }
        if (drawn == 0)
            throw regenError("No pockets fit these settings. Increase cell spacing or reduce the corner radius.", ["cellSize", "radius"]);
        const sketchRegions = qUnion(pocketRegions);
        const regionCount = size(evaluateQuery(context, sketchRegions));
        if (regionCount != drawn)
            throw regenError("Pocket region tracking mismatch. Drawn / regions: " ~ drawn ~ " / " ~ regionCount ~ ". No cuts were made.");
        const toolId = id + "pocketTools";
        opExtrude(context, toolId, {
                    "entities" : sketchRegions, "direction" : direction,
                    "endBound" : BoundingType.BLIND, "endDepth" : depth
                });
        const extrudedTools = qCreatedBy(toolId, EntityType.BODY);
        const extrudedCount = size(evaluateQuery(context, extrudedTools));
        if (extrudedCount != drawn)
            throw regenError("Pocket extrusion count mismatch. Regions / solids: " ~ regionCount ~ " / " ~ extrudedCount ~ ". No cuts were made.");
        // INTERSECTION would intersect the disjoint cells with each other.
        // SUBTRACT_COMPLEMENT clips EACH target against the union of mask bodies.
        opBoolean(context, id + "trim", {
                    "targets" : extrudedTools, "tools" : mask,
                    "operationType" : BooleanOperationType.SUBTRACT_COMPLEMENT, "keepTools" : false
                });
        // The mask is consumed. Query actual surviving new SOLIDS, not ancestry
        // unions that can include the mask or lose split Boolean descendants.
        const clipped = qBodyType(qSubtraction(qEverything(EntityType.BODY), inputBodies), BodyType.SOLID);
        const bodies = largestFirst(context, evaluateQuery(context, clipped));
        var accepted = [];
        // Mirror groups: ordinary pockets get both mirrors; a pocket straddling an axis
        // is its own mirror image there, so it only gets the other axis's mirror.
        var mirrorBoth = [];
        var mirrorOnlyY = []; // straddles the x-mirror axis
        var mirrorOnlyX = []; // straddles the y-mirror axis
        var mirrorNone = [];
        var skipped = 0;
        var reducedRadius = 0;
        var smallestDiagonal = 1e9 * meter;
        var largestDiagonal = 0 * meter;
        var rejects = { "area" : 0, "span" : 0, "round" : 0, "island" : 0, "margin" : 0, "rib" : 0 };
        const axisTol = 1e-6 * meter;
        for (var bi = 0; bi < size(bodies); bi += 1)
        {
            const b = bodies[bi];
            const localId = id + ("finish" ~ bi);
            var keep = true;
            const toolBox = evBox3d(context, { "topology" : b, "cSys" : cs, "tight" : true });
            const acrossX = sx && toolBox.minCorner[0] < mid[0] * meter - axisTol && toolBox.maxCorner[0] > mid[0] * meter + axisTol;
            const acrossY = sy && toolBox.minCorner[1] < mid[1] * meter - axisTol && toolBox.maxCorner[1] > mid[1] * meter + axisTol;
            // A straddling cell clipped into pieces by the outline or holes: keep only the
            // base-side pieces; mirroring them recreates the far-side ones exactly.
            if ((sx && !acrossX && toolBox.maxCorner[0] <= mid[0] * meter + axisTol) ||
                (sy && !acrossY && toolBox.maxCorner[1] <= mid[1] * meter + axisTol))
            {
                opDeleteBodies(context, localId + "farSide", { "entities" : b });
                continue;
            }
            const diagonal = norm(vector(toolBox.maxCorner[0] - toolBox.minCorner[0],
                                toolBox.maxCorner[1] - toolBox.minCorner[1]));
            smallestDiagonal = min(smallestDiagonal, diagonal);
            largestDiagonal = max(largestDiagonal, diagonal);
            if (diagonal > definition.maxSpan)
            {
                keep = false;
                rejects.span += 1;
            }
            if (keep && evVolume(context, { "entities" : b }) / depth < definition.minArea * millimeter^2)
            {
                keep = false;
                rejects.area += 1;
            }
            // Round newly introduced convex tool corners only: this removes cutter
            // material and therefore ADDS plate material, preserving clearances.
            if (keep && definition.radius > 0 * meter)
            {
                var roundEdges = [];
                for (var e in evaluateQuery(context, qOwnedByBody(b, EntityType.EDGE)))
                {
                    const curve = evCurveDefinition(context, { "edge" : e });
                    if (curve is Line && abs(dot(curve.direction, direction)) > 0.999999 &&
                        evEdgeConvexity(context, { "edge" : e }) == EdgeConvexityType.CONVEX &&
                        isSharpCorner(context, e))
                        roundEdges = append(roundEdges, e);
                }
                if (size(roundEdges) > 0)
                {
                    var rounded = false;
                    for (var attempt = 0; attempt < (definition.adaptRadius ? 3 : 1); attempt += 1)
                    {
                        const trialRadius = definition.radius / (2^attempt);
                        if (attempt > 0 && trialRadius < 0.5 * millimeter)
                            break;
                        rounded = try silent(roundTool(context, localId + ("round" ~ attempt), {
                                    "entities" : qUnion(roundEdges), "radius" : trialRadius,
                                    "tangentPropagation" : false, "allowEdgeOverflow" : false
                                }));
                        if (rounded == true)
                        {
                            if (attempt > 0)
                                reducedRadius += 1;
                            break;
                        }
                    }
                    if (rounded != true)
                    {
                        keep = false; // skip the entire orbit, never leave sharp failed fillets
                        rejects.round += 1;
                    }
                }
            }
            if (keep && evVolume(context, { "entities" : b }) / depth < definition.minArea * millimeter^2)
            {
                keep = false;
                rejects.area += 1;
            }
            // An annular cutter would leave an isolated screw boss inside it.
            // Keep that whole cell solid instead of disconnecting the mounting pad.
            if (keep && hasInnerLoop(context, b, fp.normal))
            {
                keep = false;
                rejects.island += 1;
            }
            // Verify the real CAD distance instead of trusting offset topology.
            if (keep && evDistance(context, { "side0" : b, "side1" : edges }).distance < definition.margin - 0.001 * millimeter)
            {
                keep = false;
                rejects.margin += 1;
            }
            // A concave outline can split one cell into multiple nearby fragments.
            // Such fragments do not inherit the inter-cell spacing guarantee.
            if (keep && size(accepted) > 0 &&
                evDistance(context, { "side0" : b, "side1" : qUnion(accepted) }).distance < definition.rib - 0.001 * millimeter)
            {
                keep = false;
                rejects.rib += 1;
            }
            if (keep)
            {
                accepted = append(accepted, b);
                if (acrossX && acrossY)
                    mirrorNone = append(mirrorNone, b);
                else if (acrossX)
                    mirrorOnlyY = append(mirrorOnlyY, b);
                else if (acrossY)
                    mirrorOnlyX = append(mirrorOnlyX, b);
                else
                    mirrorBoth = append(mirrorBoth, b);
            }
            else
            {
                opDeleteBodies(context, localId + "skip", { "entities" : b });
                skipped += 1;
            }
        }
        if (size(accepted) == 0)
            throw regenError("No accepted pockets. Drawn / regions / extruded / trimmed: " ~ drawn ~ " / " ~ regionCount ~ " / " ~ extrudedCount ~ " / " ~ size(bodies) ~
                    "; face mm: " ~ roundToPrecision((hi[0]-lo[0])*1000,1) ~ " x " ~ roundToPrecision((hi[1]-lo[1])*1000,1) ~
                    "; spacing mm: " ~ roundToPrecision(definition.cellSize/millimeter,1) ~
                    "; diagonal min/max/limit mm: " ~ (size(bodies)>0 ? roundToPrecision(smallestDiagonal/millimeter,1) : 0) ~ "/" ~
                    roundToPrecision(largestDiagonal/millimeter,1) ~ "/" ~ roundToPrecision(definition.maxSpan/millimeter,1) ~
                    "; too small: " ~ rejects.area ~ "; over max diagonal: " ~ rejects.span ~
                    "; fillet failed: " ~ rejects.round ~ "; enclosed boss / cap topology: " ~ rejects.island ~
                    "; boundary clearance: " ~ rejects.margin ~ "; rib gap: " ~ rejects.rib ~
                    ". These counts identify the failing check; margins were not relaxed.", ["seed", "radius", "maxSpan"]);
        // Mirror FINISHED cutters: fillet failures and sliver rejection stay symmetric.
        var groupBoth = qUnion(mirrorBoth);
        var groupOnlyX = qUnion(mirrorOnlyX);
        if (sx)
        {
            const toMirror = qUnion([groupBoth, groupOnlyX]);
            if (size(evaluateQuery(context, toMirror)) > 0)
            {
                opPattern(context, id + "mirrorX", { "entities" : toMirror,
                            "transforms" : [mirrorX], "instanceNames" : ["X"] });
                const made = qCreatedBy(id + "mirrorX", EntityType.BODY);
                // Keep the groups apart: the x-copies of y-axis pockets must not be y-mirrored.
                const madeList = evaluateQuery(context, made);
                var both = evaluateQuery(context, groupBoth);
                var onlyX = evaluateQuery(context, groupOnlyX);
                for (var m in madeList)
                {
                    const mb = evBox3d(context, { "topology" : m, "cSys" : cs, "tight" : true });
                    if (sy && mb.minCorner[1] < mid[1] * meter - axisTol && mb.maxCorner[1] > mid[1] * meter + axisTol)
                        onlyX = append(onlyX, m);
                    else
                        both = append(both, m);
                }
                groupBoth = qUnion(both);
                groupOnlyX = qUnion(onlyX);
            }
        }
        var cutters = qUnion([groupBoth, groupOnlyX, qUnion(mirrorOnlyY), qUnion(mirrorNone)]);
        if (sy)
        {
            const toMirror = qUnion([groupBoth, qUnion(mirrorOnlyY)]);
            if (size(evaluateQuery(context, toMirror)) > 0)
            {
                opPattern(context, id + "mirrorY", { "entities" : toMirror,
                            "transforms" : [mirrorY], "instanceNames" : ["Y"] });
                cutters = qUnion([cutters, qCreatedBy(id + "mirrorY", EntityType.BODY)]);
            }
        }
        const pocketCount = size(evaluateQuery(context, cutters));
        const finishedTools = evaluateQuery(context, cutters);
        for (var ti = 0; ti < size(finishedTools); ti += 1)
        {
            if (evDistance(context, { "side0" : finishedTools[ti], "side1" : edges }).distance < definition.margin - 0.001 * millimeter)
                throw regenError("A mirrored pocket failed the boundary clearance check. Disable symmetry or change the seed.", ["symmetry", "seed"]);
            if (ti > 0 && evDistance(context, { "side0" : finishedTools[ti],
                            "side1" : qUnion(subArray(finishedTools, 0, ti)) }).distance < definition.rib - 0.001 * millimeter)
                throw regenError("A pocket failed the final minimum rib check. Change the seed or cell spacing.", ["seed", "cellSize"]);
        }
        opBoolean(context, id + "cut", { "targets" : target, "tools" : cutters,
                    "operationType" : BooleanOperationType.SUBTRACTION });
        const result = qUnion([target, qCreatedBy(id + "cut", EntityType.BODY)]);
        if (size(evaluateQuery(context, result)) != 1)
            throw regenError("This pattern disconnected the plate. Increase ribs / margins or preserve an additional solid mounting region.");
        const afterVolume = evVolume(context, { "entities" : result });
        if (afterVolume >= beforeVolume - 1e-12 * meter^3)
            throw regenError("The pockets did not remove material. Check the selected face and cut direction.", ["face", "flipDirection"]);
        opDeleteBodies(context, id + "cleanup", {
                    "entities" : qUnion(pocketSketchBodies)
                });
        reportFeatureInfo(context, id, pocketCount ~ " pockets; " ~
                roundToPrecision(100 * (1 - afterVolume / beforeVolume), 1) ~
                "% volume removed; symmetry " ~ (sx ? "X" : "") ~ (sy ? "Y" : "") ~
                ((!sx && !sy) ? "off" : "") ~ "; holes wrapped: " ~ wrappedHoles ~
                "; skipped base fragments: " ~ skipped ~
                "; adapted clipped-corner radii: " ~ reducedRadius ~
                ". Geometry checked; strength requires material and load validation.");
    });

// Onshape can classify tangent fillet seams as CONVEX. Convexity alone must
// NOT select them for another fillet: most pockets already contain sketch arcs.
function cornerHasAngle(n0 is Vector, n1 is Vector) returns boolean
{
    return dot(n0, n1) < 1 - 1e-8;
}

function isSharpCorner(context is Context, edge is Query) returns boolean
{
    const faces = evaluateQuery(context, qAdjacent(edge, AdjacencyType.EDGE, EntityType.FACE));
    if (size(faces) != 2)
        return false;
    const n0 = evFaceNormalAtEdge(context, { "edge" : edge, "face" : faces[0], "parameter" : 0.5 });
    const n1 = evFaceNormalAtEdge(context, { "edge" : edge, "face" : faces[1], "parameter" : 0.5 });
    return cornerHasAngle(n0, n1);
}

function largestFirst(context is Context, bodies is array) returns array
{
    var pending = [];
    for (var b in bodies)
        pending = append(pending, { "body" : b, "volume" : evVolume(context, { "entities" : b }) });
    var out = [];
    while (size(pending) > 0)
    {
        var best = 0;
        var largest = -1 * meter^3;
        for (var i = 0; i < size(pending); i += 1)
        {
            const volume = pending[i].volume;
            if (volume > largest)
            {
                largest = volume;
                best = i;
            }
        }
        out = append(out, pending[best].body);
        var rest = [];
        for (var i = 0; i < size(pending); i += 1)
            if (i != best)
                rest = append(rest, pending[i]);
        pending = rest;
    }
    return out;
}

function hasInnerLoop(context is Context, body is Query, normal is Vector) returns boolean
{
    const caps = evaluateQuery(context, qParallelPlanes(qOwnedByBody(body, EntityType.FACE), normal));
    if (size(caps) == 0)
        return true;
    const allEdges = qAdjacent(caps[0], AdjacencyType.EDGE, EntityType.EDGE);
    const edgeList = evaluateQuery(context, allEdges);
    if (size(edgeList) == 0)
        return true;
    var connected = edgeList[0];
    var count = 1;
    for (var pass = 0; pass < size(edgeList); pass += 1)
    {
        const vertices = qAdjacent(connected, AdjacencyType.VERTEX, EntityType.VERTEX);
        connected = qUnion([connected, qIntersection([
                        allEdges, qAdjacent(vertices, AdjacencyType.VERTEX, EntityType.EDGE)])]);
        const nextCount = size(evaluateQuery(context, connected));
        if (nextCount == count)
            break;
        count = nextCount;
    }
    return count != size(edgeList);
}

function offsetMask(context is Context, id is Id, args is map) returns boolean
{
    opOffsetFace(context, id, args);
    return true;
}

function roundTool(context is Context, id is Id, args is map) returns boolean
{
    opFillet(context, id, args);
    return true;
}

function matchesMirror(context is Context, id is Id, body is Query, mirror is Transform, depth is ValueWithUnits) returns boolean
{
    opPattern(context, id + "copy", { "entities" : body, "transforms" : [mirror], "instanceNames" : ["test"] });
    const copy = qCreatedBy(id + "copy", EntityType.BODY);
    opBoolean(context, id + "difference", { "targets" : copy, "tools" : body,
                "operationType" : BooleanOperationType.SUBTRACTION, "keepTools" : true });
    const remainder = qUnion([copy, qCreatedBy(id + "difference", EntityType.BODY)]);
    const fragments = qSubtraction(remainder, body);
    var mismatch = 0 * meter^2;
    if (size(evaluateQuery(context, fragments)) > 0)
    {
        mismatch = evVolume(context, { "entities" : fragments }) / depth;
        opDeleteBodies(context, id + "cleanup", { "entities" : fragments });
    }
    // Reflection preserves area, so one-sided difference suffices. Twice this
    // value equals symmetric difference, matching the simulator's 0.0001 mm^2.
    return mismatch <= 0.00005 * millimeter^2;
}

function seedOrbit(p is Vector, lo is Vector, hi is Vector, sx is boolean, sy is boolean) returns array
{
    var out = [p];
    if (sx)
        out = append(out, vector(lo[0] + hi[0] - p[0], p[1]));
    if (sy)
    {
        const existing = out;
        for (var q in existing)
            out = append(out, vector(q[0], lo[1] + hi[1] - q[1]));
    }
    return out;
}

function makeSeeds(lo is Vector, hi is Vector, spacing is number, seed is number, sx is boolean, sy is boolean) returns array
{
    const mult = (sx ? 2 : 1) * (sy ? 2 : 1);
    const count = max(mult, ceil((hi[0]-lo[0])*(hi[1]-lo[1])/(spacing*spacing)/mult)*mult);
    if (count > 500)
        throw regenError("More than 500 seeds. Increase cell spacing for this face.", ["cellSize"]);
    var seeds = [];
    // Compute the modulus: the large literal was evaluated as -1 in live FS.
    var state = seed;
    const xmin = sx ? (lo[0]+hi[0])/2 : lo[0];
    const ymin = sy ? (lo[1]+hi[1])/2 : lo[1];
    for (var i = 0; i < count / mult; i += 1)
    {
        var best = [];
        var bestScore = -1;
        for (var trial = 0; trial < 12; trial += 1)
        {
            state = (state * 48271) % (2^31 - 1);
            const x = xmin + (hi[0]-xmin) * state / (2^31 - 1);
            state = (state * 48271) % (2^31 - 1);
            const y = ymin + (hi[1]-ymin) * state / (2^31 - 1);
            const candidates = seedOrbit(vector(x,y),lo,hi,sx,sy);
            var score = dot(hi-lo,hi-lo);
            for (var k = 0; k < size(candidates); k += 1)
            {
                for (var q in seeds)
                    score = min(score, dot(candidates[k]-q,candidates[k]-q));
                for (var j = 0; j < k; j += 1)
                    score = min(score, dot(candidates[k]-candidates[j],candidates[k]-candidates[j]));
            }
            if (score > bestScore)
            {
                bestScore = score;
                best = candidates;
            }
        }
        for (var p in best)
            seeds = append(seeds,p);
    }
    return seeds;
}

function clip(poly is array, m is Vector, n is Vector) returns array
{
    var out = [];
    for (var k = 0; k < size(poly); k += 1)
    {
        const a = poly[k];
        const b = poly[(k+1)%size(poly)];
        const da = dot(a-m,n);
        const db = dot(b-m,n);
        if (da <= 0)
            out = append(out,a);
        if ((da <= 0) != (db <= 0))
            out = append(out,a+(b-a)*da/(da-db));
    }
    return out;
}

function reachSquared(poly is array, s is Vector) returns number
{
    var r = 0;
    for (var p in poly)
        r = max(r,dot(p-s,p-s));
    return r;
}

function cellPolygon(seeds is array, index is number, lo is Vector, hi is Vector) returns array
{
    var p = [lo,vector(hi[0],lo[1]),hi,vector(lo[0],hi[1])];
    const s = seeds[index];
    var reach = reachSquared(p,s);
    for (var j = 0; j < size(seeds); j += 1)
    {
        const d = seeds[j]-s;
        if (j == index || dot(d,d) > 4*reach)
            continue;
        p = clip(p,(seeds[j]+s)/2,d);
        if (size(p) < 3)
            return [];
        reach = reachSquared(p,s);
    }
    return p;
}

function area(p is array) returns number
{
    var a = 0;
    for (var i = 0; i < size(p); i += 1)
    {
        const q = p[(i+1)%size(p)];
        a += p[i][0]*q[1]-q[0]*p[i][1];
    }
    return abs(a)/2;
}

function centroid(p is array) returns Vector
{
    var a = 0;
    var c = vector(0,0);
    for (var i = 0; i < size(p); i += 1)
    {
        const q = p[(i+1)%size(p)];
        const cr = p[i][0]*q[1]-q[0]*p[i][1];
        a += cr;
        c += (p[i]+q)*cr;
    }
    if (abs(a) < 1e-18)
        throw regenError("Degenerate seed cell. Try a different seed.", ["seed"]);
    return c/(3*a);
}

function insetPolygon(p is array, d is number) returns array
{
    var out = p;
    for (var i = 0; i < size(p); i += 1)
    {
        const e = p[(i+1)%size(p)]-p[i];
        if (norm(e) < 1e-10)
            continue;
        const inward = vector(-e[1],e[0])/norm(e);
        out = clip(out,p[i]+d*inward,-inward);
        if (size(out)<3)
            return [];
    }
    return out;
}

function cleanPolygon(p is array) returns array
{
    var out = [];
    for (var q in p)
        if (size(out)==0 || norm(q-out[size(out)-1])>1e-9)
            out = append(out,q);
    if (size(out)>1 && norm(out[0]-out[size(out)-1])<=1e-9)
        out = subArray(out,0,size(out)-1);
    var cleaned = [];
    for (var i = 0; i < size(out); i += 1)
    {
        const a = out[i]-out[(i+size(out)-1)%size(out)];
        const b = out[(i+1)%size(out)]-out[i];
        if (abs(a[0]*b[1]-a[1]*b[0])>1e-10*norm(a)*norm(b))
            cleaned = append(cleaned,out[i]);
    }
    return cleaned;
}

// Solve each closed pocket independently. Shared-sketch region generation
// collapsed 12 profiles into one plate-sized region in the reported document.
// Validate the solved geometry against the analytic convex rounded profile.
function pocketRegion(context is Context, id is Id, fp is Plane, p is array, radius is number) returns Query
{
    var sk = newSketchOnPlane(context, id, { "sketchPlane" : fp });
    drawRounded(sk, "p", p, radius);
    skSolve(sk);
    const regions = evaluateQuery(context, qSketchRegion(id));
    if (size(regions) != 1)
        throw regenError("Pocket sketch " ~ id ~ " produced " ~ size(regions) ~
                " regions; expected exactly one closed profile. No cuts were made.");
    const region = regions[0];
    const expectedArea = roundedProfileArea(p, radius) * meter^2;
    const actualArea = evArea(context, { "entities" : region });
    if (abs(actualArea - expectedArea) > max(0.001 * millimeter^2, expectedArea * 1e-6))
        throw regenError("Pocket sketch " ~ id ~ " area mismatch. Expected / actual mm^2: " ~
                roundToPrecision(expectedArea / millimeter^2, 3) ~ " / " ~
                roundToPrecision(actualArea / millimeter^2, 3) ~ ". No cuts were made.");
    const bounds = roundedProfileBounds(p, radius);
    const actualBox = evBox3d(context, { "topology" : region, "cSys" : coordSystem(fp), "tight" : true });
    const actualLo = vector(actualBox.minCorner[0], actualBox.minCorner[1]) / meter;
    const actualHi = vector(actualBox.maxCorner[0], actualBox.maxCorner[1]) / meter;
    if (norm(actualLo - bounds[0]) > 2e-6 || norm(actualHi - bounds[1]) > 2e-6)
        throw regenError("Pocket sketch " ~ id ~ " bounds do not match its intended profile. No cuts were made.");
    return region;
}

function roundedProfileArea(p is array, radius is number) returns number
{
    var perimeter = 0;
    for (var i = 0; i < size(p); i += 1)
        perimeter += norm(p[(i + 1) % size(p)] - p[i]);
    return area(p) + radius * perimeter + PI * radius^2;
}

function roundedProfileBounds(p is array, radius is number) returns array
{
    var lo = p[0];
    var hi = p[0];
    for (var v in p)
    {
        lo = vector(min(lo[0], v[0]), min(lo[1], v[1]));
        hi = vector(max(hi[0], v[0]), max(hi[1], v[1]));
    }
    return [lo - vector(radius, radius), hi + vector(radius, radius)];
}

function drawRounded(sk, prefix is string, p is array, radius is number)
{
    var normals = [];
    for (var i = 0; i < size(p); i += 1)
    {
        const e = p[(i+1)%size(p)]-p[i];
        normals = append(normals,vector(e[1],-e[0])/norm(e));
    }
    for (var i = 0; i < size(p); i += 1)
    {
        const b = p[(i+1)%size(p)];
        const n0 = normals[i];
        const n1 = normals[(i+1)%size(p)];
        skLineSegment(sk,prefix ~ "l" ~ i,{
                    "start" : (p[i]+radius*n0)*meter, "end" : (b+radius*n0)*meter });
        if (radius > 0)
            skArc(sk,prefix ~ "a" ~ i,{
                        "start" : (b+radius*n0)*meter,
                        "mid" : (b+radius*normalize(n0+n1))*meter,
                        "end" : (b+radius*n1)*meter });
    }
}

// Centers of the face's inner loops (holes and slots), in the pattern plane, sorted
// so the layout doesn't depend on edge order. The exterior loop is the one whose
// box is the whole face's box. Exact clearance still comes from the CAD mask.
function holeCenters(context is Context, face is Query, cs is CoordSystem, lo is Vector, hi is Vector) returns array
{
    const all = qAdjacent(face, AdjacencyType.EDGE, EntityType.EDGE);
    var remaining = all;
    var centers = [];
    while (size(evaluateQuery(context, remaining)) > 0)
    {
        var loop = evaluateQuery(context, remaining)[0];
        var count = 0;
        while (size(evaluateQuery(context, loop)) > count)
        {
            count = size(evaluateQuery(context, loop));
            loop = qUnion([loop, qIntersection([all, qAdjacent(loop, AdjacencyType.VERTEX, EntityType.EDGE)])]);
        }
        const bb = evBox3d(context, { "topology" : loop, "cSys" : cs, "tight" : true });
        const a = vector(bb.minCorner[0], bb.minCorner[1]) / meter;
        const b = vector(bb.maxCorner[0], bb.maxCorner[1]) / meter;
        if (norm(a-lo) + norm(b-hi) > 1e-7)
            centers = append(centers, (a+b)/2);
        remaining = qSubtraction(remaining, loop);
    }
    return sortPoints(centers);
}

function sortPoints(points is array) returns array
{
    var out = [];
    for (var p in points)
    {
        var next = [];
        var inserted = false;
        for (var q in out)
        {
            if (!inserted && (p[0] < q[0] || (p[0] == q[0] && p[1] < q[1])))
            {
                next = append(next, p);
                inserted = true;
            }
            next = append(next, q);
        }
        if (!inserted)
            next = append(next, p);
        out = next;
    }
    return out;
}

// Strictly inside a counterclockwise convex polygon.
function insideConvex(p is array, h is Vector) returns boolean
{
    for (var i = 0; i < size(p); i += 1)
    {
        const e = p[(i+1)%size(p)] - p[i];
        const d = h - p[i];
        if (e[0]*d[1] - e[1]*d[0] <= 1e-12)
            return false;
    }
    return true;
}

// Splits a counterclockwise convex cell into three convex wedges meeting at h, along
// lines to three of its corners chosen as evenly around h as possible.
function wedges(p is array, h is Vector) returns array
{
    const n = size(p);
    if (n < 3)
        return [p];
    var ang = [];
    for (var v in p)
        ang = append(ang, atan2(v[1]-h[1], v[0]-h[0]) / radian);
    var best = [];
    var bestGap = 2 * PI;
    for (var a = 0; a < n; a += 1)
        for (var b = a + 1; b < n; b += 1)
            for (var c = b + 1; c < n; c += 1)
            {
                const g1 = ccwAngle(ang[a], ang[b]);
                const g2 = ccwAngle(ang[b], ang[c]);
                const g3 = 2 * PI - g1 - g2;
                const g = max(g1, max(g2, g3));
                if (g < bestGap - 1e-9)
                {
                    bestGap = g;
                    best = [a, b, c];
                }
            }
    if (size(best) != 3 || bestGap >= PI - 1e-6)
        return [p];
    var out = [];
    for (var k = 0; k < 3; k += 1)
    {
        const s = best[k];
        const e = best[(k+1)%3];
        var w = [h];
        var j = s;
        while (true)
        {
            w = append(w, p[j]);
            if (j == e)
                break;
            j = (j + 1) % n;
        }
        out = append(out, w);
    }
    return out;
}

function ccwAngle(from is number, to is number) returns number
{
    var d = to - from;
    while (d < 0)
        d += 2 * PI;
    while (d >= 2 * PI)
        d -= 2 * PI;
    return d;
}

// Seeds ON a mirror axis (onXAxis: the vertical line x = middle, else the horizontal
// line y = middle), one per cell length, each in its own stretch of the axis and as
// far as possible from the seeds already placed. Returned as orbits under the other
// mirror (otherMirror), so a straddling cell is mirrored there like any other.
function axisSeeds(lo is Vector, hi is Vector, spacing is number, seed is number, onXAxis is boolean, otherMirror is boolean, existing is array) returns array
{
    const mid = (lo + hi) / 2;
    const axis = onXAxis ? 1 : 0;   // the coordinate that varies along the axis
    const t0 = otherMirror ? mid[axis] : lo[axis];
    const t1 = hi[axis];
    const n = max(1, floor((t1 - t0) / spacing));
    var state = (seed * 7919 + 97) % (2^31 - 1);
    var placed = existing;
    var out = [];
    for (var k = 0; k < n; k += 1)
    {
        var best = [];
        var bestScore = -1;
        for (var trial = 0; trial < 12; trial += 1)
        {
            state = (state * 48271) % (2^31 - 1);
            const t = t0 + (t1 - t0) * (k + 0.2 + 0.6 * state / (2^31 - 1)) / n;
            const p = onXAxis ? vector(mid[0], t) : vector(t, mid[1]);
            const candidates = onXAxis ? seedOrbit(p, lo, hi, false, otherMirror) : seedOrbit(p, lo, hi, otherMirror, false);
            var score = dot(hi-lo,hi-lo);
            for (var c in candidates)
                for (var q in placed)
                    score = min(score, dot(c-q,c-q));
            if (score > bestScore)
            {
                bestScore = score;
                best = candidates;
            }
        }
        out = concatenateArrays([out, best]);
        placed = concatenateArrays([placed, best]);
    }
    return out;
}
