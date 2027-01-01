// The FeatureScript that reads plates, and what its answer means.
// It runs inside Onshape on a copy of the Part Studio and can't change anything.

// The answer is a list of short texts: P for each plate found, F for the one that is open, E for each of its edges.
export const SCRIPT = `
function(context is Context, queries)
{
    const planar = function(body) { return qGeometry(qOwnedByBody(body, EntityType.FACE), GeometryType.PLANE); };
    const digits = function(v) { return toString(round(v * 1000) / 1000); };
    const id = function(q) { return transientQueriesToStrings(evaluateQuery(context, q))[0]; };
    const label = function(body, kind) { const v = try silent(getProperty(context, { "entity" : body, "propertyType" : kind })); return v; };
    // The nearest sizeable face looking the other way: the back of the plate, or the inside of a tube.
    const thickness = function(body, face, fp, area)
    {
        var nearest = 0;
        var largest = 0;
        for (var f in evaluateQuery(context, qParallelPlanes(planar(body), fp.normal, true)))
        {
            const other = evPlane(context, { "face" : f });
            const gap = dot(fp.origin - other.origin, fp.normal) / millimeter;
            if (dot(other.normal, fp.normal) > 0 || gap < 0.05)
                continue;
            const size = evArea(context, { "entities" : f });
            if (size > 0.5 * area && (nearest == 0 || gap < nearest))
                nearest = gap;
            if (gap > largest)
                largest = gap;
        }
        return nearest > 0 ? nearest : largest;
    };
    var out = [];
    var open = queries.face is Query ? evaluateQuery(context, queries.face) : [];
    const asked = size(open) > 0;
    var biggest = 0;
    var count = 0;
    if (!asked)
    {
        for (var body in evaluateQuery(context, qBodyType(qEverything(EntityType.BODY), BodyType.SOLID)))
        {
            if (count >= 40)
                break;
            try silent
            {
                const face = evaluateQuery(context, qLargest(planar(body)))[0];
                const fp = evPlane(context, { "face" : face });
                const area = evArea(context, { "entities" : face });
                const thick = thickness(body, face, fp, area);
                const flat = area / millimeter ^ 2;
                const even = evVolume(context, { "entities" : body, "accuracy" : VolumeAccuracy.LOW }) / millimeter ^ 3 / (flat * thick);
                if (thick > 0 && thick < 26 && flat > 100 && thick * thick < 0.2 * flat && even > 0.6 && even < 1.5)
                {
                    count += 1;
                    const name = label(body, PropertyType.NAME);
                    out = append(out, "P|" ~ id(face) ~ "|" ~ digits(flat) ~ "|" ~ digits(thick) ~ "|" ~ (name is string ? name : ""));
                    if (flat > biggest)
                    {
                        biggest = flat;
                        open = [face];
                    }
                }
            }
        }
    }
    if (size(open) == 0)
        return out;
    const face = open[0];
    if (size(evaluateQuery(context, qGeometry(face, GeometryType.PLANE))) == 0)
        return append(out, "X|curved");
    const body = evaluateQuery(context, qBodyType(qOwnerBody(face), BodyType.SOLID));
    if (size(body) == 0)
        return append(out, "X|surface");
    var fp = evPlane(context, { "face" : face });
    // The same way up as in Onshape.
    var x = abs(fp.normal[2]) > 0.9 ? vector(1, 0, 0) : cross(vector(0, 0, 1), fp.normal);
    x = normalize(x - fp.normal * dot(x, fp.normal));
    fp = plane(fp.origin, fp.normal, x);
    const area = evArea(context, { "entities" : face });
    const thick = thickness(body[0], face, fp, area);
    if (thick <= 0)
        return append(out, "X|solid");
    const even = evVolume(context, { "entities" : body[0] }) / (area * thick * millimeter);
    const material = label(body[0], PropertyType.MATERIAL);
    const name = label(body[0], PropertyType.NAME);
    out = append(out, "F|" ~ id(face) ~ "|" ~ digits(thick) ~ "|" ~ digits(even) ~ "|" ~ (material is map ? digits(material.density / (gram / centimeter ^ 3)) : "0"));
    out = append(out, "M|" ~ (material is map ? material.name : ""));
    out = append(out, "N|" ~ (name is string ? name : ""));
    for (var edge in evaluateQuery(context, qAdjacent(face, AdjacencyType.EDGE, EntityType.EDGE)))
    {
        const curve = evCurveDefinition(context, { "edge" : edge, "returnBSplinesAsOther" : true });
        var pieces = 24;
        if (curve is Line)
            pieces = 1;
        else if (curve is Circle)
            pieces = max(4, ceil(evLength(context, { "entities" : edge }) / curve.radius / 0.1));
        var spots = [];
        for (var k = 0; k <= pieces; k += 1)
            spots = append(spots, k / pieces);
        var text = "E|";
        for (var line in evEdgeTangentLines(context, { "edge" : edge, "parameters" : spots }))
        {
            const p = worldToPlane(fp, line.origin) / millimeter;
            text = text ~ round(p[0] * 10000) ~ " " ~ round(p[1] * 10000) ~ " ";
        }
        out = append(out, text);
    }
    return out;
}`;

const rest = (s, n) => s.split('|').slice(n).join('|'); // a name may have the separator in it
export function plates(list) {
  if (!Array.isArray(list) || !list.every(s => typeof s === 'string')) return null;
  const found = { plates: [], open: null, problem: null };
  for (const s of list) {
    const f = s.split('|');
    if (f[0] === 'P') found.plates.push({ face: f[1], area: +f[2], thick: +f[3], name: rest(s, 4) });
    else if (f[0] === 'X') found.problem = f[1];
    else if (f[0] === 'F') found.open = { face: f[1], thick: +f[2], even: +f[3], density: +f[4], material: '', name: '', paths: [] };
    else if (f[0] === 'M') found.open.material = rest(s, 1);
    else if (f[0] === 'N') found.open.name = rest(s, 1);
    else if (f[0] === 'E') { const v = f[1].trim().split(/\s+/).map(Number), p = []; for (let i = 0; i + 1 < v.length; i += 2) p.push([v[i] / 10000, v[i + 1] / 10000]); if (p.some(q => !q.every(Number.isFinite))) return null; found.open.paths.push(p); }
  }
  return found;
}
