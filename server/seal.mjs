// Locks small notes with the app's secret, so only this server can read or change them.
// The app keeps no database: a visitor's own browser holds their sign-in, locked like this.
import { createCipheriv, createDecipheriv, hkdfSync, randomBytes } from 'node:crypto';

const key = (secret, use) => Buffer.from(hkdfSync('sha256', secret, 'bluepocket', use, 32));

export function seal(secret, use, note) {
  const iv = randomBytes(12), c = createCipheriv('aes-256-gcm', key(secret, use), iv), body = Buffer.concat([c.update(JSON.stringify(note), 'utf8'), c.final()]);
  return Buffer.concat([iv, c.getAuthTag(), body]).toString('base64url');
}

// The note, or null if it wasn't locked by this server for this use.
export function open(secret, use, text) {
  try {
    const b = Buffer.from(String(text), 'base64url'), d = createDecipheriv('aes-256-gcm', key(secret, use), b.subarray(0, 12), { authTagLength: 16 });
    d.setAuthTag(b.subarray(12, 28)); return JSON.parse(Buffer.concat([d.update(b.subarray(28)), d.final()]).toString('utf8'));
  } catch { return null; }
}
