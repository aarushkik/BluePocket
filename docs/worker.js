import { test, compare } from './strength.js';
let plate = null;
onmessage = ({ data }) => {
  if (data.plate) plate = data.plate;
  if (!data.setup) return;
  try {
    const r = test(plate, data.setup); postMessage({ id: data.id, r });
    if (r.error) return;
    const c = compare(plate, data.setup, data.setup.holes); // the same without pockets, a moment later
    postMessage({ id: data.id, solid: c && !c.error ? { top: c.top, area: c.area } : null });
  } catch (e) { postMessage({ id: data.id, r: { error: 'This plate could not be worked out. Check that the outline is closed and nothing in it overlaps.' } }); }
};
