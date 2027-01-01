// The page as a panel inside Onshape: signs in, reads the plate that is picked, and follows what is clicked.
import { join, onePlate } from './dxf.js';
import { MATERIALS, materialFor } from './materials.js';

const SAYS = {
  setup: ['BluePocket is being set up.', 'Signing in to Onshape is not switched on yet. Try again later.'],
  address: ['Open BluePocket from a Part Studio.', 'Click its icon in the bar on the right side of Onshape.'],
  closed: ["Onshape didn't let BluePocket read this document.", "You may not have access to it, or your company decides which apps may read its documents."],
  limit: ['Onshape has stopped answering apps for this account.', 'The yearly number of requests is used up. You can still export the face as a DXF and open it on the BluePocket website.'],
  unreachable: ["Onshape isn't answering right now.", 'Check your connection, then click Read again.'],
  unreadable: ["Onshape's answer couldn't be read.", 'Click Read again. If it keeps happening, tell us under Help.'],
  broken: ['Something went wrong on our side.', 'Click Read again. If it keeps happening, tell us under Help.'],
  busy: ['Onshape is busy.', 'Wait a minute, then click Read again.'],
  curved: ['That face is curved.', 'Click the flat face of a plate.'], surface: ['That is a surface, not a solid part.', 'Click the flat face of a plate.'], solid: ['That part has no flat back side.', 'Click the flat face of a plate.'],
  none: ['There is no flat plate here yet.', 'Make a plate with a few round holes, then click Read again. You can also click any flat face in Onshape.'],
};
const shelf = { get: (s, k) => { try { return s.getItem(k); } catch { return null; } }, set: (s, k, v) => { try { v === null ? s.removeItem(k) : s.setItem(k, v); } catch { /* the browser keeps nothing: sign in each time */ } } };

// The last face that was clicked, from Onshape's message about what is selected.
export const picked = m => (Array.isArray(m?.selections) ? m.selections : []).filter(s => s && s.entityType === 'FACE' && typeof s.selectionId === 'string').at(-1)?.selectionId ?? null;
// The loops of a face: the outline first, then everything cut out of it.
export function loopsOf(paths) {
  const loops = join(paths); if (!loops.length || loops.gap > 0.5) return null;
  return onePlate(loops);
}

export function start({ $, load, say, clear }) {
  const q = new URLSearchParams(location.search), back = new URLSearchParams(location.hash.slice(1)), keys = ['server', 'documentId', 'workspaceOrVersion', 'workspaceId', 'elementId', 'configuration', 'companyId'];
  const where = Object.fromEntries(keys.map(k => [k, q.get(k) || ''])); where.server ||= 'https://cad.onshape.com';
  const trusted = /^https:\/\/[a-z0-9-]+\.onshape\.com$/.test(where.server), base = { documentId: where.documentId, workspaceId: where.workspaceId, elementId: where.elementId };
  const post = (messageName, more = {}) => { if (trusted && parent !== window) parent.postMessage({ ...base, messageName, ...more }, where.server); };
  let pass = shelf.get(localStorage, 'bluepocket-pass'), plates = [], face = '', ask = 0, stop = null, soon = 0, last = 0;
  document.body.classList.add('panel'); document.querySelectorAll('.web').forEach(e => { e.hidden = true; }); document.querySelectorAll('.cad').forEach(e => { e.hidden = false; });

  // ---- Signing in
  const keep = v => { pass = v; shelf.set(localStorage, 'bluepocket-pass', v); };
  const gate = (a, b) => { $('gate').hidden = false; $('main').hidden = true; $('reread').hidden = true; $('gatehead').textContent = a; $('gatetext').textContent = b; };
  const enter = () => { $('gate').hidden = true; $('main').hidden = false; $('reread').hidden = false; };
  const signin = () => {
    const once = [...crypto.getRandomValues(new Uint8Array(24))].map(b => b.toString(16).padStart(2, '0')).join(''); shelf.set(sessionStorage, 'bluepocket-once', once); shelf.set(sessionStorage, 'bluepocket-tried', String(Date.now()));
    location.assign('/api/login?' + new URLSearchParams([...Object.entries(where).filter(([, v]) => v), ['once', once]]));
  };
  // Someone who signed in before is signed in again without asking, but only once a minute, so that it can't go round in circles.
  const again = () => { const was = pass; keep(null); if (was && Date.now() - (+shelf.get(sessionStorage, 'bluepocket-tried') || 0) > 60000) signin(); else gate('Sign in to start', 'BluePocket needs to read the plate that is open. It can only look: it never changes your document and keeps no copy.'); };
  $('signin').onclick = signin;
  $('signout').onclick = () => { keep(null); gate('You are signed out', 'This browser has forgotten your sign-in. To also take back the permission, open My account in Onshape, then Applications.'); };
  if (location.hash) {
    const once = shelf.get(sessionStorage, 'bluepocket-once'); history.replaceState(null, '', location.pathname + location.search);
    if (back.get('pass') && once && back.get('once') === once) keep(back.get('pass')); // only a sign-in that started in this very tab counts
    shelf.set(sessionStorage, 'bluepocket-once', null);
  }

  // ---- Reading a plate
  const rest = ms => new Promise(r => setTimeout(r, ms));
  async function fetchPlate(want) {
    for (let turn = 0; ; turn++) {
      const r = await fetch('/api/plate', { method: 'POST', headers: { 'Content-Type': 'application/json', Authorization: 'Bearer ' + pass }, body: JSON.stringify({ ...where, face: want }), signal: stop.signal }), body = await r.json().catch(() => ({ error: 'broken' }));
      if (body.pass) keep(body.pass);
      if (body.error !== 'busy' || turn === 2) return body;
      const wait = Math.min(60, +r.headers.get('Retry-After') || 5 * (turn + 1)); say('Onshape is busy.', `Trying again in ${wait} seconds.`); await rest(1000 * wait); if (stop.signal.aborted) throw new DOMException('', 'AbortError');
    }
  }
  async function open(want, name) {
    if (!pass) { again(); return; }
    enter(); stop?.abort(); stop = new AbortController(); const mine = ++ask; $('reread').disabled = true; $('stage').classList.add('busy'); say('Reading the plate from Onshape…', '');
    let b; try { b = await fetchPlate(want); } catch (e) { if (e.name === 'AbortError') return; b = { error: 'unreachable' }; }
    if (mine !== ask) return;
    $('reread').disabled = false; $('stage').classList.remove('busy');
    if (b.error === 'signin') { again(); return; }
    if (b.error) { clear(); say(...(SAYS[b.error] || SAYS.broken)); return; }
    if (b.plates.length) { plates = b.plates.sort((x, y) => y.area - x.area); const other = name && b.open && b.open.name !== name && plates.find(p => p.name === name); if (other) { open(other.face); return; } }
    show(b);
  }
  function show({ open: o, problem }) {
    const list = plates.map((p, i) => { const e = new Option(p.name || `Plate ${i + 1}`, p.face); return e; });
    if (!o) { $('plate').replaceChildren(...list); clear(); face = ''; say(...SAYS[problem || 'none']); return; }
    const at = plates.find(p => p.face === o.face) || (o.name && plates.find(p => p.name === o.name)); face = o.face; if (!at) list.unshift(new Option(o.name || 'The face you clicked', o.face)); $('plate').replaceChildren(...list); $('plate').value = at ? at.face : o.face;
    const loops = loopsOf(o.paths); if (!loops) { clear(); say('The outline of this face has gaps.', 'Click the flat face of a plate.'); return; }
    const inch = $('thickunit').value === 'in'; $('thick').value = +(inch ? o.thick / 25.4 : o.thick).toFixed(inch ? 4 : 2);
    const means = materialFor(o.material), notes = [];
    if (means) $('material').value = means; else if (o.material) notes.push(`Onshape says ${o.material}, which isn't in the list. Pick the closest one.`); else notes.push(`No material is set in Onshape, so this uses ${$('material').selectedOptions[0].text}.`);
    if (means && o.density && Math.abs(o.density / MATERIALS[means][3] - 1) > 0.15) notes.push(`Onshape has a different weight for ${o.material}: ${o.density.toFixed(2)} g per cubic cm.`);
    if (o.even < 0.97) notes.push(`Some of this plate is thinner than ${o.thick} mm, so the real part is weaker than this.`); else if (o.even > 1.03) notes.push(`Some of this part sticks out or sits lower. Only the flat face you see here is counted, ${o.thick} mm thick.`);
    $('own').hidden = $('material').value !== 'own'; $('note').textContent = notes.join(' '); $('note').hidden = !notes.length;
    load(loops, o.name || 'Plate');
  }
  $('plate').onchange = e => { e.stopPropagation(); const f = $('plate').value; post('requestSelectionHighlight', { messageId: 'bluepocket-' + Date.now(), selections: [{ selectionType: 'ENTITY', selectionId: f, entityType: 'FACE' }] }); open(f); };
  $('reread').onclick = () => { const o = $('plate').selectedOptions[0]; open('', o && plates.some(p => p.name && p.name === o.text) ? o.text : ''); };

  // ---- Messages from Onshape
  addEventListener('message', e => {
    if (!trusted || e.origin !== where.server || e.source !== parent || e.data?.messageName !== 'SELECTION') return;
    const f = picked(e.data); if (!f || f === face) return; clearTimeout(soon); soon = setTimeout(() => { if (pass && $('gate').hidden) open(f); }, 350);
  });
  post('applicationInit');
  addEventListener('pointerdown', () => { if (Date.now() - last > 60000) { last = Date.now(); post('keepAlive'); } }); // working in the panel counts as working in Onshape
  if (back.get('denied')) gate('BluePocket may not read your plate', 'You chose not to allow it. Without that it has nothing to test. You can still use the website with a DXF.');
  else if (back.get('failed')) gate("Signing in didn't work", 'Onshape did not finish the sign-in. Try once more.');
  else if (pass) open(''); else gate('See where your plate breaks first', 'BluePocket needs to read the plate that is open. It can only look: it never changes your document and keeps no copy.');
}
