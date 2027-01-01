// Onshape sends people back here after they sign in. The sign-in goes to their own browser, locked; nothing is kept.
import { exchange, ready, settings } from '../server/onshape.mjs';
import { open, seal } from '../server/seal.mjs';

export async function GET(request) {
  const s = settings(), q = new URL(request.url).searchParams, state = ready(s) ? open(s.secret, 'state', q.get('state')) : null;
  const go = (query, note) => new Response(null, { status: 302, headers: { Location: `${s.site}/?${query}#${new URLSearchParams(note)}`, 'Cache-Control': 'no-store', 'Referrer-Policy': 'no-referrer' } });
  if (!state || Date.now() - state.t > 15 * 60000) return new Response('This sign-in took too long or did not start here. Close the BluePocket panel in Onshape and open it again.', { status: 400 });
  if (q.get('error') || !q.get('code')) return go(state.p, { denied: '1' });
  try { return go(state.p, { pass: seal(s.secret, 'pass', { ...await exchange(s, q.get('code')), server: new URLSearchParams(state.p).get('server') }), once: state.once }); }
  catch { return go(state.p, { failed: '1' }); }
}
