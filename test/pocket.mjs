// Runs the FeatureScript core on a test plate, the way the feature does.
export function pocket(C, plate) {
  const own = c => c.arc ? C.bpArc(c.cx, c.cy, c.r, c.a0, c.sw) : C.bpSeg(c.x0, c.y0, c.x1, c.y1);
  const o = { ...plate.o, center: plate.o.pickCenter };
  const face = C.bpPlate(plate.edges.map(own), plate.keeps.flat().map(own), plate.struts.map(own), o);
  if (face.error) return { error: face.error };
  const r = C.bpPockets(face, o);
  return { ...r, face };
}
