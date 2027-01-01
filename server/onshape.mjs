// Talks to Onshape: signing in, and reading one plate. It only ever reads.
import { SCRIPT, plates } from './script.mjs';

const OAUTH = 'https://oauth.onshape.com/oauth';
export const settings = () => ({ id: process.env.ONSHAPE_CLIENT_ID, secret: process.env.ONSHAPE_CLIENT_SECRET, site: (process.env.BLUEPOCKET_SITE || 'https://bluepocket-strength.vercel.app').replace(/\/$/, '') });
export const ready = s => Boolean(s.id && s.secret);

// What Onshape puts in the address of the panel. Anything that doesn't look right is refused, so that
// a made-up address can't send someone's sign-in to another server.
const HEX = /^[0-9a-f]{24}$/;
export function place(q) {
  const get = k => { const v = typeof q.get === 'function' ? q.get(k) : q[k]; return typeof v === 'string' ? v : ''; };
  const server = get('server') || 'https://cad.onshape.com', kind = get('workspaceOrVersion') || 'w', p = { server, documentId: get('documentId'), workspaceOrVersion: kind, workspaceId: get('workspaceId'), elementId: get('elementId'), configuration: get('configuration'), companyId: get('companyId') };
  if (!/^https:\/\/[a-z0-9-]+\.onshape\.com$/.test(server) || !/^[wvm]$/.test(kind) || ![p.documentId, p.workspaceId, p.elementId].every(v => HEX.test(v)) || p.configuration.length > 4000) return null;
  if (!HEX.test(p.companyId)) p.companyId = ''; // "cad" for everyone outside a company
  return p;
}
export const address = p => new URLSearchParams(Object.entries(p).filter(([, v]) => v)).toString();

export class Trouble extends Error { constructor(code, status, wait) { super(code); this.code = code; this.status = status; this.wait = wait; } }

const form = (path, fields) => fetch(OAUTH + path, { method: 'POST', headers: { 'Content-Type': 'application/x-www-form-urlencoded', Accept: 'application/json' }, body: new URLSearchParams(fields), signal: AbortSignal.timeout(15000), redirect: 'error' });
async function tokens(s, fields, old = {}) {
  let r; try { r = await form('/token', { ...fields, client_id: s.id, client_secret: s.secret }); } catch { throw new Trouble('unreachable', 502); }
  if (r.status === 429 || r.status >= 500) throw new Trouble(r.status === 429 ? 'busy' : 'unreachable', r.status === 429 ? 429 : 502, +r.headers.get('retry-after') || 0);
  const t = r.ok ? await r.json().catch(() => null) : null; if (!t?.access_token) throw new Trouble('signin', 401);
  return { a: t.access_token, r: t.refresh_token || old.r, x: Date.now() + 1000 * (t.expires_in || 3600) };
}
export const authorize = (s, state, company) => OAUTH + '/authorize?' + new URLSearchParams({ response_type: 'code', client_id: s.id, redirect_uri: s.site + '/api/callback', scope: 'OAuth2Read', state, ...(company ? { company_id: company } : {}) });
export const exchange = (s, code) => tokens(s, { grant_type: 'authorization_code', code, redirect_uri: s.site + '/api/callback' });
export const refresh = (s, t) => { if (!t.r) throw new Trouble('signin', 401); return tokens(s, { grant_type: 'refresh_token', refresh_token: t.r }, t); };

// Runs the reading script in the Part Studio and returns what it found.
export async function read(p, token, face) {
  const url = `${p.server}/api/v10/partstudios/d/${p.documentId}/${p.workspaceOrVersion}/${p.workspaceId}/e/${p.elementId}/featurescript` + (p.configuration ? '?' + new URLSearchParams({ configuration: p.configuration }) : '');
  let r; try { r = await fetch(url, { method: 'POST', headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json', Accept: 'application/json' }, body: JSON.stringify({ script: SCRIPT, queries: [{ key: 'face', value: face ? [face] : [] }] }), signal: AbortSignal.timeout(50000), redirect: 'error' }); }
  catch { throw new Trouble('unreachable', 502); }
  if (r.status === 401) throw new Trouble('signin', 401);
  if (r.status === 402) throw new Trouble('limit', 402);
  if (r.status === 429) throw new Trouble('busy', 429, +r.headers.get('retry-after') || 0);
  if (r.status === 403 || r.status === 404) throw new Trouble('closed', 403);
  if (!r.ok) throw new Trouble('unreachable', 502);
  const body = await r.json().catch(() => null), found = plates(value(body?.result)); if (!found) throw new Trouble('unreadable', 502);
  return found;
}

// Onshape wraps every value of a script's answer. This takes the wrapping off.
export function value(v) {
  if (v === null || v === undefined || typeof v !== 'object') return v;
  if (Array.isArray(v)) return v.map(value);
  const inner = v.message ?? v, x = inner.value, name = String(v.typeName || v.btType || '');
  if (/Map/.test(name) && Array.isArray(x)) return Object.fromEntries(x.map(e => { const m = e.message ?? e; return [value(m.key), value(m.value)]; }));
  return value(x);
}
