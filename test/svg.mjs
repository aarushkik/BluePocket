// Draws plates as SVG.
const f = v => +v.toFixed(3);
export function pathOf(loop, sy = -1) {
  let d = `M${f(loop[0].x0)} ${f(sy * loop[0].y0)}`;
  for (const c of loop) {
    if (!c.arc) { d += `L${f(c.x1)} ${f(sy * c.y1)}`; continue; }
    const parts = Math.abs(c.sw) > 5 ? 2 : 1;
    for (let k = 1; k <= parts; k++) {
      const a = c.a0 + c.sw * k / parts;
      d += `A${f(c.r)} ${f(c.r)} 0 ${Math.abs(c.sw) / parts > Math.PI ? 1 : 0} ${(c.sw > 0) === (sy > 0) ? 1 : 0} ${f(c.cx + c.r * Math.cos(a))} ${f(sy * (c.cy + c.r * Math.sin(a)))}`;
    }
  }
  return d + 'Z';
}
export function plateSvg(loops, pockets, { x = 0, y = 0, scale = 1, fill = '#2f6fde', label = '', box } = {}) {
  const d = [...loops.map(l => pathOf(l)), ...pockets.map(p => pathOf(p.curves))].join('');
  const t = label ? `<text x="${(box[0] + box[2]) / 2}" y="${-box[1] + 14}" font-family="Helvetica, Arial, sans-serif" font-size="9" text-anchor="middle" fill="#445">${label}</text>` : '';
  return `<g transform="translate(${x} ${y}) scale(${scale})"><path fill-rule="evenodd" fill="${fill}" d="${d}"/>${t}</g>`;
}
