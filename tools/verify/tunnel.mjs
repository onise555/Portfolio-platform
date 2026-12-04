// A Cloudflare quick tunnel to the live site (live.mjs on https://127.0.0.1:8446): no account, an
// address under trycloudflare.com that lasts as long as this process does. The address is written
// to data/live/public-url.txt, where live.mjs reads it; restart live.mjs after it changes.
//
//   node tools/verify/tunnel.mjs        (the launch configuration "folio-tunnel")
//
// cloudflared is the release binary in data/bin (2026.11.0, its SHA-256 checked against the
// release's own digest); nothing is installed.
import { spawn } from 'node:child_process';
import { writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const exe = join(here, 'data', 'bin', 'cloudflared.exe');
const urlFile = join(here, 'data', 'live', 'public-url.txt');

const child = spawn(exe, ['tunnel', '--no-autoupdate', '--url', 'https://127.0.0.1:8446', '--no-tls-verify'], { stdio: ['ignore', 'pipe', 'pipe'] });
let found = false;
const read = chunk => {
  const text = chunk.toString();
  process.stdout.write(text);
  const m = !found && text.match(/https:\/\/[a-z0-9-]+\.trycloudflare\.com/);
  if (m) {
    found = true;
    writeFileSync(urlFile, m[0] + '\n');
    console.log(`\npublic address: ${m[0]} (written to ${urlFile})`);
  }
};
child.stdout.on('data', read);
child.stderr.on('data', read);
child.on('exit', code => { console.log(`cloudflared exited (${code})`); process.exit(code ?? 1); });
for (const signal of ['SIGINT', 'SIGTERM']) process.on(signal, () => { child.kill(); process.exit(0); });
