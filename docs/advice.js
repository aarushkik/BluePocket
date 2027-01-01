// What the number means for someone who knows the push to expect, and how two plates compare.
const times = v => v >= 10 ? Math.round(v) : Math.floor(v * 10) / 10; // rounded down, to be on the safe side
const half = v => Math.ceil(v * 2 - 1e-9) / 2;

// force: what it holds (N), need: the push to expect (N), t: thickness (mm), side: pushed from the side?
export function advise({ force, need, t, side }) {
  if (!(need > 0) || !(force > 0)) return null;
  const ratio = force / need, thick = half(side ? t * Math.sqrt(2 / ratio) : 2 * t / ratio), possible = thick <= 25 && thick <= 3 * t; // twice as thick holds 2 times along the plate, 4 times from the side
  const more = possible ? `About ${thick} mm thick would hold twice the push.` : 'It needs wider struts, more bolts or a stronger material.';
  if (ratio < 1) return { level: 'bad', ratio, thick, text: `Too weak for the push you expect. ${more}` };
  if (ratio < 2) return { level: 'close', ratio, thick, text: `Holds only ${times(ratio)} times the push you expect. Aim for 2 or more. ${more}` };
  const lighter = ratio > 4 ? thick >= 1 && thick <= t - 0.5 ? ` You can make it lighter: ${thick} mm thick would still hold twice the push.` : ' You can make it lighter with bigger pockets or thinner struts.' : '';
  return { level: 'good', ratio, thick, text: `Holds ${times(ratio)} times the push you expect.${lighter}` };
}

// Each plate: { name, force (N), grams, way: how it is pushed }.
export function versus(kept, now) {
  if (kept.way !== now.way) return `You kept ${kept.name} with a different push, so they can't be compared.`;
  const part = (a, b, up, down) => { const p = Math.round(100 * (b / a - 1)); return p === 0 ? null : `${Math.abs(p)}% ${p > 0 ? up : down}`; };
  const said = [part(kept.force, now.force, 'stronger', 'weaker'), part(kept.grams, now.grams, 'heavier', 'lighter')].filter(Boolean);
  return said.length ? `${said.join(' and ')} than the one you kept` : 'The same strength and weight as the one you kept';
}
