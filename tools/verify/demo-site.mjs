// A second site process beside the first: the Angular dev server on its own port, showing another
// portfolio of the same API (FOLIO_PORTFOLIO, read by app.config.server.ts and handed to the
// browser in the transfer state). The launch configuration "folio-app-ilia" runs it for the demo
// portfolio `ilia` on http://localhost:4201; the verify API answers both sites.
//
//   node tools/verify/demo-site.mjs [slug] [port]
import { spawn } from 'node:child_process';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..');
const slug = process.argv[2] ?? 'ilia';
const port = process.argv[3] ?? '4201';
if (!/^[a-z0-9-]{1,60}$/.test(slug) || !/^\d{2,5}$/.test(port)) throw new Error('usage: demo-site.mjs [slug] [port]');

const ng = join(root, 'folio-app', 'node_modules', '@angular', 'cli', 'bin', 'ng.js');
const child = spawn(process.execPath, [ng, 'serve', '--port', port], {
  cwd: join(root, 'folio-app'),
  env: { ...process.env, FOLIO_PORTFOLIO: slug, NG_CLI_ANALYTICS: 'false' },
  stdio: 'inherit'
});
child.on('exit', code => process.exit(code ?? 1));
for (const signal of ['SIGINT', 'SIGTERM']) process.on(signal, () => { child.kill(); process.exit(0); });
