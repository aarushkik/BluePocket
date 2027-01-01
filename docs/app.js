import { readDXF, round } from './dxf.js';
import { MATERIALS, GROUPS, lengthOf } from './materials.js';
import { advise, versus } from './advice.js';

const $ = id => document.getElementById(id), NS = 'http://www.w3.org/2000/svg', still = matchMedia('(prefers-reduced-motion: reduce)');
const el = (tag, attrs = {}, kids = []) => { const e = document.createElementNS(NS, tag); for (const k in attrs) e.setAttribute(k, attrs[k]); e.append(...kids); return e; };
const worker = new Worker(new URL('worker.js', import.meta.url), { type: 'module' });
let plate = null, held = [], push = { hole: 0, angle: -Math.PI / 2 }, result = null, count = 0, ask = 0, text = null, name = '', bend = 0, kept = null;
const every = () => document.forms.form.every.value === 'all', side = () => document.forms.form.side.value === 'across';

// ---- Plates
for (const g in GROUPS) { const o = document.createElement('optgroup'); o.label = g; o.append(...GROUPS[g].map(m => new Option(m))); $('material').append(o); }
$('material').append(new Option('Your own numbers', 'own'));
const inside = new URLSearchParams(location.search).has('documentId'), demos = inside ? {} : await (await fetch('demo.json')).json();
for (const d in demos) { const l = document.createElement('label'), i = document.createElement('input'), s = document.createElement('span'); i.type = 'radio'; i.name = 'demo'; i.value = d; s.textContent = d; l.append(i, s); $('demos').append(l); i.onchange = () => { text = null; load(demos[d], d); }; }

function load(loops, title) {
  const old = plate && plate.holes.length > 1 ? { box: plate.box, held: held.map(i => plate.holes.find(c => c.i === i)), push: plate.holes.find(c => c.i === push.hole), angle: push.angle } : null;
  const x = loops[0].map(p => p[0]), y = loops[0].map(p => p[1]), box = [Math.min(...x), Math.min(...y), Math.max(...x), Math.max(...y)], w = box[2] - box[0], h = box[3] - box[1];
  let holes = loops.map((l, i) => { const c = i && round(l); return c ? { ...c, i } : null; }).filter(Boolean);
  // Many large circles of one size are pockets, not holes for bolts.
  const same = r => holes.filter(c => Math.abs(c.r - r) < 0.05).length; holes = holes.filter(c => c.r < 5 || same(c.r) < 7);
  // The drawn outline has a point every few mm, so that it can bend.
  const fine = loops.map(l => l.flatMap((p, i) => { const q = l[(i + 1) % l.length], n = Math.max(1, Math.ceil(Math.hypot(q[0] - p[0], q[1] - p[1]) / (0.012 * (w + h)))); return Array.from({ length: n }, (_, k) => [p[0] + (q[0] - p[0]) * k / n, p[1] + (q[1] - p[1]) * k / n]); }));
  name = title; plate = { id: ++count, loops, fine, holes, box }; result = null; bend = 0;
  if (holes.length < 2) { draw(); $('size').textContent = ''; say('This plate needs at least two round holes: one to bolt down and one to push on.', ''); return; }
  // Start with the two bottom corners bolted down.
  const to = (px, py) => holes.slice().sort((a, b) => Math.hypot(a.x - px, a.y - py) - Math.hypot(b.x - px, b.y - py))[0];
  held = [...new Set([to(box[0], box[1]).i, to(box[2], box[1]).i])]; if (held.length === holes.length) held.pop();
  // A new version of the same plate keeps its bolts and its push, so the two can be compared.
  const same2 = c => c && holes.find(d => Math.hypot(d.x - box[0] - c.x + old.box[0], d.y - box[1] - c.y + old.box[1]) < 0.3 && Math.abs(d.r - c.r) < 0.3), stay = old && Math.abs(w - old.box[2] + old.box[0]) < 0.3 && Math.abs(h - old.box[3] + old.box[1]) < 0.3 && old.held.length && old.held.every(same2) && same2(old.push);
  if (stay) held = old.held.map(c => same2(c).i);
  const free = holes.filter(c => !held.includes(c.i)), far = free.sort((a, b) => b.y - a.y || a.x - b.x)[0]; push = stay ? { hole: stay.i, angle: old.angle } : { hole: far.i, angle: -Math.PI / 2 };
  $('size').textContent = `${title}, ${w.toFixed(0)} by ${h.toFixed(0)} mm`; $('unitrow').hidden = !text;
  worker.postMessage({ plate: { id: plate.id, loops } }); draw(); solve();
}
function read() {
  try { const r = readDXF(text, +$('unit').value); load(r.loops, name); document.querySelectorAll('[name=demo]').forEach(i => { i.checked = false; }); }
  catch (e) { say(e.message, 'The plate below is still the last one.'); }
}
async function take(file) {
  if (!file) return;
  if (!/\.dxf$/i.test(file.name)) { say(`${file.name} isn't a DXF. In Onshape, right-click the flat face and export it as DXF.`, ''); return; }
  name = file.name.replace(/\.dxf$/i, ''); text = await file.text();
  try { $('unit').value = readDXF(text).scale === 25.4 ? '25.4' : '1'; } catch { /* read() says what is wrong */ }
  read();
}
$('open').onclick = () => $('file').click(); $('file').onchange = e => { take(e.target.files[0]); e.target.value = ''; }; $('unit').onchange = read;
let deep = 0; addEventListener('dragover', e => e.preventDefault());
addEventListener('dragenter', e => { e.preventDefault(); deep++; $('stage').classList.add('over'); }); addEventListener('dragleave', () => { if (--deep <= 0) { deep = 0; $('stage').classList.remove('over'); } });
addEventListener('drop', e => { e.preventDefault(); deep = 0; $('stage').classList.remove('over'); take(e.dataTransfer.files[0]); });

// ---- Working it out
const own = id => Math.max(0.001, parseFloat($(id).value) || 0), mat = () => $('material').value === 'own' ? [1000 * own('ownE'), 0.35, own('ownS'), own('ownD')] : MATERIALS[$('material').value];
const thick = () => Math.min(25, Math.max(0.5, lengthOf($('thick').value, $('thickunit').value) ?? 3)), need = () => (parseFloat($('need').value) || 0) * +$('needunit').value;
let busy = false, waiting = false;
function solve() {
  if (!plate || plate.holes.length < 2) return;
  hint(); if (!result) say('Pushing on the plate…', ''); if (busy) { waiting = true; return; }
  if (!held.length) { result = null; draw(); say('Bolt down at least one hole, so the plate has something to push against.', ''); return; }
  busy = true; $('stage').classList.add('busy');
  worker.postMessage({ id: ++ask, setup: { held: [...held].sort((a, b) => a - b), push, every: every(), side: side(), nu: mat()[1], t: thick(), holes: plate.holes.map(c => c.i) } });
}
worker.onmessage = ({ data }) => {
  if ('solid' in data) { if (data.id === ask && result) { result.solid = data.solid; tell(); } return; }
  busy = false; if (waiting) { waiting = false; solve(); return; }
  $('stage').classList.remove('busy'); if (data.r.error) { result = null; draw(); say(data.r.error, ''); return; }
  result = data.r; result.for = plate.id; if (every()) push = { hole: result.worst.hole, angle: result.worst.angle };
  upload(); tell(); draw(); charge();
};
const say = (a, b) => { $('answer').textContent = a; $('more').textContent = b; $('verdict').hidden = $('versus').hidden = true; $('keep').disabled = $('save').disabled = true; };
const nice = v => { const d = 10 ** Math.max(0, Math.floor(Math.log10(v)) - 1); return (Math.round(v / d) * d).toLocaleString('en-US'); };
function tell() {
  const [E, , limit, heavy] = mat(), t = thick(), force = limit / result.top, grams = a => a * t * heavy / 1000, far = result.moves * force / E;
  $('answer').innerHTML = `Gives way first at <b>1</b>, at a push of about <b>${nice(force)} N</b>`;
  const parts = [`Like ${nice(force / 9.81)} kg (${nice(force / 4.448)} lb) hanging from one bolt. The hole has moved ${far < 0.1 ? 'less than 0.1' : far.toFixed(1)} mm by then.`];
  if (far > t && side()) parts[0] = `Like ${nice(force / 9.81)} kg (${nice(force / 4.448)} lb) on one bolt. It bends a lot first, about ${far.toFixed(0)} mm, so this is a rough number.`;
  if (result.solid) parts.push(`${nice(grams(result.area))} g. Without pockets it would hold ${nice(limit / result.solid.top)} N and weigh ${nice(grams(result.solid.area))} g.`); else parts.push(`${nice(grams(result.area))} g.`);
  $('more').textContent = parts.join(' ');
  const v = advise({ force, need: need(), t, side: side() }); $('verdict').hidden = !v; if (v) { $('verdict').dataset.level = v.level; $('verdict').textContent = v.text; }
  now = { name, force, grams: grams(result.area), way: side() + ' ' + every() }; $('versus').hidden = !kept; if (kept) $('versus').textContent = `${versus(kept, now)} (${nice(kept.force)} N, ${nice(kept.grams)} g).`; $('keep').disabled = $('save').disabled = false;
}
let now = null;
$('keep').onclick = () => { if (!now) return; kept = now; $('keep').textContent = 'Keep this one instead'; tell(); };
function hint() { $('pushhint').textContent = every() ? 'Tries every free hole and direction, and shows the worst of them all.' : side() ? 'Drag the rhino to another hole.' : 'Drag the rhino around the hole to turn the push, or onto another hole.'; }

// ---- The picture
const gl = $('gl').getContext('webgl', { antialias: true, alpha: true, premultipliedAlpha: true }), svg = $('over'); let prog, buf, idx, n = 0, view = { k: 1, x: 0, y: 0 };
if (gl) {
  const sh = (t, s) => { const o = gl.createShader(t); gl.shaderSource(o, s); gl.compileShader(o); return o; }; prog = gl.createProgram();
  gl.attachShader(prog, sh(gl.VERTEX_SHADER, 'attribute vec2 p;attribute vec2 d;attribute float s;uniform vec4 v;uniform float a;varying float f;void main(){vec2 q=p+d*a;f=s;gl_Position=vec4(q.x*v.x+v.z,q.y*v.y+v.w,0.,1.);}'));
  gl.attachShader(prog, sh(gl.FRAGMENT_SHADER, 'precision mediump float;varying float f;vec3 c(float r,float g,float b){return vec3(r,g,b)/255.;}void main(){float t=clamp(f,0.,1.);vec3 q=t<.22?mix(c(181.,207.,250.),c(223.,230.,230.),t/.22):t<.42?mix(c(223.,230.,230.),c(255.,227.,154.),(t-.22)/.2):t<.7?mix(c(255.,227.,154.),c(255.,154.,74.),(t-.42)/.28):mix(c(255.,154.,74.),c(217.,47.,63.),(t-.7)/.3);gl_FragColor=vec4(q,1.);}'));
  gl.linkProgram(prog); buf = gl.createBuffer(); idx = gl.createBuffer(); gl.getExtension('OES_element_index_uint');
}
let grow = 0, partner = [];
function upload() {
  const { pts, tris, stress, shift, top } = result, size = Math.hypot(plate.box[2] - plate.box[0], plate.box[3] - plate.box[1]);
  let most = 0; if (shift) for (let i = 0; i < pts.length; i++) most = Math.max(most, Math.hypot(shift[2 * i], shift[2 * i + 1])); grow = most ? 0.035 * size / most : 0;
  // The outline follows the closest point of the mesh.
  const cell = 4 * result.h, map = new Map(), key = (x, y) => Math.floor(x / cell) + ',' + Math.floor(y / cell); pts.forEach((p, i) => { const k = key(...p); if (!map.has(k)) map.set(k, []); map.get(k).push(i); });
  partner = plate.fine.map(l => l.map(p => { let b = 0, d = Infinity; for (let i = -1; i < 2; i++) for (let j = -1; j < 2; j++) for (const q of map.get(key(p[0] + i * cell, p[1] + j * cell)) || []) { const e = Math.hypot(pts[q][0] - p[0], pts[q][1] - p[1]); if (e < d) { d = e; b = q; } } return b; }));
  if (!gl) return;
  const v = new Float32Array(pts.length * 5); pts.forEach((p, i) => { v.set([p[0], p[1], shift ? shift[2 * i] * grow : 0, shift ? shift[2 * i + 1] * grow : 0, (stress[i] / top) ** 0.6], 5 * i); }); // stretched a little, so the path of the load shows too
  gl.bindBuffer(gl.ARRAY_BUFFER, buf); gl.bufferData(gl.ARRAY_BUFFER, v, gl.STATIC_DRAW); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, idx); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, new Uint32Array(tris.flat()), gl.STATIC_DRAW); n = tris.length * 3;
}
const X = x => view.x + x * view.k, Y = y => view.y - y * view.k;
const path = moved => plate.fine.map((l, i) => 'M' + l.map((p, j) => { let [x, y] = p; if (moved && result?.shift) { const q = partner[i][j]; x += result.shift[2 * q] * grow * bend; y += result.shift[2 * q + 1] * grow * bend; } return X(x).toFixed(1) + ' ' + Y(y).toFixed(1); }).join('L') + 'Z').join('');
function paint() { // colors and outline only
  const c = $('gl'), W = c.clientWidth, H = c.clientHeight, r = devicePixelRatio || 1;
  if (gl) {
    if (c.width !== Math.round(W * r) || c.height !== Math.round(H * r)) { c.width = Math.round(W * r); c.height = Math.round(H * r); } gl.viewport(0, 0, c.width, c.height); gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT);
    if (result && result.for === plate.id && n) {
      gl.useProgram(prog); gl.bindBuffer(gl.ARRAY_BUFFER, buf); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, idx);
      [['p', 2, 0], ['d', 2, 8], ['s', 1, 16]].forEach(([k, s, o]) => { const a = gl.getAttribLocation(prog, k); gl.enableVertexAttribArray(a); gl.vertexAttribPointer(a, s, gl.FLOAT, false, 20, o); });
      gl.uniform4f(gl.getUniformLocation(prog, 'v'), 2 * view.k / W, 2 * view.k / H, 2 * view.x / W - 1, 1 - 2 * view.y / H); gl.uniform1f(gl.getUniformLocation(prog, 'a'), bend); gl.drawElements(gl.TRIANGLES, n, gl.UNSIGNED_INT, 0);
    }
  }
  svg.querySelector('.rim')?.setAttribute('d', path(true));
  const moved = result && result.for === plate.id && result.shift; // holes and numbers go along with the plate
  svg.querySelectorAll('[data-node]').forEach(e => { const q = e.dataset.node, f = moved ? grow * bend * view.k : 0; e.setAttribute('transform', `translate(${f * (moved ? result.shift[2 * q] : 0)} ${-f * (moved ? result.shift[2 * q + 1] : 0)})`); });
  place();
}
function draw() {
  if (!plate) return;
  const W = svg.clientWidth, H = svg.clientHeight, [a, b, c, d] = plate.box, pad = Math.min(84, W * 0.09), k = Math.min((W - 2 * pad) / (c - a), (H - 2 * Math.min(pad, 70)) / (d - b)); view = { k, x: W / 2 - k * (a + c) / 2, y: H / 2 + k * (b + d) / 2 };
  const parts = [el('path', { class: 'rim' })], mode = document.forms.form.tool.value;
  for (const h of plate.holes) {
    const on = held.includes(h.i), hit = el('circle', { class: 'hit', cx: X(h.x), cy: Y(h.y), r: Math.max(h.r * k, 15), tabindex: 0, role: 'button', 'aria-label': `Hole ${plate.holes.indexOf(h) + 1}, ${on ? 'bolted down' : 'free'}. ${mode === 'bolt' ? (on ? 'Free it' : 'Bolt it down') : 'Push on it'}` });
    hit.onclick = () => use(h.i); hit.onkeydown = e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); use(h.i); } }; const node = result && result.for === plate.id ? { 'data-node': partner[h.i][0] } : {};
    // The head of the bolt: what happens under it isn't counted.
    if (on || (!every() && h.i === push.hole)) parts.push(el('circle', { class: 'head', cx: X(h.x), cy: Y(h.y), r: (h.r + 2 + (result ? 0.9 * result.h : 0)) * k, 'pointer-events': 'none', ...node }));
    parts.push(hit, el('circle', { class: 'hole' + (on ? ' held' : ''), cx: X(h.x), cy: Y(h.y), r: Math.max(h.r * k, 3), 'pointer-events': 'none', ...node }));
  }
  if (result && result.for === plate.id) {
    // Each number sits beside its spot, clear of the rhino, the holes and the other numbers.
    const at = plate.holes.find(c => c.i === push.hole), flat = !side(), away = [[X(at.x) - (flat ? 60 * Math.cos(push.angle) : 0), Y(at.y) + (flat ? 60 * Math.sin(push.angle) : -30), 46], ...plate.holes.map(c => [X(c.x), Y(c.y), Math.max(c.r * k, 3) + 14]), ...result.spots.map(s => [X(s.x), Y(s.y), 20])];
    result.spots.forEach((s, i) => {
      const x = X(s.x), y = Y(s.y); let best = null;
      for (let j = 0; j < 32; j++) {
        const a = j * Math.PI / 8, d = j < 16 ? 30 : 48, px = x + d * Math.cos(a), py = y + d * Math.sin(a); let bad = d / 60 + (py > y ? 0.1 : 0);
        for (const [u, v, r] of away) bad += Math.max(0, r - Math.hypot(px - u, py - v)); bad += 9 * (Math.max(0, 16 - px) + Math.max(0, 16 - py) + Math.max(0, px - W + 16) + Math.max(0, py - H + 16));
        if (!best || bad < best.bad) best = { bad, px, py };
      }
      const { px, py } = best; away.push([px, py, 27]);
      parts.push(el('g', { class: 'spot', 'data-node': s.n }, [el('line', { x1: x, y1: y, x2: px, y2: py }), el('circle', { cx: x, cy: y, r: 5 }), el('circle', { cx: px, cy: py, r: 12 }), Object.assign(el('text', { x: px, y: py + 0.5 }), { textContent: i + 1 })]));
    });
  }
  if (plate.holes.length > 1 && held.length) { const g = el('g', { id: 'rhino' }, [el('image', { href: 'rhino.svg', width: 62, height: 44, x: -31, y: -24 })]); g.onpointerdown = grab; parts.push(el('path', { class: 'arrow' }), g); }
  svg.replaceChildren(...parts); paint();
}
// Puts the rhino behind the hole it pushes on.
function place() {
  const g = svg.querySelector('#rhino'), h = plate?.holes.find(c => c.i === push.hole); if (!g || !h) return;
  const flat = !side(), c = Math.cos(push.angle), s = -Math.sin(push.angle), x = X(h.x), y = Y(h.y), r = Math.max(h.r * view.k, 3), run = 10 * bend;
  if (flat) {
    const d = r + 58 - run, tip = r + 4 - run; g.setAttribute('transform', `translate(${x - c * d} ${y - s * d}) ` + (c < -1e-6 ? `scale(-1 1) rotate(${-Math.atan2(s, c) * 180 / Math.PI + 180})` : `rotate(${Math.atan2(s, c) * 180 / Math.PI})`));
    const px = x - c * tip, py = y - s * tip, bx = px - c * 16, by = py - s * 16; svg.querySelector('.arrow').setAttribute('d', `M${bx} ${by}L${px} ${py}M${px - c * 8 - s * 6} ${py - s * 8 + c * 6}L${px} ${py}L${px - c * 8 + s * 6} ${py - s * 8 - c * 6}`);
  } else { g.setAttribute('transform', `translate(${x} ${y - r - 24 + run})`); svg.querySelector('.arrow').setAttribute('d', `M${x - r - 4} ${y}a${r + 4} ${r + 4} 0 1 0 ${2 * r + 8} 0a${r + 4} ${r + 4} 0 1 0 ${-2 * r - 8} 0`); }
}
let frame = 0;
function charge() { // the rhino runs in, the plate gives (drawn much larger than it is), and springs back
  cancelAnimationFrame(frame); if (still.matches) { bend = 0; paint(); return; } const from = performance.now();
  const step = now => { const t = Math.min(1, (now - from) / 1500); bend = t < 0.3 ? Math.sin(t / 0.3 * Math.PI / 2) : t < 0.55 ? 1 : Math.exp(-(t - 0.55) * 9) * Math.cos((t - 0.55) * 26) * (1 - t) / 0.45; if (t === 1) bend = 0; paint(); if (t < 1) frame = requestAnimationFrame(step); };
  frame = requestAnimationFrame(step);
}
$('again').onclick = () => result && charge();

// ---- Hands on the plate
const one = () => { document.forms.form.every.value = 'one'; };
function use(i) {
  if (document.forms.form.tool.value === 'push') { held = held.filter(h => h !== i); push = { ...push, hole: i }; one(); }
  else if (held.includes(i)) held = held.filter(h => h !== i);
  else { if (plate.holes.length - held.length < 2) return; held = [...held, i]; if (push.hole === i) push = { ...push, hole: plate.holes.find(c => !held.includes(c.i)).i }; }
  cancelAnimationFrame(frame); bend = 0; draw(); solve();
}
function grab(e) {
  e.preventDefault(); const g = e.currentTarget, box = svg.getBoundingClientRect(); g.classList.add('drag'); one(); hint(); cancelAnimationFrame(frame); bend = 0;
  const move = e => {
    const x = e.clientX - box.left, y = e.clientY - box.top, near = plate.holes.filter(c => !held.includes(c.i) && Math.hypot(X(c.x) - x, Y(c.y) - y) < Math.max(22, c.r * view.k)).sort((a, b) => Math.hypot(X(a.x) - x, Y(a.y) - y) - Math.hypot(X(b.x) - x, Y(b.y) - y))[0];
    if (near && near.i !== push.hole) push = { ...push, hole: near.i }; else if (!near && !side()) { const h = plate.holes.find(c => c.i === push.hole); let a = Math.atan2(y - Y(h.y), X(h.x) - x); a = Math.round(a / (Math.PI / 36)) * Math.PI / 36; push = { ...push, angle: a }; }
    place();
  }, up = () => { removeEventListener('pointermove', move); removeEventListener('pointerup', up); removeEventListener('pointercancel', up); solve(); };
  addEventListener('pointermove', move); addEventListener('pointerup', up); addEventListener('pointercancel', up);
}
document.forms.form.addEventListener('submit', e => e.preventDefault());
document.forms.form.addEventListener('change', e => { if (['every', 'side'].includes(e.target.name)) solve(); else if (e.target.name === 'tool') draw(); else if (e.target.id === 'need' || e.target.id === 'needunit') { if (result) tell(); } else if (/^(material|thick|thickunit|own.)$/.test(e.target.id)) { $('own').hidden = $('material').value !== 'own'; const bad = lengthOf($('thick').value, $('thickunit').value) === null; $('thick').setAttribute('aria-invalid', bad); if (bad) say('That thickness is not a number.', 'Type it like 3, 0.125 or 1/8.'); else solve(); } });
new ResizeObserver(draw).observe($('stage'));

// ---- A picture to keep or to put in a notebook
$('save').onclick = async () => {
  if (!result) return; cancelAnimationFrame(frame); bend = 0; paint();
  const W = svg.clientWidth, H = svg.clientHeight, k = 2, pad = 28, out = document.createElement('canvas'), g = out.getContext('2d'); out.width = k * (W + 2 * pad); out.height = k * (H + 190);
  g.scale(k, k); g.fillStyle = '#fff'; g.fillRect(0, 0, out.width, out.height); if (gl) { paint(); g.drawImage($('gl'), pad, 150, W, H); }
  const copy = svg.cloneNode(true), rules = [...document.styleSheets].flatMap(s => [...s.cssRules]).map(r => r.cssText).join('\n').replaceAll(':root', 'svg'), style = document.createElementNS(NS, 'style'); style.textContent = rules; copy.prepend(style); copy.setAttribute('xmlns', NS); copy.setAttribute('width', W); copy.setAttribute('height', H);
  const face = 'data:image/svg+xml;base64,' + btoa(await (await fetch('rhino.svg')).text()); copy.querySelectorAll('image').forEach(i => i.setAttribute('href', face));
  const draw = (src, ...at) => new Promise(done => { const i = new Image(); i.onload = () => { g.drawImage(i, ...at); done(); }; i.onerror = done; i.src = src; });
  await draw(URL.createObjectURL(new Blob([new XMLSerializer().serializeToString(copy)], { type: 'image/svg+xml' })), pad, 150, W, H);
  const font = getComputedStyle(document.body).fontFamily, line = (text, size, weight, color, y) => { g.font = `${weight} ${size}px ${font}`; g.fillStyle = color; while (g.measureText(text).width > W && size > 9) g.font = `${weight} ${--size}px ${font}`; g.fillText(text, pad, y); };
  line($('answer').textContent, 26, 750, '#1c2f57', 46); line($('more').textContent, 14, 500, '#5a6c93', 72); line(`${$('size').textContent}, ${$('thick').value} ${$('thickunit').value} thick, ${$('material').selectedOptions[0].text}. ${held.length} bolted. Pushed ${side() ? 'from the side' : 'along the plate'}${every() ? ', worst hole and direction' : ''}.`, 14, 500, '#5a6c93', 94);
  if (!$('verdict').hidden) line($('verdict').textContent, 14, 700, '#1c2f57', 118); if (!$('versus').hidden) line($('versus').textContent, 14, 700, '#1c2f57', 138); line('BluePocket strength check. An estimate, it can be off by a fifth.', 11, 500, '#5a6c93', H + 176);
  out.toBlob(b => { const a = document.createElement('a'); a.href = URL.createObjectURL(b); a.download = `${name || 'plate'} strength.png`.replace(/[\\/:*?"<>|]/g, ' '); a.click(); setTimeout(() => URL.revokeObjectURL(a.href), 60000); });
};
if (inside) (await import('./onshape.js')).start({ $, load: (loops, title) => { text = null; load(loops, title); }, say, clear: () => { plate = result = null; n = 0; svg.replaceChildren(); paint(); } });
else { document.querySelector('[name=demo]').checked = true; load(demos[Object.keys(demos)[0]], Object.keys(demos)[0]); }
