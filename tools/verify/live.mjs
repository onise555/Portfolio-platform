// The site in the open from this machine, until it has a server of its own: the rehearsal's shape
// (rehearsal.mjs) on its own data - tools/verify/data/live, a copy of the verify database and
// media taken through the owner's hands, never the verify instance itself - with the API started
// here so its origins follow the public address.
//
//   node tools/verify/live.mjs          (the launch configuration "folio-live")
//
// The public address is the one tunnel.mjs wrote to data/live/public-url.txt; without it the site
// answers only on https://127.0.0.1:8446, which is how it is prepared before it goes out. Restart
// this after the tunnel's address changes: the API's CORS and passkey origins and the site's
// allowed hosts are read once, at start.
import { spawn } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import http from 'node:http';
import https from 'node:https';
import zlib from 'node:zlib';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const root = resolve(here, '..', '..');
const data = join(here, 'data', 'live');
const local = 'https://127.0.0.1:8446';
const urlFile = join(data, 'public-url.txt');
const publicUrl = existsSync(urlFile) ? readFileSync(urlFile, 'utf8').trim().replace(/\/$/, '') : '';
const publicHost = publicUrl ? new URL(publicUrl).host : '';
const API = { host: '127.0.0.1', port: 5190 };
const SITE = { host: '127.0.0.1', port: 4320 };
const SLUG = 'onise';
const CRAWLER = { '/sitemap.xml': 'sitemap.xml', '/video-sitemap.xml': 'video-sitemap.xml', '/llms.txt': 'llms.txt', '/llms-full.txt': 'llms-full.txt' };

// The owner's keys, from the file the integrations script writes and Docker reads (folio/secrets.local.env,
// git-ignored): `Model__ApiKey=...`, `Telegram__BotToken=...`, one per line. Passed to the API only,
// never printed - the line below names the keys it found, not their values.
const secretsFile = join(root, 'folio', 'secrets.local.env');
const secrets = existsSync(secretsFile)
  ? Object.fromEntries(readFileSync(secretsFile, 'utf8').split(/\r?\n/)
      .map(line => line.trim()).filter(line => line && !line.startsWith('#') && line.includes('='))
      .map(line => [line.slice(0, line.indexOf('=')).trim(), line.slice(line.indexOf('=') + 1).trim()]))
  : {};
console.log(`secrets: ${Object.keys(secrets).length ? Object.keys(secrets).join(', ') : 'none (folio/secrets.local.env absent)'}`);

const children = [];
const start = (name, cmd, args, env) => {
  const child = spawn(cmd, args, { cwd: root, env: { ...process.env, ...env }, stdio: 'inherit' });
  child.on('exit', code => { console.log(`${name} exited (${code})`); for (const c of children) c.kill(); process.exit(code ?? 1); });
  children.push(child);
};
for (const signal of ['SIGINT', 'SIGTERM']) process.on(signal, () => { for (const c of children) c.kill(); process.exit(0); });

// The API in Production on the live copy. The public origin, when there is one, is where a browser
// signs in from and what a passkey is bound to; the local one stays for preparing the site.
start('api', 'dotnet', [
  'run', '--no-build', '--project', 'folio/src/Folio.Api', '--no-launch-profile', '--',
  '--environment', 'Production', '--urls', `http://${API.host}:${API.port}`,
  `--ConnectionStrings:Folio=Data Source=${join(data, 'folio.db')}`, '--Database:Provider=Sqlite',
  `--Media:Root=${join(data, 'media')}`, `--DataProtection:KeysPath=${join(data, 'keys')}`,
  `--Passkeys:ServerDomain=${publicHost ? publicHost.split(':')[0] : '127.0.0.1'}`,
  `--Passkeys:Origins:0=${publicUrl || local}`,
  `--Cors:Origins:0=${local}`, ...(publicUrl ? [`--Cors:Origins:1=${publicUrl}`] : []),
  '--ForwardedHeaders:KnownProxies:0=127.0.0.1'
], secrets);

// The site's production build, as the image runs it. FOLIO_DIST names another build's folder - a
// source-mapped one tbt.py reads function names from - which is never the one a tunnel shows.
const dist = process.env.FOLIO_DIST ? resolve(process.env.FOLIO_DIST) : join(root, 'folio-app', 'dist', 'folio-app');
start('site', process.execPath, [join(dist, 'server', 'server.mjs')], {
  NODE_ENV: 'production',
  PORT: String(SITE.port),
  FOLIO_API_ORIGIN: `http://${API.host}:${API.port}`,
  NG_ALLOWED_HOSTS: ['127.0.0.1', publicHost].filter(Boolean).join(','),
  NG_TRUST_PROXY_HEADERS: 'x-forwarded-host,x-forwarded-proto,x-forwarded-for'
});

// The proxy, with the Caddyfile's routing. A visitor arrives through the tunnel, which hands over
// Cloudflare's headers (the country among them) and the public host; both are passed on as they are.
// Its own certificate for 127.0.0.1 (openssl, 90 days, beside the data); the tunnel does not check it.
https.createServer({ cert: readFileSync(join(data, 'cert.pem')), key: readFileSync(join(data, 'key.pem')) }, (req, res) => {
  const path = req.url.split('?')[0];
  let to = SITE, url = req.url;
  if (path.startsWith('/api/') || path.startsWith('/media/') || path === '/robots.txt') to = API;
  else if (CRAWLER[path]) { to = API; url = `/api/v1/public/portfolios/${SLUG}/${CRAWLER[path]}${req.url.slice(path.length)}`; }
  const visitor = req.headers['cf-connecting-ip'] ?? req.socket.remoteAddress;
  const up = http.request({
    ...to, path: url, method: req.method,
    headers: { ...req.headers, 'x-forwarded-proto': 'https', 'x-forwarded-host': req.headers.host, 'x-forwarded-for': visitor }
  }, r => {
    // Compressed as the Caddyfile's `encode zstd gzip` and Cloudflare's edge do: words, not pictures.
    const type = String(r.headers['content-type'] ?? '');
    const accepts = String(req.headers['accept-encoding'] ?? '');
    const coding = /(text\/|javascript|json|xml|svg)/.test(type) && !r.headers['content-encoding'] ? (/\bbr\b/.test(accepts) ? 'br' : /\bgzip\b/.test(accepts) ? 'gzip' : null) : null;
    if (!coding) { res.writeHead(r.statusCode, r.headers); r.pipe(res); return; }
    const headers = { ...r.headers, 'content-encoding': coding, vary: [r.headers.vary, 'Accept-Encoding'].filter(Boolean).join(', ') };
    delete headers['content-length'];
    res.writeHead(r.statusCode, headers);
    r.pipe(coding === 'br' ? zlib.createBrotliCompress({ params: { [zlib.constants.BROTLI_PARAM_QUALITY]: 5 } }) : zlib.createGzip()).pipe(res);
  });
  up.on('error', e => { res.writeHead(502, { 'content-type': 'text/plain' }); res.end(`live proxy: ${e.message}`); });
  req.pipe(up);
}).listen(8446, '127.0.0.1', () => console.log(`live on ${local}${publicUrl ? ` and ${publicUrl}` : ' (local only: no tunnel address yet)'}`));
