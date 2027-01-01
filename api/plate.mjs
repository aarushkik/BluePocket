// Reads one plate from the Part Studio that is open in Onshape.
import { place, read, ready, refresh, settings, Trouble } from '../server/onshape.mjs';
import { open, seal } from '../server/seal.mjs';

const say = (body, status = 200, headers = {}) => Response.json(body, { status, headers: { 'Cache-Control': 'no-store', ...headers } });

export async function POST(request) {
  const s = settings(); if (!ready(s)) return say({ error: 'setup' }, 503);
  const text = await request.text(); let q; try { q = text.length < 9000 ? JSON.parse(text) : null; } catch { q = null; }
  const p = q && typeof q === 'object' ? place(q) : null, face = q?.face ?? ''; if (!p || typeof face !== 'string' || !/^[\w+/=]{0,40}$/.test(face)) return say({ error: 'address' }, 400);
  let pass = open(s.secret, 'pass', (request.headers.get('authorization') || '').replace(/^Bearer /, '')), fresh = null;
  if (!pass || pass.server !== p.server) return say({ error: 'signin' }, 401); // a sign-in only goes to the Onshape it came from
  const renew = async () => { pass = { ...await refresh(s, pass), server: pass.server }; fresh = seal(s.secret, 'pass', pass); };
  try {
    if (pass.x < Date.now() + 60000) await renew();
    let found; try { found = await read(p, pass.a, face); } catch (e) { if (e.code !== 'signin' || fresh) throw e; await renew(); found = await read(p, pass.a, face); }
    return say({ ...found, pass: fresh });
  } catch (e) {
    if (!(e instanceof Trouble)) return say({ error: 'broken' }, 500);
    return say({ error: e.code, pass: fresh }, e.status, e.wait ? { 'Retry-After': String(Math.min(60, Math.ceil(e.wait))) } : {});
  }
}
