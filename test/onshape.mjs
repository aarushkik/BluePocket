// Checks the Onshape app: signing in, reading a plate, and the advice it gives. A stand-in answers for Onshape. node test/onshape.mjs
import assert from 'node:assert/strict';
process.env.ONSHAPE_CLIENT_ID = 'made-up-id='; process.env.ONSHAPE_CLIENT_SECRET = 'made-up-secret'; process.env.BLUEPOCKET_SITE = 'https://bluepocket.test';
const { GET: login } = await import('../api/login.mjs'), { GET: callback } = await import('../api/callback.mjs'), { POST: plate } = await import('../api/plate.mjs');
const { open, seal } = await import('../server/seal.mjs'), { place, value } = await import('../server/onshape.mjs'), { plates } = await import('../server/script.mjs');
const { loopsOf, picked } = await import('../docs/onshape.js'), { MATERIALS, GROUPS, materialFor, lengthOf } = await import('../docs/materials.js'), { advise, versus } = await import('../docs/advice.js');
const { area, round } = await import('../docs/dxf.js');

let bad = 0, n = 0;
const check = async (name, fn) => { n++; try { await fn(); console.log('ok ', name); } catch (e) { bad++; console.log('BAD', name, '\n   ', String(e.message).split('\n').slice(0, 6).join('\n    ')); } };
const ids = { documentId: 'a'.repeat(24), workspaceId: 'b'.repeat(24), elementId: 'c'.repeat(24) }, where = { server: 'https://cad.onshape.com', workspaceOrVersion: 'w', ...ids }, once = 'x'.repeat(48);
const ask = (q, path = 'login') => new Request(`https://bluepocket.test/api/${path}?` + new URLSearchParams(q));

// ---- The stand-in
const wrap = list => ({ result: { btType: 'com.belmonttech.serialize.fsvalue.BTFSValueArray', value: list.map(v => ({ btType: 'com.belmonttech.serialize.fsvalue.BTFSValueString', value: v })) }, notices: [] });
const ring = (x, y, r) => 'E|' + Array.from({ length: 41 }, (_, i) => `${Math.round(1e4 * (x + r * Math.cos(i * Math.PI / 20)))} ${Math.round(1e4 * (y + r * Math.sin(i * Math.PI / 20)))}`).join(' ') + ' ';
const PLATE = ['P|JHD|6000|3|Arm | left', 'F|JHD|3|0.998|2.7', 'M|Aluminum - 6061', 'N|Arm | left', 'E|0 0 1000000 0 ', 'E|1000000 600000 1000000 0 ', 'E|1000000 600000 0 600000 ', 'E|0 0 0 600000 ', ring(10, 10, 2), ring(90, 10, 2), ring(50, 50, 2)];
let calls = [], answers = {};
const reply = (body, status = 200, headers = {}) => new Response(JSON.stringify(body), { status, headers });
globalThis.fetch = async (url, o = {}) => { url = String(url); calls.push({ url, ...o }); const a = url.includes('/oauth/token') ? answers.token : answers.read; const r = typeof a === 'function' ? a(url, o) : a; if (r instanceof Error) throw r; return r; };
const fresh = () => { calls = []; answers = { token: () => reply({ access_token: 'A1', refresh_token: 'R1', expires_in: 3600 }), read: () => reply(wrap(PLATE)) }; };
const pass = (more = {}) => seal('made-up-secret', 'pass', { a: 'A1', r: 'R1', x: Date.now() + 3e6, server: where.server, ...more });
const read = (body, p = pass()) => plate(new Request('https://bluepocket.test/api/plate', { method: 'POST', headers: p ? { Authorization: 'Bearer ' + p } : {}, body: typeof body === 'string' ? body : JSON.stringify(body) }));

// ---- Signing in
await check('signing in goes to Onshape, asks to read only, and comes back to this site', () => {
  const r = login(ask({ ...where, companyId: 'cad', once })), to = new URL(r.headers.get('location')); assert.equal(r.status, 302); assert.equal(to.origin + to.pathname, 'https://oauth.onshape.com/oauth/authorize');
  assert.equal(to.searchParams.get('scope'), 'OAuth2Read'); assert.equal(to.searchParams.get('redirect_uri'), 'https://bluepocket.test/api/callback'); assert.equal(to.searchParams.get('client_id'), 'made-up-id='); assert.equal(to.searchParams.get('company_id'), null); assert(!r.headers.get('location').includes('made-up-secret'));
});
await check('a company document signs in to that company', () => assert.equal(new URL(login(ask({ ...where, server: 'https://team.onshape.com', companyId: 'd'.repeat(24), once })).headers.get('location')).searchParams.get('company_id'), 'd'.repeat(24)));
await check('made-up addresses are refused', () => {
  for (const server of ['https://evil.com', 'http://cad.onshape.com', 'https://cad.onshape.com.evil.com', 'https://evil.com/.onshape.com', 'https://cad.onshape.com:444', 'https://a@b.onshape.com', 'https://cad.onshape.com/', 'https://cad.onshape.com\n']) assert.equal(place({ ...where, server }), null, server);
  for (const k of Object.keys(ids)) for (const v of ['', '../../x', 'A'.repeat(24), 'a'.repeat(25)]) assert.equal(place({ ...where, [k]: v }), null);
  assert.equal(place({ ...where, workspaceOrVersion: 'x' }), null); assert(place({ ...where, workspaceOrVersion: 'v' })); assert.equal(login(ask({ ...where, server: 'https://evil.com', once })).status, 400); assert.equal(login(ask(where)).status, 400);
});
await check('coming back brings a locked sign-in to the same place', async () => {
  fresh(); const state = new URL(login(ask({ ...where, configuration: 'Size=3+mm;x=1', once })).headers.get('location')).searchParams.get('state'), r = await callback(ask({ code: 'C1', state }, 'callback')), to = new URL(r.headers.get('location')), h = new URLSearchParams(to.hash.slice(1));
  assert.equal(to.origin, 'https://bluepocket.test'); assert.equal(to.searchParams.get('documentId'), ids.documentId); assert.equal(to.searchParams.get('configuration'), 'Size=3+mm;x=1'); assert.equal(h.get('once'), once); assert(!to.href.includes('A1') && !to.search.includes('pass'));
  const sent = calls[0].body; assert.equal(sent.get('grant_type'), 'authorization_code'); assert.equal(sent.get('code'), 'C1'); assert.equal(sent.get('redirect_uri'), 'https://bluepocket.test/api/callback'); assert.equal(open('made-up-secret', 'pass', h.get('pass')).a, 'A1');
});
await check('a changed, old or missing start is refused', async () => {
  fresh(); const old = seal('made-up-secret', 'state', { p: 'x=1', once, t: Date.now() - 16 * 60000 });
  for (const state of ['', 'abc', old, seal('other', 'state', { p: '', once, t: Date.now() }), pass()]) assert.equal((await callback(ask({ code: 'C', state }, 'callback'))).status, 400); assert.equal(calls.length, 0);
});
await check('saying no, and a failed sign-in, both explain themselves', async () => {
  fresh(); const state = seal('made-up-secret', 'state', { p: new URLSearchParams(where).toString(), once, t: Date.now() }); assert.match((await callback(ask({ error: 'access_denied', state }, 'callback'))).headers.get('location'), /#denied=1$/);
  answers.token = () => reply({}, 400); assert.match((await callback(ask({ code: 'C', state }, 'callback'))).headers.get('location'), /#failed=1$/);
});

// ---- Reading
await check('reads the plate that is open', async () => {
  fresh(); const r = await read({ ...where, configuration: 'L=1 mm', face: 'JHD' }), b = await r.json(); assert.equal(r.status, 200); assert.equal(b.open.thick, 3); assert.equal(b.open.name, 'Arm | left'); assert.equal(b.plates[0].name, 'Arm | left'); assert.equal(b.pass, null);
  const c = calls[0]; assert.equal(c.url, `https://cad.onshape.com/api/v10/partstudios/d/${ids.documentId}/w/${ids.workspaceId}/e/${ids.elementId}/featurescript?configuration=L%3D1+mm`); assert.equal(c.headers.Authorization, 'Bearer A1'); assert.deepEqual(JSON.parse(c.body).queries, [{ key: 'face', value: ['JHD'] }]);
  const loops = loopsOf(b.open.paths); assert.equal(loops.length, 4); assert(Math.abs(Math.abs(area(loops[0])) - 6000) < 0.01); assert(Math.abs(round(loops[1]).r - 2) < 0.02);
});
await check('a sign-in is never sent to another Onshape server, and a changed one is useless', async () => {
  fresh(); assert.equal((await read({ ...where, server: 'https://other.onshape.com' })).status, 401); const p = pass(), b = Buffer.from(p, 'base64url'); b[40] ^= 1; for (const q of [null, 'junk', '', b.toString('base64url'), seal('made-up-secret', 'state', { a: 'A1', server: where.server })]) assert.equal((await read(where, q)).status, 401); assert.equal(calls.length, 0);
});
await check('a bad question is refused before it is sent on', async () => { fresh(); for (const b of ['', '{', '[]', 'null', { ...where, documentId: 'x' }, { ...where, face: 'J"); x(' }, { ...where, face: 5 }, 'x'.repeat(10000)]) assert.equal((await read(b)).status, 400, JSON.stringify(b).slice(0, 40)); assert.equal(calls.length, 0); });
await check('an old sign-in is renewed first', async () => {
  fresh(); answers.token = () => reply({ access_token: 'A2', expires_in: 3600 }); const b = await (await read(where, pass({ x: Date.now() - 1 }))).json(); assert.equal(calls[0].body.get('refresh_token'), 'R1'); assert.equal(calls[1].headers.Authorization, 'Bearer A2'); const p = open('made-up-secret', 'pass', b.pass); assert.equal(p.a, 'A2'); assert.equal(p.r, 'R1'); assert.equal(p.server, where.server);
});
await check('a refused sign-in is renewed once, then asks to sign in again', async () => {
  fresh(); answers.read = (u, o) => o.headers.Authorization === 'Bearer A1' ? reply({}, 401) : reply(wrap(PLATE)); answers.token = () => reply({ access_token: 'A2', refresh_token: 'R2' }); assert.equal((await read(where)).status, 200);
  fresh(); answers.read = () => reply({}, 401); const r = await read(where); assert.equal(r.status, 401); assert.equal(calls.length, 3); fresh(); answers.read = () => reply({}, 401); answers.token = () => reply({}, 400); assert.equal((await (await read(where)).json()).error, 'signin'); // taken back in Onshape
});
await check('every kind of trouble has its own answer', async () => {
  for (const [a, error, status] of [[() => reply({}, 429, { 'retry-after': '7' }), 'busy', 429], [() => reply({}, 402), 'limit', 402], [() => reply({}, 403), 'closed', 403], [() => reply({}, 404), 'closed', 403], [() => reply({}, 500), 'unreachable', 502], [() => new TypeError('down'), 'unreachable', 502], [() => reply({ result: null, notices: [{}] }), 'unreadable', 502], [() => new Response('<html>'), 'unreadable', 502]]) { fresh(); answers.read = a; const r = await read(where); assert.equal(r.status, status, error); assert.equal((await r.json()).error, error); if (error === 'busy') assert.equal(r.headers.get('retry-after'), '7'); }
});
await check('without its keys the app says it is being set up', async () => { const k = process.env.ONSHAPE_CLIENT_SECRET; delete process.env.ONSHAPE_CLIENT_SECRET; assert.equal((await read(where)).status, 503); assert.equal(login(ask({ ...where, once })).status, 503); assert.equal((await callback(ask({ code: 'C', state: 'x' }, 'callback'))).status, 400); process.env.ONSHAPE_CLIENT_SECRET = k; });
await check("Onshape's two ways of wrapping values", () => {
  assert.deepEqual(value({ typeName: 'BTFSValueArray', message: { value: [{ typeName: 'BTFSValueString', message: { value: 'a' } }, { typeName: 'BTFSValueNumber', message: { value: 2 } }] } }), ['a', 2]); assert.deepEqual(value(wrap(['a', 'b']).result), ['a', 'b']);
  assert.deepEqual(value({ btType: 'BTFSValueMap', value: [{ key: { btType: 'BTFSValueString', value: 'k' }, value: { btType: 'BTFSValueNumber', value: 1 } }] }), { k: 1 });
});
await check('empty and curved picks', () => { assert.deepEqual(plates([]), { plates: [], open: null, problem: null }); assert.equal(plates(['X|curved']).problem, 'curved'); assert.equal(plates('x'), null); assert.equal(plates([1]), null); assert.equal(plates(['F|J|3|1|0', 'M|', 'N|', 'E|1 x ']), null); assert.equal(loopsOf([[[0, 0], [9, 0]]]), null); });
await check('the last face that was clicked counts', () => { const s = (entityType, selectionId) => ({ selectionType: 'ENTITY', entityType, selectionId }); assert.equal(picked({ selections: [s('FACE', 'JHD'), s('FACE', 'JHH'), s('EDGE', 'JX')] }), 'JHH'); for (const m of [undefined, {}, { selections: [] }, { selections: [null, s('EDGE', 'J')] }, { selections: 'x' }]) assert.equal(picked(m), null); });

// ---- Materials and advice
await check('every material has sensible numbers and a place in the list', () => { assert.deepEqual(Object.values(GROUPS).flat(), Object.keys(MATERIALS)); for (const [m, [E, nu, s, d]] of Object.entries(MATERIALS)) assert(E >= 900 && E < 220000 && nu > 0.1 && nu < 0.5 && s > 20 && s < 1000 && d > 0.5 && d < 9, m); });
await check('material names from Onshape', () => {
  for (const [a, b] of [['Aluminum - 6061', 'Aluminum 6061-T6'], ['6061-T6 (SS)', 'Aluminum 6061-T6'], ['Aluminum - 7075', 'Aluminum 7075-T6'], ['5052 Aluminum', 'Aluminum 5052-H32'], ['Aluminium', 'Aluminum 6061-T6'], ['Polycarbonate', 'Polycarbonate'], ['ABS', 'ABS, printed flat'], ['PLA', 'PLA, printed flat'], ['Acetal Resin', 'Delrin (acetal)'], ['Steel', 'Steel, mild'], ['Low Carbon Steel', 'Steel, mild'], ['Stainless Steel', 'Stainless steel 304'], ['AISI 304', 'Stainless steel 304'], ['Steel 4130', 'Steel 4130'], ['Carbon Fiber', 'Carbon fiber sheet, rough'], ['FR-4', 'G10 / FR4, rough'], ['Nylon 6/6', 'Nylon'], ['Acrylic (PMMA)', 'Acrylic'], ['Titanium', 'Titanium 6Al-4V'], ['Brass', null], ['', null], [undefined, null]]) assert.equal(materialFor(a), b, a);
});
await check('typed thicknesses', () => { for (const [a, u, b] of [['3', 'mm', 3], ['1/8', 'in', 3.175], ['1/8 in', 'mm', 3.175], ['0.125"', 'mm', 3.175], ['1 1/4', 'in', 31.75], ['3,2', 'mm', 3.2], ['.25', 'in', 6.35], ['3 mm', 'in', 3], ['', 'mm', null], ['abc', 'mm', null], ['0', 'mm', null], ['1/0', 'in', null], ['-3', 'mm', null], ['3 4', 'mm', null]]) { const g = lengthOf(a, u); assert(b === null ? g === null : Math.abs(g - b) < 1e-9, `${a} ${u}: ${g}`); } });
await check('advice on thickness really gives twice the push', () => {
  for (const side of [false, true]) for (const ratio of [0.4, 0.9, 1.3, 1.99, 2, 3, 5, 9, 30]) { const t = 3, a = advise({ force: 100 * ratio, need: 100, t, side }), then = ratio * (a.thick / t) ** (side ? 2 : 1); assert(then >= 2 - 1e-9, `${ratio} ${side}: ${then}`); assert.equal(a.level, ratio < 1 ? 'bad' : ratio < 2 ? 'close' : 'good'); }
  assert.equal(advise({ force: 100, need: 0, t: 3 }), null); assert.match(advise({ force: 199.9, need: 100, t: 3 }).text, /only 1\.9 times/); assert.match(advise({ force: 10, need: 1000, t: 3 }).text, /wider struts/);
});
await check('comparing two plates', () => { const a = { name: 'A', force: 1000, grams: 100, way: 'x' }; assert.equal(versus(a, { ...a, force: 880, grams: 72 }), '12% weaker and 28% lighter than the one you kept'); assert.match(versus(a, a), /^The same/); assert.match(versus(a, { ...a, way: 'y' }), /can't be compared/); });
console.log(bad ? `${bad} of ${n} checks failed` : `all ${n} checks passed`); process.exit(bad ? 1 : 0);
