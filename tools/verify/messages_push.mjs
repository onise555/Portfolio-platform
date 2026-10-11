// Web push on the VERIFY server, end to end, with nothing leaving the machine: a push service of
// our own (https on 127.0.0.1 with the local CA in /tmp/claude-0/verify-push, which run-api.sh
// adds to the API's roots), a browser subscription whose keys we hold, and the RFC 8291 decryption
// that shows what the service worker would be handed.
//
//   node messages_push.mjs sink [port]        serve, saving each delivery as telegram/<time>-push.json
//   node messages_push.mjs subscribe [port]   subscribe the seed portfolio (owner API), keys kept in telegram/.push-keys.json
//   node messages_push.mjs read [since]       decrypt every saved delivery and print { headers, notice }
//   node messages_push.mjs unsubscribe        remove the subscription again
import { createServer } from 'node:https';
import { createECDH, createDecipheriv, hkdfSync, randomBytes } from 'node:crypto';
import { readFileSync, writeFileSync, readdirSync, existsSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = dirname(fileURLToPath(import.meta.url));
const BOX = join(HERE, 'telegram');
const KEYS = join(BOX, '.push-keys.json');
const CERTS = '/tmp/claude-0/verify-push';
const API = process.env.FOLIO_API ?? 'http://localhost:5133';
const [mode = 'read', arg] = process.argv.slice(2);

const stamp = () => new Date().toISOString().replace(/[-:]/g, '').replace('T', '-').slice(0, 15);

async function owner() {
  const jar = new Map();
  const call = async (method, path, body) => {
    const headers = { Accept: 'application/json' };
    if (jar.size) headers.Cookie = [...jar].map(([k, v]) => `${k}=${v}`).join('; ');
    if (jar.has('XSRF-TOKEN')) headers['X-XSRF-TOKEN'] = jar.get('XSRF-TOKEN');
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    const r = await fetch(API + path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
    for (const line of r.headers.getSetCookie?.() ?? []) { const [p] = line.split(';'); const i = p.indexOf('='); jar.set(p.slice(0, i).trim(), p.slice(i + 1).trim()); }
    const text = await r.text();
    if (!r.ok) throw new Error(`${method} ${path} -> ${r.status} ${text.slice(0, 300)}`);
    return text ? JSON.parse(text) : null;
  };
  await fetch(API + '/api/v1/auth/me').then(r => { for (const line of r.headers.getSetCookie?.() ?? []) { const [p] = line.split(';'); const i = p.indexOf('='); jar.set(p.slice(0, i).trim(), p.slice(i + 1).trim()); } });
  await call('POST', '/api/v1/auth/login', { email: 'onise@example.com', password: 'correct horse battery staple', rememberMe: false });
  const mine = await call('GET', '/api/v1/portfolios');
  const portfolio = (mine.items ?? mine).find(p => p.slug === 'onise');
  return { call, portfolio };
}

function decrypt(body, keys) {
  const salt = body.subarray(0, 16);
  const idlen = body[20];
  const serverPublic = body.subarray(21, 21 + idlen);
  const sealed = body.subarray(21 + idlen);
  const ecdh = createECDH('prime256v1');
  ecdh.setPrivateKey(Buffer.from(keys.private, 'base64url'));
  const shared = ecdh.computeSecret(serverPublic);
  const ua = Buffer.from(keys.p256dh, 'base64url');
  const info = Buffer.concat([Buffer.from('WebPush: info\0'), ua, serverPublic]);
  const ikm = Buffer.from(hkdfSync('sha256', shared, Buffer.from(keys.auth, 'base64url'), info, 32));
  const cek = Buffer.from(hkdfSync('sha256', ikm, salt, Buffer.from('Content-Encoding: aes128gcm\0'), 16));
  const nonce = Buffer.from(hkdfSync('sha256', ikm, salt, Buffer.from('Content-Encoding: nonce\0'), 12));
  const d = createDecipheriv('aes-128-gcm', cek, nonce);
  d.setAuthTag(sealed.subarray(sealed.length - 16));
  const padded = Buffer.concat([d.update(sealed.subarray(0, sealed.length - 16)), d.final()]);
  const end = padded.lastIndexOf(2);
  return padded.subarray(0, end).toString('utf8');
}

if (mode === 'sink') {
  const port = Number(arg ?? 9579);
  let n = 0;
  createServer({ key: readFileSync(join(CERTS, 'sink.key')), cert: readFileSync(join(CERTS, 'sink.pem')) }, (req, res) => {
    const chunks = [];
    req.on('data', c => chunks.push(c));
    req.on('end', () => {
      n += 1;
      const file = join(BOX, `${stamp()}-p${String(n).padStart(3, '0')}-push.json`);
      writeFileSync(file, JSON.stringify({ method: 'push', path: req.url, headers: req.headers, body: Buffer.concat(chunks).toString('base64') }, null, 1));
      res.writeHead(201).end();
      console.log('push', req.url, Buffer.concat(chunks).length);
    });
  }).listen(port, '127.0.0.1', () => console.log(`push sink on https://127.0.0.1:${port}`));
} else if (mode === 'subscribe') {
  const port = Number(arg ?? 9579);
  const ecdh = createECDH('prime256v1');
  ecdh.generateKeys();
  const keys = {
    endpoint: `https://127.0.0.1:${port}/push/${randomBytes(6).toString('hex')}`,
    p256dh: ecdh.getPublicKey().toString('base64url'),
    auth: randomBytes(16).toString('base64url'),
    private: ecdh.getPrivateKey().toString('base64url'),
  };
  const { call, portfolio } = await owner();
  keys.id = await call('POST', `/api/v1/portfolios/${portfolio.id}/notifications/push-subscriptions`, { endpoint: keys.endpoint, p256dh: keys.p256dh, auth: keys.auth });
  keys.portfolioId = portfolio.id;
  writeFileSync(KEYS, JSON.stringify(keys, null, 1));
  console.log('subscribed', keys.endpoint, keys.id);
} else if (mode === 'unsubscribe') {
  const keys = JSON.parse(readFileSync(KEYS, 'utf8'));
  const { call } = await owner();
  await call('DELETE', `/api/v1/portfolios/${keys.portfolioId}/notifications/push-subscriptions/${keys.id}`);
  console.log('unsubscribed', keys.id);
} else {
  const keys = existsSync(KEYS) ? JSON.parse(readFileSync(KEYS, 'utf8')) : null;
  for (const f of readdirSync(BOX).filter(f => f.endsWith('-push.json')).sort()) {
    if (arg && f.slice(0, 15) < arg) continue;
    const d = JSON.parse(readFileSync(join(BOX, f), 'utf8'));
    let notice;
    try { notice = keys ? JSON.parse(decrypt(Buffer.from(d.body, 'base64'), keys)) : '(no keys)'; } catch (e) { notice = `(not ours to open: ${e.message})`; }
    const h = d.headers;
    console.log(`== PUSH ${f} ${d.path} ttl=${h.ttl} urgency=${h.urgency} enc=${h['content-encoding']} auth=${(h.authorization ?? '').slice(0, 12)}...`);
    console.log(JSON.stringify(notice, null, 1));
  }
}
