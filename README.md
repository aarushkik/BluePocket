# BluePocket

Lightening pockets for flat plates in Onshape, in one feature. Pick a face, pick a pattern, done.
Holes, slots and edges are kept clear automatically.

![The nine patterns](docs/patterns.svg)

## Use it

1. Add BluePocket to your toolbar once (see below).
2. Click **BluePocket** and pick the flat face of your plate. You can pick several faces.
3. Choose a **Pattern**. That's all it needs. Change **Pocket size** or **Struts** if you want it lighter or stronger.

Add it after the holes and slots, so it can see them.

### Get it from Onshape

1. In a Part Studio, click the **Add custom features** button in the toolbar (a plus in a dashed square).
2. Under **Other documents**, paste this link into the search box: `https://cad.onshape.com/documents/f75acc29c75fc9644e59e87b`
3. Click **BluePocket** to add it to your toolbar.

You can also [open the document](https://cad.onshape.com/documents/f75acc29c75fc9644e59e87b) to see an example of every pattern.

### Or install it from this repo

1. In your Onshape document, click the plus at the bottom left and choose **Create Feature Studio**.
2. Paste in everything from [BluePocket.fs](BluePocket.fs) and click **Commit**.
3. In a Part Studio of the same document, BluePocket is now in the custom features list.

## Options

| Option | What it does |
| --- | --- |
| Pattern | Hexagons, Triangles, Isogrid, Voronoi, Squares, Diamonds, Spokes, Round holes, Frame |
| Pocket size | How far apart the pockets are. Bigger means fewer, larger pockets |
| Struts | Light 3 mm, Standard 5 mm, Heavy 8 mm, or Custom widths, border, hole ring and corner radius |
| Depth | Through the plate, through the whole part, or a set depth |

The rest is tucked away in three groups:

- **More struts:** struts per hole, struts from hole to hole, your own struts from sketch lines and arcs, and sketch areas to keep solid.
- **Layout:** try several layouts and keep the lightest, symmetry, rotation, and options for Voronoi, Spokes and Round holes.
- **Limits:** the smallest pocket worth cutting, and which holes count as large cutouts.

![Strut options](docs/struts.svg)

Good to know:

- **Triangles** runs struts from hole to hole. **Isogrid** is an even grid of triangles.
- If the plate is symmetric, the pockets are too.
- Near edges, corners and holes the pattern adapts: a cell too small to cut is given to its neighbors, and leftover solid spots get their own pocket if one fits.
- **Round holes** along an edge become smooth rounded shapes that follow it. Turn off **Fit holes to edges** under Layout to keep every hole a circle.
- If the pocket size is too small for your struts and corners, BluePocket raises it to one that works and tells you.
- Every inside corner is at least the corner radius, so set it to your end mill's radius or more.
- BluePocket only sees holes that reach the face you pick. If a hole is wider on one side (a countersink), pick that side.
- **It doesn't check strength.** Pocketing makes a part weaker, so check anything that carries a load.

## Testing

All of BluePocket's geometry is plain math inside the FeatureScript, so the tests run the shipped code itself, not a copy.
A separate checker measures every result: strut width, border, hole rings, corner radius, no loose holes, no overlaps, symmetry.

<!-- results -->

It was also run in Onshape itself on 36 plates: every pattern with light, standard and heavy struts, plus drawn struts, solid areas, tubes,
a tilted plate, square corners and both sides at once. The script for those is [onshape/BluePocketExamples.fs](onshape/BluePocketExamples.fs).

Run it yourself with Node 22 or newer. There is nothing to install.

```bash
node test/run.mjs 100000
```

```bash
node test/mutate.mjs
```

The first command checks 100,000 random plates. The second breaks BluePocket on purpose in nine ways and makes sure the checker notices each one.

## License

[MIT](LICENSE)
