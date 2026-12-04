// How the production build holds under load: N requests per target at C at a time, straight to
// the API and to the server render (no TLS proxy in between), latency percentiles and errors.
//
//   node tools/verify/load.mjs [requests=1000] [concurrency=25]     -> audits/load.md
//
// The targets are the live instance's (live.mjs): the API on 127.0.0.1:5190, the site on :4320.
import { writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const N = Number(process.argv[2] ?? 1000), C = Number(process.argv[3] ?? 25);
const API = 'http://127.0.0.1:5190/api/v1/public/portfolios/onise', SITE = 'http://127.0.0.1:4320';
const targets = [
  ['API portfolio', `${API}`],
  ['API work list', `${API}/work?page=1&size=12`],
  ['API case study', `${API}/work/folio`],
  ['API search', `${API}/search?q=angular`],
  ['SSR home', `${SITE}/`],
  ['SSR case study', `${SITE}/work/folio`]
];

const pct = (sorted, p) => sorted[Math.min(sorted.length - 1, Math.floor(sorted.length * p))];
const rows = [];
for (const [name, url] of targets) {
  const times = [], codes = new Map();
  let next = 0;
  const started = performance.now();
  await Promise.all(Array.from({ length: C }, async () => {
    while (next < N) {
      next++;
      const t = performance.now();
      try {
        const r = await fetch(url, { headers: { accept: name.startsWith('SSR') ? 'text/html' : 'application/json' } });
        await r.arrayBuffer();
        codes.set(r.status, (codes.get(r.status) ?? 0) + 1);
      } catch (e) {
        codes.set('error', (codes.get('error') ?? 0) + 1);
      }
      times.push(performance.now() - t);
    }
  }));
  const secs = (performance.now() - started) / 1000;
  times.sort((a, b) => a - b);
  const row = { name, rps: N / secs, p50: pct(times, 0.5), p95: pct(times, 0.95), p99: pct(times, 0.99), max: times.at(-1), codes: Object.fromEntries(codes) };
  rows.push(row);
  console.log(`${name.padEnd(15)} ${row.rps.toFixed(0).padStart(5)} req/s  p50 ${row.p50.toFixed(0).padStart(4)} ms  p95 ${row.p95.toFixed(0).padStart(4)} ms  p99 ${row.p99.toFixed(0).padStart(4)} ms  max ${row.max.toFixed(0).padStart(5)} ms  ${JSON.stringify(row.codes)}`);
}
const md = ['# Load', '', `${N} requests per target, ${C} at a time, on this machine against the production build.`, '',
  '| target | req/s | p50 ms | p95 ms | p99 ms | max ms | answers |', '|---|---|---|---|---|---|---|',
  ...rows.map(r => `| ${r.name} | ${r.rps.toFixed(0)} | ${r.p50.toFixed(0)} | ${r.p95.toFixed(0)} | ${r.p99.toFixed(0)} | ${r.max.toFixed(0)} | ${JSON.stringify(r.codes)} |`)];
writeFileSync(join(here, 'audits', 'load.md'), md.join('\n') + '\n');
