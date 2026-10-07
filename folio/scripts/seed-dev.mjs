#!/usr/bin/env node
// Seeds a fresh development database through the public contract, the way the admin would:
// the first account, the portfolio `onise`, three faces, the profile and its history, the
// taxonomy, six published pieces across every facet kind, three imported testimonials, two
// owner pages and one throughline. Covers are drawn here, so nothing is downloaded.
//
//   dotnet run --project src/Folio.Api --no-launch-profile   (Development, port 5133)
//   node scripts/seed-dev.mjs                                  (FOLIO_API to point elsewhere)
//
// Runs once per database: when the portfolio already exists it stops and says so, because on
// a database that holds real content the test pieces do not belong. `--add-missing` is the
// exception: it reuses what exists (by slug or name) and creates only the pieces, taxonomy
// and uploads that are not there yet, which is how a seed that stopped halfway is finished.
// To start over, stop the API, delete src/Folio.Api/folio-dev.db and the src/Folio.Api/media
// folder, and run both again.

import { deflateSync } from 'node:zlib';

const API = process.env.FOLIO_API ?? 'http://localhost:5133';
const EMAIL = process.env.FOLIO_SEED_EMAIL ?? 'onise@example.com';
const PASSWORD = process.env.FOLIO_SEED_PASSWORD ?? 'correct horse battery staple';
const ADD_MISSING = process.argv.includes('--add-missing');

// ---------------------------------------------------------------------------------------------
// A client that keeps the cookies and echoes the antiforgery token, which is all the browser does.

const jar = new Map();

function remember(response) {
  const set = response.headers.getSetCookie?.() ?? [];
  for (const line of set) {
    const [pair] = line.split(';');
    const eq = pair.indexOf('=');
    jar.set(pair.slice(0, eq).trim(), pair.slice(eq + 1).trim());
  }
}

async function call(method, path, body, { form = false, expect } = {}) {
  const headers = { Accept: 'application/json' };
  if (jar.size) headers.Cookie = [...jar].map(([k, v]) => `${k}=${v}`).join('; ');
  if (jar.has('XSRF-TOKEN')) headers['X-XSRF-TOKEN'] = jar.get('XSRF-TOKEN');
  let payload;
  if (body !== undefined && !form) {
    headers['Content-Type'] = 'application/json';
    payload = JSON.stringify(body);
  } else if (form) {
    payload = body;
  }
  const response = await fetch(`${API}${path}`, { method, headers, body: payload });
  remember(response);
  const text = await response.text();
  let data = null;
  if (text) {
    try { data = JSON.parse(text); } catch { data = text; }
  }
  const ok = expect ? expect.includes(response.status) : response.ok;
  if (!ok) {
    const code = data?.code ? ` [${data.code}]` : '';
    const detail = data?.detail ?? data?.title ?? (typeof data === 'string' ? data.slice(0, 200) : '');
    throw new Error(`${method} ${path} → ${response.status}${code} ${detail}`);
  }
  return { status: response.status, data, location: response.headers.get('location') };
}

const post = (path, body, opts) => call('POST', path, body, opts);
const put = (path, body, opts) => call('PUT', path, body, opts);
const get = (path, opts) => call('GET', path, undefined, opts);

/** A 201 answers with the id in the body or at the end of Location; either will do. */
function idOf(result) {
  if (typeof result.data === 'string' && /^[0-9a-f-]{36}$/i.test(result.data)) return result.data;
  if (result.data?.id) return result.data.id;
  const tail = result.location?.split('/').pop();
  if (tail && /^[0-9a-f-]{36}$/i.test(tail)) return tail;
  throw new Error(`No id in the answer: ${JSON.stringify(result.data).slice(0, 120)}`);
}

// ---------------------------------------------------------------------------------------------
// Covers. A PNG encoder is forty lines, and it means the seed has no files to carry around.
// Each cover is two fields of colour with a circle, so six of them are telling apart at a glance
// and the blurhash the server computes has something to say.

const CRC = new Int32Array(256).map((_, n) => {
  let c = n;
  for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
  return c;
});

function crc32(bytes) {
  let c = -1;
  for (const b of bytes) c = CRC[(c ^ b) & 0xff] ^ (c >>> 8);
  return (c ^ -1) >>> 0;
}

function chunk(type, data) {
  const length = Buffer.alloc(4);
  length.writeUInt32BE(data.length);
  const body = Buffer.concat([Buffer.from(type, 'ascii'), data]);
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(body));
  return Buffer.concat([length, body, crc]);
}

function hex(colour) {
  const n = parseInt(colour.slice(1), 16);
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255];
}

/** width × height, a ground colour, a band across the lower third and a disc off centre. */
function png(width, height, ground, band, disc) {
  const g = hex(ground), b = hex(band), d = hex(disc);
  const cx = width * 0.68, cy = height * 0.42, r = Math.min(width, height) * 0.22;
  const raw = Buffer.alloc((width * 3 + 1) * height);
  let o = 0;
  for (let y = 0; y < height; y++) {
    raw[o++] = 0;
    for (let x = 0; x < width; x++) {
      let c = y > height * 0.7 ? b : g;
      const dx = x - cx, dy = y - cy;
      if (dx * dx + dy * dy < r * r) c = d;
      raw[o++] = c[0]; raw[o++] = c[1]; raw[o++] = c[2];
    }
  }
  const header = Buffer.alloc(13);
  header.writeUInt32BE(width, 0);
  header.writeUInt32BE(height, 4);
  header[8] = 8; header[9] = 2; header[10] = 0; header[11] = 0; header[12] = 0;
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk('IHDR', header),
    chunk('IDAT', deflateSync(raw)),
    chunk('IEND', Buffer.alloc(0)),
  ]);
}

async function upload(name, bytes, altText) {
  const form = new FormData();
  form.append('file', new Blob([bytes], { type: 'image/png' }), name);
  form.append('altText', altText);
  const result = await post('/api/v1/media/upload', form, { form: true });
  return result.data.id;
}

// ---------------------------------------------------------------------------------------------

const log = (line) => console.log(line);

async function main() {
  log(`Seeding ${API}`);

  // 1. The first account. Closed once one exists, which answers 401 and is fine.
  const registered = await post('/api/v1/users', {
    email: EMAIL, displayName: 'Onise', password: PASSWORD, role: 'Owner',
  }, { expect: [201, 401, 403] });
  log(registered.status === 201 ? 'Account created.' : 'Account exists; signing in.');

  await post('/api/v1/auth/login', { email: EMAIL, password: PASSWORD, rememberMe: false });
  const me = await get('/api/v1/auth/me');
  log(`Signed in as ${me.data.email}.`);

  const existing = (await get('/api/v1/portfolios')).data ?? [];
  const found = existing.find(p => p.slug === 'onise');
  if (found && !ADD_MISSING) {
    log('The portfolio `onise` already exists; nothing to do. Delete folio-dev.db to reseed, or pass --add-missing to add what is not there.');
    return;
  }
  const resumed = !!found;
  if (resumed) log('Portfolio exists; adding only what is missing.');

  // 2. Disciplines, the taxonomy and the tools: everything else points at these by id.
  // Each is found by slug (or name, where the list carries no slug) before it is created.
  async function findOrCreate(listPath, createPath, items, key, body) {
    const have = (await get(listPath)).data ?? [];
    const out = {};
    for (const item of items) {
      const hit = have.find(x => x[key] === item[key]);
      out[item.slug] = hit ? hit.id : idOf(await post(createPath, body(item)));
    }
    return out;
  }

  const discipline = await findOrCreate('/api/v1/disciplines', '/api/v1/disciplines',
    [['backend', 'Backend'], ['ai-film', 'AI film'], ['unity', 'Unity'], ['design', 'Design']].map(([slug, name], order) => ({ slug, name, order })),
    'slug', d => d);

  const tech = await findOrCreate('/api/v1/technologies', '/api/v1/technologies', [
    ['csharp', 'C#', 'Language'], ['dotnet', '.NET', 'Framework'], ['aspnet-core', 'ASP.NET Core', 'Framework'],
    ['ef-core', 'EF Core', 'Framework'], ['angular', 'Angular', 'Framework'], ['typescript', 'TypeScript', 'Language'],
    ['postgresql', 'PostgreSQL', 'Database'], ['sqlite', 'SQLite', 'Database'], ['redis', 'Redis', 'Database'],
    ['docker', 'Docker', 'DevOps'], ['github-actions', 'GitHub Actions', 'DevOps'], ['xunit', 'xUnit', 'Testing'],
    ['unity', 'Unity', 'Framework'], ['python', 'Python', 'Language'],
  ].map(([slug, name, category]) => ({ slug, name, category })), 'name', t => t);

  const tool = await findOrCreate('/api/v1/tools', '/api/v1/tools', [
    ['runway', 'Runway', 'AiVideo'], ['kling', 'Kling', 'AiVideo'], ['midjourney', 'Midjourney', 'AiImage'],
    ['elevenlabs', 'ElevenLabs', 'Audio'], ['davinci-resolve', 'DaVinci Resolve', 'VideoEditing'],
    ['figma', 'Figma', 'Design'], ['blender', 'Blender', 'Design'],
  ].map(([slug, name, category]) => ({ slug, name, category })), 'name', t => t);

  const tag = await findOrCreate('/api/v1/tags', '/api/v1/tags',
    [['open-source', 'Open source'], ['client-work', 'Client work'], ['personal', 'Personal'], ['game-jam', 'Game jam']].map(([slug, name]) => ({ slug, name })),
    'slug', t => t);

  // Each technology and tool with its mark and its own site, so the pages draw real logos rather
  // than letters. Set on every run: a presentation is a PUT, so running it again changes nothing.
  const presentation = {
    technologies: {
      csharp: ['csharp', 'https://learn.microsoft.com/dotnet/csharp/'], dotnet: ['dotnet', 'https://dotnet.microsoft.com/'],
      'aspnet-core': ['dotnet', 'https://dotnet.microsoft.com/apps/aspnet'], 'ef-core': ['dotnet', 'https://learn.microsoft.com/ef/core/'],
      angular: ['angular', 'https://angular.dev/'], typescript: ['typescript', 'https://www.typescriptlang.org/'],
      postgresql: ['postgresql', 'https://www.postgresql.org/'], sqlite: ['sqlite', 'https://sqlite.org/'],
      redis: ['redis', 'https://redis.io/'], docker: ['docker', 'https://www.docker.com/'],
      'github-actions': ['githubactions', 'https://github.com/features/actions'], xunit: [null, 'https://xunit.net/'],
      unity: ['unity', 'https://unity.com/'], python: ['python', 'https://www.python.org/'],
    },
    tools: {
      runway: [null, 'https://runwayml.com/'], kling: [null, 'https://klingai.com/'], midjourney: ['midjourney', 'https://www.midjourney.com/'],
      elevenlabs: ['elevenlabs', 'https://elevenlabs.io/'], 'davinci-resolve': ['davinciresolve', 'https://www.blackmagicdesign.com/products/davinciresolve'],
      figma: ['figma', 'https://www.figma.com/'], blender: ['blender', 'https://www.blender.org/'],
    },
  };
  for (const [kind, ids] of [['technologies', tech], ['tools', tool]]) {
    for (const [slug, [icon, websiteUrl]] of Object.entries(presentation[kind])) {
      if (ids[slug]) await put(`/api/v1/${kind}/${ids[slug]}/presentation`, { icon, websiteUrl });
    }
  }
  log('Taxonomy: 4 disciplines, 14 technologies, 7 tools, 4 tags.');

  // 3. The portfolio and its faces. On a resumed run the profile is left as it is.
  const portfolio = resumed ? found.id : idOf(await post('/api/v1/portfolios', {
    slug: 'onise', fullName: 'Onise Tsotskhalashvili',
    headline: 'Backend engineer who also makes films and games.', email: EMAIL,
  }));

  if (!resumed) {

  await put(`/api/v1/portfolios/${portfolio}/professions`, {
    entries: [
      { slug: 'fullstack', title: 'Fullstack', headline: 'Backend engineer. Systems that stay up and say why when they do not.', disciplineIds: [discipline.backend], isDefault: true },
      { slug: 'ai-filmmaker', title: 'AI filmmaker', headline: 'Short films made with generative tools and a cutting room.', disciplineIds: [discipline['ai-film']], isDefault: false },
      { slug: 'unity-developer', title: 'Unity developer', headline: 'Small games, finished. Systems first, art second.', disciplineIds: [discipline.unity], isDefault: false },
    ],
  });

  const avatar = await upload('avatar.png', png(800, 800, '#161616', '#C8102E', '#F4F4F2'), 'Onise, a portrait in black and white.');

  await put(`/api/v1/portfolios/${portfolio}/profile`, {
    fullName: 'Onise Tsotskhalashvili',
    headline: 'Backend engineer who also makes films and games.',
    bio: 'I build backends in .NET that explain themselves: stable error codes, audit trails, guardrails that fail the build before the deploy. The same habit runs through the films, which are cut from hundreds of generated takes, and the games, which are small enough to finish. Based in Tbilisi.',
    avatarId: avatar, location: 'Tbilisi, Georgia',
    availability: 'OpenToBoth', availabilityNote: 'Open to backend roles and to short film commissions from spring 2027.',
  });

  await put(`/api/v1/portfolios/${portfolio}/contact`, {
    email: EMAIL, phone: null, bookingUrl: null,
    socials: [
      { kind: 'GitHub', label: null, url: 'https://github.com/onise555' },
      { kind: 'LinkedIn', label: null, url: 'https://www.linkedin.com/in/onise' },
      { kind: 'YouTube', label: null, url: 'https://www.youtube.com/@onise' },
      { kind: 'Telegram', label: null, url: 'https://t.me/onise' },
    ],
  });

  await put(`/api/v1/portfolios/${portfolio}/experience`, {
    entries: [
      { role: 'Backend Engineer', company: 'Lumen Studio', start: '2023-02-01', end: null, type: 'FullTime', summary: 'Payments, identity and the parts nobody photographs.', highlights: ['Cut settlement time from three days to one.', 'Replaced a nightly batch with an outbox and a worker.'], companyUrl: 'https://example.com', disciplineIds: [discipline.backend], logoId: null },
      { role: 'Unity Developer', company: 'Freelance', start: '2021-06-01', end: '2023-01-31', type: 'Freelance', summary: 'Prototypes and jam games for small studios.', highlights: ['Shipped four prototypes in a year.'], companyUrl: null, disciplineIds: [discipline.unity], logoId: null },
      { role: 'Junior Developer', company: 'Tbilisi Software', start: '2019-09-01', end: '2021-05-31', type: 'FullTime', summary: 'Internal tools in C# and a lot of SQL.', highlights: [], companyUrl: null, disciplineIds: [discipline.backend], logoId: null },
    ],
  });

  await put(`/api/v1/portfolios/${portfolio}/education`, {
    entries: [
      { institution: 'Tbilisi State University', program: 'BSc Computer Science', start: '2016-09-01', end: '2020-06-30', description: null, disciplineIds: [discipline.backend], logoId: null },
    ],
  });

  await put(`/api/v1/portfolios/${portfolio}/certificates`, {
    entries: [
      { title: 'Microsoft Certified: Azure Developer Associate', issuer: 'Microsoft', issuedOn: '2024-03-12', credentialUrl: 'https://learn.microsoft.com/', imageId: null, disciplineIds: [discipline.backend] },
    ],
  });

  await put(`/api/v1/portfolios/${portfolio}/languages`, {
    entries: [{ name: 'Georgian', proficiency: 'Native' }, { name: 'English', proficiency: 'Professional' }, { name: 'Russian', proficiency: 'Conversational' }],
  });

  await put(`/api/v1/portfolios/${portfolio}/feedback-policy`, {
    acceptsFeedback: true, requiresApproval: true, allowsAnonymous: false, requiresRating: false,
  });
  log('Portfolio, three faces, profile, history, contact, policy.');
  } // !resumed

  // 4. Covers and stills, drawn when a piece first asks for them, so a resumed run uploads
  // nothing for a piece that already exists.
  const drawn = new Map();
  const image = (name, width, height, ground, band, disc, alt) => async () => {
    if (!drawn.has(name)) drawn.set(name, await upload(`${name}.png`, png(width, height, ground, band, disc), alt));
    return drawn.get(name);
  };
  const cover = (name, ground, band, disc, alt) => image(name, 1600, 1000, ground, band, disc, alt);

  const covers = {
    folio: cover('folio', '#F4F4F2', '#161616', '#C8102E', 'A grey page with a black band and a red disc: the Folio mark.'),
    ledger: cover('ledger', '#1E2A38', '#0F1620', '#E8C170', 'Dark blue ledger paper with a brass coin.'),
    relay: cover('relay', '#14241C', '#0B1511', '#7FD1AE', 'Dark green with a pale green disc: a relay light.'),
    signal: cover('signal-loss', '#0B0B0B', '#2A0A0F', '#C8102E', 'A beacon, red, in the dark, from the Signal Loss cover.'),
    harbour: cover('harbour', '#DCE6EA', '#7A96A3', '#F2B749', 'A pale harbour with a yellow buoy.'),
    lantern: cover('lantern-run', '#2E1F3A', '#19121F', '#FFB347', 'A violet night and a lantern.'),
    posters: cover('posters', '#ECE4D6', '#C8102E', '#161616', 'Cream paper, a red band and a black dot: a poster series.'),
  };
  const before = image('ledger-before', 1200, 800, '#3A3A3A', '#2A2A2A', '#9A9A9A', 'The old ledger screen, grey on grey.');
  const after = image('ledger-after', 1200, 800, '#F4F4F2', '#DDDDD8', '#C8102E', 'The new ledger screen, light with one red total.');
  const stillA = image('signal-still-1', 1600, 900, '#0B0B0B', '#141414', '#C8102E', 'Signal Loss, shot 12: the beacon from the water.');
  const stillB = image('signal-still-2', 1600, 900, '#101418', '#0B0B0B', '#DDDDD8', 'Signal Loss, shot 31: the lighthouse keeper at the window.');
  const posterA = image('poster-1', 1000, 1400, '#ECE4D6', '#161616', '#C8102E', 'Poster one: the Georgian letter ა in red on cream.');
  const posterB = image('poster-2', 1000, 1400, '#161616', '#C8102E', '#ECE4D6', 'Poster two: the letter ბ in cream on black.');
  const posterC = image('poster-3', 1000, 1400, '#C8102E', '#161616', '#ECE4D6', 'Poster three: the letter გ on red.');

  // 5. The pieces. Each facet kind appears at least once; a piece whose slug exists is kept.
  const work = {};
  const published = ((await get(`/api/v1/portfolios/${portfolio}/work?pageSize=100`)).data?.items ?? []);

  async function piece(key, create, spec) {
    const present = published.find(w => w.slug === create.slug);
    if (present) {
      work[key] = present.id;
      log(`  ${create.title} (${create.slug}) exists; kept.`);
      return;
    }
    const { disciplines, tags, facets, cover: coverId, blocks } = await spec();
    const id = idOf(await post(`/api/v1/portfolios/${portfolio}/work`, { ...create, disciplineIds: disciplines }));
    for (const facet of facets) await put(`/api/v1/work/${id}/facets`, facet);
    if (tags?.length) await put(`/api/v1/work/${id}/tags`, { tagIds: tags });
    await put(`/api/v1/work/${id}/cover`, { mediaId: coverId });
    await put(`/api/v1/work/${id}/blocks`, { blocks });
    await post(`/api/v1/work/${id}/publish`);
    work[key] = id;
    log(`  ${create.title} (${create.slug}) published with ${blocks.length} blocks.`);
  }

  const style = (variant, extra = {}) => ({ variant, emphasis: 'Normal', fullBleed: false, ...extra });

  await piece('folio', {
    title: 'Folio', slug: 'folio', start: '2026-07-01', end: null,
    summary: 'This site. A multi-tenant portfolio platform whose backend is the proof of the engineering it presents.',
  }, async () => ({
    disciplines: [discipline.backend], tags: [tag['open-source'], tag.personal], cover: await covers.folio(),
    facets: [{
      type: 'Code', code: {
        technologyIds: [tech.csharp, tech.dotnet, tech['aspnet-core'], tech['ef-core'], tech.angular, tech.typescript, tech.sqlite, tech.xunit],
        repositoryUrl: 'https://github.com/onise555/Portfolio-platform', liveUrl: null, packageUrl: null,
        myRole: 'Sole engineer', teamSize: 1,
        stats: { stars: 0, forks: 0, primaryLanguage: 'C#', lastCommit: '2026-10-03', testCount: 1180, guardrailCount: 42 },
      },
    }],
    blocks: [
      { type: 'RichText', markdown: 'A portfolio has to present three disciplines without becoming a mess. The usual answer is three templates. This one is a renderer: every section and block carries a layout, a motion and a style specification the owner wrote, and the page is what those say.', scrollReveal: false, interactive: false },
      { type: 'Media', mediaId: await covers.folio(), mediaLayout: 'Wide', caption: 'The home page, drawn from the sections array.', scrollReveal: false, interactive: false, style: style('Wide') },
      { type: 'Decision', title: 'Hand-rolled CQRS instead of MediatR', context: 'One hundred and ninety-six use cases, each a sealed handler. A library would have given a pipeline for free.', choice: 'A handler interface and a registrar that finds them by reflection at startup.', tradeoff: 'Cost: cross-cutting behaviour (validation, audit) is an interceptor, not a pipeline step, and it is written once per concern rather than composed.', scrollReveal: false, interactive: false },
      { type: 'Code', language: 'csharp', code: 'public sealed class PublishWorkItemHandler : ICommandHandler<PublishWorkItemCommand>\n{\n    public async Task<Result> Handle(PublishWorkItemCommand c, CancellationToken ct)\n    {\n        var item = await _items.Find(c.Id, ct);\n        if (item is null) return Errors.Work.NotFound;\n        var published = item.Publish(_clock);   // cover + one block, or a stable error code\n        if (published.IsFailure) return published;\n        await _items.Save(item, ct);\n        return Result.Ok();\n    }\n}', highlightRange: '7-8', scrollReveal: true, interactive: false },
      { type: 'Diagram', diagramSource: 'Api -> Application -> Domain\nInfrastructure -> Application\nInfrastructure -> Domain\nGuardrails test every arrow and refuse the build when one points the other way.', interactive: false, steps: ['Request arrives at a Minimal API endpoint', 'The endpoint builds a command and asks the handler', 'The aggregate enforces the invariant', 'The outbox carries the event'], scrollReveal: false },
      { type: 'Metrics', metrics: [{ label: 'Endpoints', value: '202', unit: null }, { label: 'Stable error codes', value: '461', unit: null }, { label: 'Tests', value: '1,180', unit: null }, { label: 'Analyzer warnings', value: '66', unit: null }], scrollReveal: false, interactive: false },
      { type: 'Comparison', beforeMediaId: await before(), afterMediaId: await after(), comparisonMode: 'Slider', caption: 'The work list before and after the index rows.', scrollReveal: false, interactive: false },
      { type: 'Embed', url: 'https://www.youtube.com/watch?v=dQw4w9WgXcQ', embedProvider: 'YouTube', caption: 'A four-minute walkthrough of the admin.', scrollReveal: false, interactive: false },
    ],
  }));

  await piece('ledger', {
    title: 'Ledger', slug: 'ledger', start: '2023-03-01', end: '2024-01-31',
    summary: 'Double-entry bookkeeping for a studio that had none. Settlement went from three days to one.',
  }, async () => ({
    disciplines: [discipline.backend], tags: [tag['client-work']], cover: await covers.ledger(),
    facets: [{
      type: 'Code', code: {
        technologyIds: [tech.csharp, tech.dotnet, tech.postgresql, tech.redis, tech.docker, tech['github-actions']],
        repositoryUrl: null, liveUrl: null, packageUrl: null, myRole: 'Backend lead', teamSize: 3, stats: null,
      },
    }],
    blocks: [
      { type: 'RichText', markdown: 'The first thing to go was the spreadsheet. The second was the nightly batch that reconciled it, which had never once finished before the office opened.', scrollReveal: false, interactive: false },
      { type: 'Metrics', metrics: [{ label: 'Settlement', value: '3 → 1', unit: 'days' }, { label: 'Reconciliation errors', value: '0', unit: 'per month' }, { label: 'Throughput', value: '40k', unit: 'postings/day' }], scrollReveal: false, interactive: false },
      { type: 'Decision', title: 'Postings are immutable', context: 'The old system edited rows in place, so an audit meant reading backups.', choice: 'Every correction is a new posting that references the one it reverses.', tradeoff: 'Cost: the table grows forever and the balance is a query, not a column. Materialised nightly; nobody has noticed.', scrollReveal: false, interactive: false },
      { type: 'Comparison', beforeMediaId: await before(), afterMediaId: await after(), comparisonMode: 'SideBySide', caption: 'The ledger screen, before and after.', scrollReveal: false, interactive: false },
    ],
  }));

  await piece('relay', {
    title: 'Relay', slug: 'relay', start: '2024-04-01', end: '2024-11-30',
    summary: 'One notification gateway for three products: Telegram, email and push behind a single outbox, with the retries written down.',
  }, async () => ({
    disciplines: [discipline.backend], tags: [tag['client-work']], cover: await covers.relay(),
    facets: [{
      type: 'Code', code: {
        technologyIds: [tech.csharp, tech['aspnet-core'], tech.redis, tech.postgresql, tech.docker, tech['github-actions'], tech.xunit],
        repositoryUrl: null, liveUrl: null, packageUrl: null, myRole: 'Backend engineer', teamSize: 2, stats: null,
      },
    }],
    blocks: [
      { type: 'RichText', markdown: 'Three products each had their own way of sending a message, and each had its own way of losing one. Relay is the one way: a row in an outbox, a worker per channel, a dead-letter table that someone reads.', scrollReveal: false, interactive: false },
      { type: 'Diagram', diagramSource: 'Product -> Outbox (Postgres) -> Dispatcher -> Telegram | SMTP | Web push\nFailure -> retry with backoff -> dead letters after five', interactive: false, steps: ['A product writes the row in its own transaction', 'The dispatcher claims a batch with SKIP LOCKED', 'Each channel worker sends and records the attempt', 'Five failures move the row to dead letters'], scrollReveal: false },
      { type: 'Metrics', metrics: [{ label: 'Messages', value: '1.2M', unit: 'per month' }, { label: 'Lost', value: '0', unit: null }, { label: 'p95 latency', value: '340', unit: 'ms' }], scrollReveal: false, interactive: false },
      { type: 'Decision', title: 'Postgres as the queue', context: 'A broker was on the table; the team was two people.', choice: 'The outbox table is the queue. SKIP LOCKED gives us competing consumers for free.', tradeoff: 'Cost: throughput tops out around 2k messages a second on the current box, which is twenty times what the products send.', scrollReveal: false, interactive: false },
    ],
  }));

  await piece('signal', {
    title: 'Signal Loss', slug: 'signal-loss', start: '2025-11-01', end: '2026-02-15',
    summary: 'A lighthouse keeper stops hearing the shipping forecast. Eleven minutes, made from four hundred generated takes.',
  }, async () => ({
    disciplines: [discipline['ai-film']], tags: [tag.personal], cover: await covers.signal(),
    facets: [
      {
        type: 'Film', film: {
          format: 'ShortFilm', role: 'Writer, director, editor', videoId: null, posterId: await covers.signal(),
          durationSeconds: 660, client: null, toolIds: [tool.runway, tool.kling, tool.midjourney, tool.elevenlabs, tool['davinci-resolve']],
          aspect: { width: 21, height: 9 }, spokenLanguage: 'ka', subtitles: ['en'],
          externalUrl: 'https://www.youtube.com/watch?v=dQw4w9WgXcQ',
          credits: [{ role: 'Voice', name: 'Nino K.', attribution: null, url: null }, { role: 'Sound', name: 'Onise', attribution: null, url: null }],
        },
      },
      {
        type: 'Provenance', provenance: {
          summary: 'Every shot was generated from a still, and every still from a reference board. The prompts for the public steps are shown.',
          steps: [
            { order: 0, kind: 'Script', model: 'none', modelVersion: null, prompt: null, negativePrompt: null, seed: null, referenceIds: [], outputId: null, iterations: 6, isPublic: true, notes: 'Six drafts over two weeks. The forecast text is real.' },
            { order: 1, kind: 'Still', model: 'Midjourney', modelVersion: '7', prompt: 'lighthouse interior at night, one lamp, rain on the window, 35mm, muted', negativePrompt: 'text, watermark', seed: 41123, referenceIds: [], outputId: await stillB(), iterations: 38, isPublic: true, notes: null },
            { order: 2, kind: 'Clip', model: 'Kling', modelVersion: '2.1', prompt: 'slow push in, the keeper turns to the radio', negativePrompt: null, seed: null, referenceIds: [await stillB()], outputId: null, iterations: 14, isPublic: false, notes: 'The prompt is private; the still it came from is above.' },
            { order: 3, kind: 'Grade', model: 'DaVinci Resolve', modelVersion: '19', prompt: null, negativePrompt: null, seed: null, referenceIds: [], outputId: await stillA(), iterations: 1, isPublic: true, notes: 'One LUT for the whole film, the red lifted.' },
          ],
        },
      },
    ],
    blocks: [
      { type: 'RichText', markdown: 'The forecast is read four times a day. The film is what happens on the day it is not.', scrollReveal: false, interactive: false },
      { type: 'Media', mediaId: await stillA(), mediaLayout: 'FullBleed', caption: 'Shot 12. The beacon from the water, graded warm.', scrollReveal: false, interactive: false, style: style('Wide', { fullBleed: true }) },
      { type: 'Media', mediaId: await stillB(), mediaLayout: 'Inline', caption: 'Shot 31. The keeper at the window.', scrollReveal: false, interactive: false, style: style('SplitRight') },
      { type: 'Embed', url: 'https://www.youtube.com/watch?v=dQw4w9WgXcQ', embedProvider: 'YouTube', caption: 'The film.', scrollReveal: false, interactive: false },
      { type: 'Decision', title: 'Cut to the voice, not the picture', context: 'Generated footage drifts; a face at second three is not the face at second nine.', choice: 'Record the voice first and cut every shot to under four seconds, so nothing has time to drift.', tradeoff: 'Cost: no long takes anywhere in the film, which is a style imposed by the tool, and the film has to own it.', scrollReveal: false, interactive: false },
    ],
  }));

  await piece('harbour', {
    title: 'Harbour', slug: 'harbour', start: '2026-04-01', end: '2026-05-10',
    summary: 'A ninety-second explainer for a port logistics startup. Generated footage, real numbers.',
  }, async () => ({
    disciplines: [discipline['ai-film']], tags: [tag['client-work']], cover: await covers.harbour(),
    facets: [{
      type: 'Film', film: {
        format: 'Explainer', role: 'Director, editor', videoId: null, posterId: await covers.harbour(), durationSeconds: 92,
        client: 'Harbour Logistics', toolIds: [tool.runway, tool.elevenlabs, tool['davinci-resolve']], aspect: { width: 16, height: 9 },
        spokenLanguage: 'en', subtitles: ['ka'], externalUrl: 'https://vimeo.com/76979871', credits: [],
      },
    }],
    blocks: [
      { type: 'RichText', markdown: 'The brief was a whiteboard photo. The deliverable was ninety seconds a sales team could play on a phone in a warehouse.', scrollReveal: false, interactive: false },
      { type: 'Metrics', metrics: [{ label: 'Length', value: '92', unit: 's' }, { label: 'Turnaround', value: '10', unit: 'days' }, { label: 'Takes generated', value: '140', unit: null }], scrollReveal: false, interactive: false },
    ],
  }));

  await piece('lantern', {
    title: 'Lantern Run', slug: 'lantern-run', start: '2024-09-13', end: '2024-09-15',
    summary: 'A 48-hour jam game: carry a lantern through a cave that only exists where the light falls.',
  }, async () => ({
    disciplines: [discipline.unity], tags: [tag['game-jam'], tag.personal], cover: await covers.lantern(),
    facets: [{
      type: 'Game', game: {
        engine: 'Unity', engineVersion: '6000.0', renderPipeline: 'URP', platforms: ['Web', 'Windows'], status: 'GameJam',
        inputs: ['KeyboardMouse', 'Gamepad'], genre: 'Puzzle platformer', playableUrl: 'https://itch.io/', stores: [{ store: 'Itch', url: 'https://itch.io/' }],
        teamSize: 2, myRole: 'Programmer', jamName: 'Ludum Dare 56', jamPlacement: '41st of 1,200', buildSizeMb: 38, playtime: '15 minutes',
        systems: [
          { order: 0, name: 'Light-carved geometry', problem: 'The cave must exist only where the lantern has been.', approach: 'A render texture accumulates the light; the collider is rebuilt from it every 200ms on a worker.', language: 'csharp', snippet: 'var mask = _lightAccumulator.Read();\n_collider.SetPath(0, Marching.Trace(mask, threshold: 0.4f));', sourceUrl: null, clipId: null },
          { order: 1, name: 'Oil as the clock', problem: 'A timer on screen kills the mood.', approach: 'The lantern radius is the timer; refills are the checkpoints.', language: null, snippet: null, sourceUrl: null, clipId: null },
        ],
        systemNames: ['Light-carved geometry', 'Oil as the clock'],
      },
    }],
    blocks: [
      { type: 'RichText', markdown: 'Forty-eight hours, two people, one mechanic. The cave is drawn by the light, so the level designer is the player.', scrollReveal: false, interactive: false },
      { type: 'Code', language: 'csharp', code: 'void FixedUpdate()\n{\n    _oil -= Time.fixedDeltaTime * burnRate;\n    _light.pointLightOuterRadius = Mathf.Lerp(0.5f, 6f, _oil / maxOil);\n    if (_oil <= 0f) Die();\n}', highlightRange: '4-4', scrollReveal: false, interactive: false },
      { type: 'Decision', title: 'Rebuild the collider, do not raycast', context: 'Raycasting against the light texture every frame was simple and 9ms.', choice: 'Trace the texture to a polygon every 200ms on a worker and swap the collider.', tradeoff: 'Cost: the player can clip a freshly lit edge for up to 200ms. Nobody noticed at the jam; it would matter in a shipped game.', scrollReveal: false, interactive: false },
    ],
  }));

  await piece('posters', {
    title: 'Tbilisi Type', slug: 'tbilisi-type', start: '2025-05-01', end: '2025-06-20',
    summary: 'Three posters, one Georgian letter each, set in Bricolage Grotesque for a type fair.',
  }, async () => ({
    disciplines: [discipline.design], tags: [tag.personal], cover: await covers.posters(),
    facets: [
      { type: 'Design', design: { disciplineId: discipline.design, client: 'Tbilisi Type Fair', toolIds: [tool.figma], deliverables: ['Three A1 posters', 'Social crops'] } },
      { type: 'Gallery', gallery: { items: [{ order: 0, mediaId: await posterA(), caption: 'ა' }, { order: 1, mediaId: await posterB(), caption: 'ბ' }, { order: 2, mediaId: await posterC(), caption: 'გ' }], layout: null } },
    ],
    blocks: [
      { type: 'RichText', markdown: 'The brief was one letter per sheet. The letter chose the colour.', scrollReveal: false, interactive: false },
      { type: 'Media', mediaId: await posterA(), mediaLayout: 'Inline', caption: 'ა, red on cream.', scrollReveal: false, interactive: false, style: style('Inset') },
    ],
  }));

  await put(`/api/v1/portfolios/${portfolio}/showcase`, { workItemIds: [work.folio, work.signal, work.lantern, work.relay] });

  // 5. Skills, by practice, pointing at the pieces that prove them.
  const ref = (key, title, slug) => ({ id: work[key], title, slug });
  await put(`/api/v1/portfolios/${portfolio}/skills`, {
    entries: [
      { technologyId: tech.dotnet, technologyName: null, tier: 'Primary', level: 'Expert', note: null, disciplineIds: [discipline.backend], evidence: [work.folio, work.ledger], evidenceWork: [ref('folio', 'Folio', 'folio'), ref('ledger', 'Ledger', 'ledger')] },
      { technologyId: tech['aspnet-core'], technologyName: null, tier: 'Primary', level: 'Expert', note: null, disciplineIds: [discipline.backend], evidence: [work.folio], evidenceWork: [ref('folio', 'Folio', 'folio')] },
      { technologyId: tech['ef-core'], technologyName: null, tier: 'Primary', level: 'Advanced', note: null, disciplineIds: [discipline.backend], evidence: [work.folio], evidenceWork: [ref('folio', 'Folio', 'folio')] },
      { technologyId: tech.postgresql, technologyName: null, tier: 'Secondary', level: 'Advanced', note: null, disciplineIds: [discipline.backend], evidence: [work.ledger], evidenceWork: [ref('ledger', 'Ledger', 'ledger')] },
      { technologyId: tech.redis, technologyName: null, tier: 'Secondary', level: 'Advanced', note: null, disciplineIds: [discipline.backend], evidence: [work.relay], evidenceWork: [ref('relay', 'Relay', 'relay')] },
      { technologyId: tech.angular, technologyName: null, tier: 'Secondary', level: 'Proficient', note: null, disciplineIds: [discipline.backend], evidence: [work.folio], evidenceWork: [ref('folio', 'Folio', 'folio')] },
      { technologyId: tech.docker, technologyName: null, tier: 'Secondary', level: 'Proficient', note: null, disciplineIds: [discipline.backend], evidence: [], evidenceWork: [] },
      { technologyId: tech.unity, technologyName: null, tier: 'Primary', level: 'Advanced', note: null, disciplineIds: [discipline.unity], evidence: [work.lantern], evidenceWork: [ref('lantern', 'Lantern Run', 'lantern-run')] },
      { technologyId: tech.csharp, technologyName: null, tier: 'Primary', level: 'Expert', note: null, disciplineIds: [discipline.backend, discipline.unity], evidence: [work.folio, work.lantern], evidenceWork: [ref('folio', 'Folio', 'folio'), ref('lantern', 'Lantern Run', 'lantern-run')] },
      { technologyId: tech.python, technologyName: null, tier: 'Secondary', level: 'Familiar', note: 'Pipelines around the generation tools.', disciplineIds: [discipline['ai-film']], evidence: [work.signal], evidenceWork: [ref('signal', 'Signal Loss', 'signal-loss')] },
    ],
  });

  // 6. Testimonials collected elsewhere: published on import. Not repeated on a resumed run.
  for (const t of resumed ? [] : [
    { workItemId: work.ledger, authorName: 'Mariam G.', authorContext: 'Finance lead, Lumen Studio', rating: 5, body: 'We stopped checking the numbers by hand. That is the whole review.', originalDate: '2024-02-10' },
    { workItemId: work.harbour, authorName: 'Dato A.', authorContext: 'Founder, Harbour Logistics', rating: 5, body: 'Ten days from a whiteboard photo to something our sales team actually plays in meetings.', originalDate: '2026-05-14' },
    { workItemId: null, authorName: 'Levan T.', authorContext: 'Jam teammate', rating: 4, body: 'Writes the boring parts first, so the fun parts work on the last night.', originalDate: '2024-09-20' },
  ]) {
    await post(`/api/v1/portfolios/${portfolio}/feedback/import`, t);
  }

  // 7. Two owner pages and a throughline, for the public routes still to be built.
  if (!resumed) {
  const now = idOf(await post(`/api/v1/portfolios/${portfolio}/pages`, { kind: 'Now', slug: 'now', title: 'Now', showInFooter: true, order: 0, showInHeader: false }));
  await put(`/api/v1/pages/${now}/blocks`, { blocks: [
    { type: 'RichText', markdown: 'Finishing this site. Cutting the second film. Reading about outbox patterns that are not mine.', scrollReveal: false, interactive: false },
  ] });
  await post(`/api/v1/pages/${now}/publish`);

  const uses = idOf(await post(`/api/v1/portfolios/${portfolio}/pages`, { kind: 'Uses', slug: 'uses', title: 'Uses', showInFooter: true, order: 1, showInHeader: true }));
  await put(`/api/v1/pages/${uses}/blocks`, { blocks: [
    { type: 'RichText', markdown: 'Rider for .NET. VS Code for everything else. DaVinci Resolve. A 2019 ThinkPad that has outlived two desktops.', scrollReveal: false, interactive: false },
  ] });
  await post(`/api/v1/pages/${uses}/publish`);

  await post(`/api/v1/portfolios/${portfolio}/threads`, {
    slug: 'say-why', title: 'Say why', order: 0,
    claim: 'Whatever the medium, the work explains its own decisions: a stable error code in the API, a shot that is cut short because the tool drifts.',
    evidence: [
      { workItemId: work.folio, disciplineId: discipline.backend, note: 'Four hundred and sixty-one error codes, each naming the cause.', anchorBlockId: null },
      { workItemId: work.signal, disciplineId: discipline['ai-film'], note: 'Every shot under four seconds, and the film says so in its own provenance.', anchorBlockId: null },
      { workItemId: work.lantern, disciplineId: discipline.unity, note: 'The collider rebuild is a documented 200ms cost.', anchorBlockId: null },
    ],
  });

  await post(`/api/v1/portfolios/${portfolio}/publish`);
  log('Pages, a throughline, testimonials; the portfolio is published.');
  } // !resumed
  log('');
  log(`Sign in at /admin with ${EMAIL} / ${PASSWORD}`);
}

main().catch(error => {
  console.error(`Seed stopped: ${error.message}`);
  process.exit(1);
});
