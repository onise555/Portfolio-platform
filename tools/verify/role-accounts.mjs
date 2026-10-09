// VERIFY ONLY (localhost:5133). Two test accounts so the admin can be walked in each role: an
// Owner who is not an administrator, and a Collaborator. The passwords are generated here and kept
// in audits/role-accounts.json beside this script - never printed. Run once; a second run reuses
// the file and does not make the accounts again.
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { randomBytes } from 'node:crypto';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = dirname(fileURLToPath(import.meta.url));
const FILE = join(HERE, 'audits', 'role-accounts.json');
const API = 'http://localhost:5133';
if (!API.startsWith('http://localhost:')) throw new Error('verify only');

const jar = new Map();
const remember = r => { for (const line of r.headers.getSetCookie?.() ?? []) { const [pair] = line.split(';'); const eq = pair.indexOf('='); jar.set(pair.slice(0, eq).trim(), pair.slice(eq + 1).trim()); } };
async function call(method, path, body) {
  const headers = { Accept: 'application/json' };
  if (jar.size) headers.Cookie = [...jar].map(([k, v]) => `${k}=${v}`).join('; ');
  if (jar.has('XSRF-TOKEN')) headers['X-XSRF-TOKEN'] = jar.get('XSRF-TOKEN');
  if (body) headers['Content-Type'] = 'application/json';
  const r = await fetch(API + path, { method, headers, body: body ? JSON.stringify(body) : undefined }); remember(r);
  const t = await r.text(); let data = t; try { data = JSON.parse(t); } catch {}
  return { status: r.status, data };
}

const accounts = existsSync(FILE) ? JSON.parse(readFileSync(FILE, 'utf8')) : [
  { email: 'role.owner@example.test', displayName: 'Role Owner', role: 'Owner', password: randomBytes(18).toString('base64url') },
  { email: 'role.collaborator@example.test', displayName: 'Role Collaborator', role: 'Collaborator', password: randomBytes(18).toString('base64url') },
];
await call('GET', '/api/v1/auth/antiforgery');
const signed = await call('POST', '/api/v1/auth/login', { email: 'onise@example.com', password: 'correct horse battery staple', rememberMe: false });
if (signed.status >= 300) throw new Error('admin sign-in ' + signed.status);
const existing = (await call('GET', '/api/v1/users')).data;
for (const a of accounts) {
  if (existing.some(u => u.email === a.email)) { console.log('exists', a.role); continue; }
  const r = await call('POST', '/api/v1/users', { email: a.email, displayName: a.displayName, password: a.password, role: a.role });
  console.log('created', a.role, r.status, r.status >= 300 ? JSON.stringify(r.data).slice(0, 200) : '');
}
writeFileSync(FILE, JSON.stringify(accounts, null, 1));
console.log('kept in audits/role-accounts.json');
