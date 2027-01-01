// Sends someone to Onshape's own sign-in page. Their password never comes here.
import { address, authorize, place, ready, settings } from '../server/onshape.mjs';
import { seal } from '../server/seal.mjs';

export function GET(request) {
  const s = settings(), q = new URL(request.url).searchParams, p = place(q), once = q.get('once') || '';
  if (!ready(s)) return new Response('Signing in to Onshape is not set up yet.', { status: 503 });
  if (!p || !/^[\w-]{20,60}$/.test(once)) return new Response('Open BluePocket from the panel on the right side of an Onshape Part Studio.', { status: 400 });
  return new Response(null, { status: 302, headers: { Location: authorize(s, seal(s.secret, 'state', { p: address(p), once, t: Date.now() }), p.companyId), 'Cache-Control': 'no-store' } });
}
