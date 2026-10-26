// The production rehearsal without Docker: deploy/local's shape on this machine's own runtimes.
// The site's production build (dist/, `ng build`) as its own Node process, and in front of it the
// reverse proxy deploy/local/Caddyfile describes - TLS on https://127.0.0.1:8444, compression left
// to the server, and DEPLOYMENT.md section 2's routing: /api/, /media/ and the crawler files to the
// API, everything else to the site. The API is the "folio-rehearsal-api" launch configuration
// (Production, the empty database in tools/verify/data/rehearsal, migrated by `dotnet ef`).
//
//   node tools/verify/rehearsal.mjs
//
// The certificate is the one in tools/verify/data/rehearsal (cert.pem, key.pem; openssl, 30 days);
// the browser warns once, as it does under Caddy's local authority. Nothing is installed.
import { spawn } from 'node:child_process';
import { readFileSync } from 'node:fs';
import http from 'node:http';
import https from 'node:https';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const data = join(here, 'data', 'rehearsal');
const API = { host: '127.0.0.1', port: 5180 };
const SITE = { host: '127.0.0.1', port: 4310 };
const SLUG = 'onise';
const CRAWLER = { '/sitemap.xml': 'sitemap.xml', '/video-sitemap.xml': 'video-sitemap.xml', '/llms.txt': 'llms.txt', '/llms-full.txt': 'llms-full.txt' };

// The site, as the image runs it: production, the API asked directly, the proxy's host allowed.
const site = spawn(process.execPath, [join(here, '..', '..', 'folio-app', 'dist', 'folio-app', 'server', 'server.mjs')], {
  env: {
    ...process.env,
    NODE_ENV: 'production',
    PORT: String(SITE.port),
    FOLIO_API_ORIGIN: `http://${API.host}:${API.port}`,
    NG_ALLOWED_HOSTS: '127.0.0.1',
    NG_TRUST_PROXY_HEADERS: 'x-forwarded-host,x-forwarded-proto,x-forwarded-for'
  },
  stdio: 'inherit'
});
site.on('exit', code => { console.log(`site exited (${code})`); process.exit(code ?? 1); });
for (const signal of ['SIGINT', 'SIGTERM']) process.on(signal, () => { site.kill(); process.exit(0); });

https.createServer({ cert: readFileSync(join(data, 'cert.pem')), key: readFileSync(join(data, 'key.pem')) }, (req, res) => {
  const path = req.url.split('?')[0];
  let to = SITE, url = req.url;
  if (path.startsWith('/api/') || path.startsWith('/media/') || path === '/robots.txt') to = API;
  else if (CRAWLER[path]) { to = API; url = `/api/v1/public/portfolios/${SLUG}/${CRAWLER[path]}${req.url.slice(path.length)}`; }
  const up = http.request({
    ...to, path: url, method: req.method,
    headers: { ...req.headers, 'x-forwarded-proto': 'https', 'x-forwarded-host': req.headers.host, 'x-forwarded-for': req.socket.remoteAddress }
  }, r => { res.writeHead(r.statusCode, r.headers); r.pipe(res); });
  up.on('error', e => { res.writeHead(502, { 'content-type': 'text/plain' }); res.end(`rehearsal proxy: ${e.message}`); });
  req.pipe(up);
}).listen(8444, '127.0.0.1', () => console.log('rehearsal on https://127.0.0.1:8444 (site :4310, API :5180)'));
