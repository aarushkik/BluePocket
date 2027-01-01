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

1. In a Part Studio, click **Add custom features** in the toolbar (a plus in a dashed square).
2. Search for **BluePocket**, or paste this link: `https://cad.onshape.com/documents/f75acc29c75fc9644e59e87b`
3. Open the BluePocket result and click the **BluePocket** feature. It's now in your toolbar.

You can also [open the document](https://cad.onshape.com/documents/f75acc29c75fc9644e59e87b) to click through an example of every pattern. You need to be signed in to Onshape.

### Or install it from this repo

1. In your Onshape document, click the plus at the bottom left and choose **Create Feature Studio**.
2. Paste in everything from [BluePocket.fs](BluePocket.fs) and click **Commit**.
3. In a Part Studio of the same document, BluePocket is now in the custom features list.

## Options

| Option | What it does |
| --- | --- |
| Pattern | Hexagons, Triangles, Isogrid, Voronoi, Squares, Diamonds, Spokes, Round holes, Frame |
| Pocket size | How far apart the pockets are. Bigger means fewer, larger pockets |
| Struts | Light 3 mm, Standard 5 mm, Heavy 8 mm, or Custom widths, border and corner radius. The ring around each hole is as thick as a strut, unless you set your own under Custom |
| Depth | Through the plate, through the whole part, or a set depth |

The rest is tucked away in three groups:

- **More struts:** struts per hole, struts from hole to hole, your own struts from sketch lines and arcs, and sketch areas to keep solid.
- **Layout:** try several layouts and keep the lightest, symmetry, rotation, and options for Voronoi, Spokes and Round holes.
- **Limits:** the smallest pocket worth cutting, and which holes count as large cutouts.

![Strut options](docs/struts.svg)

Good to know:

- **Triangles** runs struts from hole to hole, into the corners and to the holes along the edges. In tight or odd spots a pocket may get a fourth side, if a plain triangle would leave a lot of solid. **Isogrid** is an even grid of triangles.
- If the plate is symmetric, the pockets are too.
- Near edges, corners and holes the pattern adapts: a cell too small to cut is given to its neighbors, and leftover solid spots get their own pocket if one fits.
- **Round holes** along an edge become smooth rounded shapes that follow it. Turn off **Fit holes to edges** under Layout to keep every hole a circle.
- If the pocket size is too small for your struts and corners, BluePocket raises it to one that works and tells you.
- Every inside corner is at least the corner radius, so set it to your end mill's radius or more.
- BluePocket only sees holes that reach the face you pick. If a hole is wider on one side (a countersink), pick that side.
- **Pocketing makes a part weaker.** Check anything that carries a load with the strength page below.

## Strength check

See where a plate gives way first, and at about what push.

**On the web:** [open the strength page](https://bluepocket-strength.vercel.app). It runs in your browser, so your plate never leaves your computer.

1. In Onshape, right-click the flat face of your plate and choose **Export as DXF/DWG**.
2. Drop the DXF on the page.
3. Click the holes that are bolted down. The page pushes on every other hole in every direction and marks the three weakest spots.
4. Drag the rhino to push on one hole from one side.

Type the push you expect to see if the plate is strong enough and how thick it should be. **Keep to compare** shows how much stronger or lighter your next version is, and **Save picture** makes an image for your notebook.

**Inside Onshape:** the same page also works as a panel next to your Part Studio. Click a flat face and it reads the outline, thickness and material by itself. It isn't in the Onshape App Store yet. [Guide](https://bluepocket-strength.vercel.app/guide.html), [what the store entry says](onshape/store/README.md).

The page is in the [docs](docs) folder. To run it on your own computer, use this and go to http://localhost:8000:

```bash
python3 -m http.server 8000 --directory docs
```

The panel also needs the small server in [api](api) and [server](server), which signs people in with Onshape and reads the face. It only reads and it stores nothing.

It's an estimate for flat plates of one thickness with one steady push, and it can be off by a fifth. It doesn't cover hits, bolts tearing out or thin struts buckling, so plan for at least twice the push you expect.

## Testing

All of BluePocket's geometry is plain math inside the FeatureScript, so the tests run the shipped code itself, not a copy.
A separate checker measures every result: strut width, border, hole rings, corner radius, no loose holes, no overlaps, symmetry.

The current version was run on 1,000,000 random plates (19.6 million pockets) with 0 mistakes. [Full results](results/million.md)

[onshape/BluePocketExamples.fs](onshape/BluePocketExamples.fs) builds 36 more test plates in Onshape itself: every pattern with light, standard and heavy struts,
plus drawn struts, solid areas, tubes, a tilted plate, square corners and both sides at once.

Run it yourself with Node 22 or newer. There is nothing to install.

```bash
node test/run.mjs 100000
```

```bash
node test/mutate.mjs
```

```bash
node test/strength.mjs
```

```bash
node test/onshape.mjs
```

The first command checks 100,000 random plates. The second breaks BluePocket on purpose in nine ways and makes sure the checker notices each one.
The third compares the strength page with textbook answers for bars, a round plate and a hole in a pulled strip.
The fourth checks the Onshape panel: signing in, reading a plate, and the advice it gives.

## License

[MIT](LICENSE)
