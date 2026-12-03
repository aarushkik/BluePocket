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
        annotation { "Name" : "Struts into holes", "Default" : true }
        definition.anchorHoles is boolean;
        if (definition.anchorHoles)
        {
            annotation { "Name" : "Struts per hole" }
            isInteger(definition.strutsPerHole, { (unitless) : [3, 3, 6] } as IntegerBoundSpec);
        }
        annotation { "Name" : "Wrap pockets around other holes", "Default" : true }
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
        // Seeds are kept as mirror orbits. kind: "both" = mirrored by every active
        // mirror; "x" = on the x-mirror axis (vertical middle line), only mirrored by
        // the other one; "y" = on the y-mirror axis; "none" = on both axes.
        const spacing = definition.cellSize / meter;
        const loops = (definition.anchorHoles || definition.splitAtHoles) ?
                holeLoops(context, definition.face, cs, lo, hi) : [];
        // Screw holes become Voronoi corners: struts run straight into their rings.
        const anchored = definition.anchorHoles ?
                anchorHoles(loops, lo, hi, spacing, definition.margin / meter, definition.strutsPerHole, definition.seed, sx, sy) :
                { "orbits" : [], "holes" : [] };
        var orbits = anchored.orbits;
        // Mirrored seed pairs put a cell edge exactly on each mirror axis: one long
        // straight rib. Seeds ON the axis (cells that straddle it) break that line up.
        if (sx)
            orbits = concatenateArrays([orbits, axisSeeds(lo, hi, spacing, definition.seed, true, sy, orbitPoints(orbits), anchored.holes)]);
        if (sy)
            orbits = concatenateArrays([orbits, axisSeeds(lo, hi, spacing, definition.seed + 1, false, sx, orbitPoints(orbits), anchored.holes)]);
        orbits = concatenateArrays([orbits, fillSeeds(lo, hi, spacing, definition.seed, sx, sy, orbitPoints(orbits), anchored.holes)]);
        const mid = (lo + hi) / 2;
        for (var pass = 0; pass < definition.relax; pass += 1)
        {
            const all = orbitPoints(orbits);
            var first = 0;
            var moved = [];
            for (var o in orbits)
            {
                var next = o;
                if (o.fixed != true)
                {
                    const polygon = cellPolygon(all, first, lo, hi);
                    if (size(polygon) >= 3)
                    {
                        var p = canonical((o.points[0] + centroid(polygon)) / 2, lo, hi, sx, sy);
                        if (o.kind == "x")
                            p = vector(mid[0], p[1]);
                        if (o.kind == "y")
                            p = vector(p[0], mid[1]);
                        // Never move a seed in among a hole's struts, or off its axis onto the other.
                        const crossed = (o.kind == "x" && sy && abs(p[1] - mid[1]) < 1e-4) ||
                                (o.kind == "y" && sx && abs(p[0] - mid[0]) < 1e-4);
                        if (!crossed && !nearAnchoredHole(p, anchored.holes))
                            next = { "points" : orbitOf(p, o.kind, lo, hi, sx, sy), "kind" : o.kind };
                    }
                }
                moved = append(moved, next);
                first += size(o.points);
            }
            orbits = moved;
        }
        const seeds = orbitPoints(orbits);
        var baseIndices = [];
        var kindAt = {};
        var start = 0;
        for (var o in orbits)
        {
            baseIndices = append(baseIndices, start);
            kindAt[start] = o.kind;
            start += size(o.points);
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
        // Holes that couldn't get struts (too close to another hole): if one lands inside
        // a cell, cut that cell into wedges around it instead of leaving it solid.
        var holes = [];
        if (definition.splitAtHoles)
            for (var l in loops)
                if (!nearAnchoredHole(l.center, anchored.holes))
                    holes = append(holes, l.center);
        for (var i in baseIndices)
        {
            var parts = [cellPolygon(seeds, i, lo, hi)];
            // Wedges in a straddling cell wouldn't be mirror images of each other.
            for (var h in (kindAt[i] != "both" ? [] : holes))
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

// The face's inner loops (holes and slots) in the pattern plane: center and half the
// larger box side, sorted so the layout doesn't depend on edge order. The exterior
// loop is the one whose box is the whole face's box. Clearance still comes from the CAD mask.
function holeLoops(context is Context, face is Query, cs is CoordSystem, lo is Vector, hi is Vector) returns array
{
    const all = qAdjacent(face, AdjacencyType.EDGE, EntityType.EDGE);
    var remaining = all;
    var centers = [];
    var radii = {};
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
        {
            const c = (a+b)/2;
            centers = append(centers, c);
            radii[size(centers) - 1] = max(b[0]-a[0], b[1]-a[1]) / 2;
        }
        remaining = qSubtraction(remaining, loop);
    }
    var out = [];
    for (var c in sortPoints(centers))
        for (var i = 0; i < size(centers); i += 1)
            if (norm(centers[i] - c) < 1e-12)
            {
                out = append(out, { "center" : c, "radius" : radii[i] });
                break;
            }
    return out;
}

// Struts into screw holes: k seeds evenly round each hole at the same distance R,
// every other seed kept farther away, so the hole is a corner shared by k cells and
// the ribs between them run straight into its ring. A hole whose struts would crowd
// another hole's is skipped (the wedge fallback handles it). Returns fixed orbits and
// the anchored holes (every mirror image) with their keep-out radius.
function anchorHoles(loops is array, lo is Vector, hi is Vector, spacing is number, margin is number, k is number,
        seed is number, sx is boolean, sy is boolean) returns map
{
    const mid = (lo + hi) / 2;
    var state = (seed * 104729 + 11) % (2^31 - 1);
    var holesAll = [];
    var pointsAll = [];
    var canon = [];
    var orbits = [];
    for (var l in loops)
    {
        const h = l.center;
        if ((sx && h[0] < mid[0] - 1e-7) || (sy && h[1] < mid[1] - 1e-7))
            continue; // mirror images come from the canonical hole
        const onX = sx && abs(h[0] - mid[0]) < 1e-7;
        const onY = sy && abs(h[1] - mid[1]) < 1e-7;
        const R = max(0.58 * spacing, 1.6 * (l.radius + margin));
        var n = k;
        if (onX && onY && n % 2 == 1)
            n += 1;
        const himg = uniquePoints(seedOrbit(h, lo, hi, sx, sy));
        // On a mirror axis the struts must be symmetric there: one fixed rotation.
        const trials = (onX || onY) ? 1 : 8;
        var best = [];
        var bestGap = -1;
        for (var trial = 0; trial < trials; trial += 1)
        {
            var theta0 = onX ? PI / 2 : 0;
            if (!onX && !onY)
            {
                state = (state * 48271) % (2^31 - 1);
                theta0 = 2 * PI * state / (2^31 - 1);
            }
            var pts = [];
            for (var j = 0; j < n; j += 1)
            {
                const t = theta0 + 2 * PI * j / n;
                pts = append(pts, h + R * vector(cos(t * radian), sin(t * radian)));
            }
            var ptsAll = [];
            for (var q in pts)
                ptsAll = concatenateArrays([ptsAll, uniquePoints(seedOrbit(q, lo, hi, sx, sy))]);
            var ok = true;
            // Holes in the border band (struts would leave the face) stay in the border.
            for (var q in pts)
                if (q[0] < lo[0] || q[0] > hi[0] || q[1] < lo[1] || q[1] > hi[1])
                    ok = false;
            // Each strut seed must be nearer its own hole than any other anchored hole...
            for (var q in ptsAll)
            {
                var near = 0;
                for (var c in himg)
                    if (norm(q - c) < 1.1 * R)
                        near += 1;
                for (var a in holesAll)
                    if (norm(q - a.center) < a.keep)
                        near += 2;
                if (near != 1)
                    ok = false;
            }
            // ...and no earlier strut seed may sit among this hole's struts.
            for (var q in pointsAll)
                for (var c in himg)
                    if (norm(q - c) < 1.1 * R)
                        ok = false;
            if (!ok)
                continue;
            var gap = spacing;
            for (var q in ptsAll)
                for (var e in pointsAll)
                    gap = min(gap, norm(q - e));
            if (gap > bestGap)
            {
                bestGap = gap;
                best = pts;
            }
        }
        // Strut seeds of neighbouring holes nearly touching would make a sliver cell.
        if (size(best) == 0 || bestGap < 0.45 * spacing)
            continue;
        for (var c in himg)
            holesAll = append(holesAll, { "center" : c, "keep" : 1.1 * R });
        for (var q in best)
        {
            pointsAll = concatenateArrays([pointsAll, uniquePoints(seedOrbit(q, lo, hi, sx, sy))]);
            const cq = canonical(q, lo, hi, sx, sy);
            var dup = false;
            for (var e in canon)
                if (norm(e - cq) < 1e-9)
                    dup = true;
            if (dup)
                continue;
            canon = append(canon, cq);
            const kind = kindOf(cq, lo, hi, sx, sy);
            orbits = append(orbits, { "points" : orbitOf(cq, kind, lo, hi, sx, sy), "kind" : kind, "fixed" : true });
        }
    }
    return { "orbits" : orbits, "holes" : holesAll };
}

// Seeds ON a mirror axis (onXAxis: the vertical middle line, else the horizontal one),
// one per cell length, each in its own stretch of the axis, as far as possible from the
// seeds already placed and never among a hole's struts.
function axisSeeds(lo is Vector, hi is Vector, spacing is number, seed is number, onXAxis is boolean, otherMirror is boolean,
        existing is array, holes is array) returns array
{
    const mid = (lo + hi) / 2;
    const axis = onXAxis ? 1 : 0;   // the coordinate that varies along the axis
    const t0 = otherMirror ? mid[axis] : lo[axis];
    const t1 = hi[axis];
    const n = max(1, floor((t1 - t0) / spacing));
    const kind = onXAxis ? "x" : "y";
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
            if (nearAnchoredHole(p, holes))
                continue;
            const candidates = orbitOf(p, kind, lo, hi, onXAxis ? false : otherMirror, onXAxis ? otherMirror : false);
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
        if (size(best) == 0)
            continue;
        out = append(out, { "points" : best, "kind" : kind });
        placed = concatenateArrays([placed, best]);
    }
    return out;
}

// The rest of the seeds: best-candidate random points in the base region, as many as
// make the whole face average one seed per spacing^2, never among a hole's struts.
function fillSeeds(lo is Vector, hi is Vector, spacing is number, seed is number, sx is boolean, sy is boolean,
        existing is array, holes is array) returns array
{
    const mult = (sx ? 2 : 1) * (sy ? 2 : 1);
    const target = (hi[0]-lo[0])*(hi[1]-lo[1])/(spacing*spacing);
    const count = max(0, ceil((target - size(existing)) / mult));
    if (count * mult + size(existing) > 500)
        throw regenError("More than 500 seeds. Increase cell spacing for this face.", ["cellSize"]);
    var state = seed;
    const xmin = sx ? (lo[0]+hi[0])/2 : lo[0];
    const ymin = sy ? (lo[1]+hi[1])/2 : lo[1];
    var placed = existing;
    var out = [];
    for (var i = 0; i < count; i += 1)
    {
        var best = [];
        var bestScore = -1;
        for (var trial = 0; trial < 12; trial += 1)
        {
            state = (state * 48271) % (2^31 - 1);
            const x = xmin + (hi[0]-xmin) * state / (2^31 - 1);
            state = (state * 48271) % (2^31 - 1);
            const y = ymin + (hi[1]-ymin) * state / (2^31 - 1);
            if (nearAnchoredHole(vector(x, y), holes))
                continue;
            const candidates = seedOrbit(vector(x,y),lo,hi,sx,sy);
            var score = dot(hi-lo,hi-lo);
            for (var k = 0; k < size(candidates); k += 1)
            {
                for (var q in placed)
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
        if (size(best) == 0)
            continue;
        out = append(out, { "points" : best, "kind" : "both" });
        placed = concatenateArrays([placed, best]);
    }
    return out;
}

function orbitPoints(orbits is array) returns array
{
    var out = [];
    for (var o in orbits)
        out = concatenateArrays([out, o.points]);
    return out;
}

function orbitOf(p is Vector, kind is string, lo is Vector, hi is Vector, sx is boolean, sy is boolean) returns array
{
    if (kind == "x")
        return seedOrbit(p, lo, hi, false, sy);
    if (kind == "y")
        return seedOrbit(p, lo, hi, sx, false);
    if (kind == "none")
        return [p];
    return seedOrbit(p, lo, hi, sx, sy);
}

// The mirror image on the base side (x, y at or past the middle), snapped onto an axis
// when it is within 0.1 um of it.
function canonical(p is Vector, lo is Vector, hi is Vector, sx is boolean, sy is boolean) returns Vector
{
    const mid = (lo + hi) / 2;
    var x = sx ? max(p[0], lo[0] + hi[0] - p[0]) : p[0];
    var y = sy ? max(p[1], lo[1] + hi[1] - p[1]) : p[1];
    if (sx && abs(x - mid[0]) < 1e-7)
        x = mid[0];
    if (sy && abs(y - mid[1]) < 1e-7)
        y = mid[1];
    return vector(x, y);
}

function kindOf(p is Vector, lo is Vector, hi is Vector, sx is boolean, sy is boolean) returns string
{
    const mid = (lo + hi) / 2;
    const onX = sx && abs(p[0] - mid[0]) < 1e-9;
    const onY = sy && abs(p[1] - mid[1]) < 1e-9;
    return (onX && onY) ? "none" : onX ? "x" : onY ? "y" : "both";
}

function uniquePoints(points is array) returns array
{
    var out = [];
    for (var p in points)
    {
        var dup = false;
        for (var q in out)
            if (norm(p - q) < 1e-9)
                dup = true;
        if (!dup)
            out = append(out, p);
    }
    return out;
}

function nearAnchoredHole(p is Vector, holes is array) returns boolean
{
    for (var h in holes)
        if (norm(p - h.center) < h.keep)
            return true;
    return false;
}
