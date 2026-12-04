// VERIFY ONLY (localhost:5133). A second portfolio on the same instance, to show that a site of
// another style is the owner's data and not another frontend: `ilia`, a member of Legion Studio,
// with the six pieces legionstudio.ge shows, in Georgian and English, credited to the studio.
//
// The account is made by the administrator; its password is generated here and kept in
// audits/demo-accounts.json (git-ignored) - never printed. Everything else is done signed in as
// Ilia, through the owner API the admin itself calls - the theme and the layout included: they are
// the calls the Theme and Layout screens make, and Ilia changes either there. No line of the site
// knows about Ilia. Run it again and it adds only what is missing. The covers are fetched from
// legionstudio.ge at run time and not kept in the repo.
//
//   node tools/verify/demo-ilia.mjs     (the verify API on :5133; then the site: the folio-app-ilia config)
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { randomBytes } from 'node:crypto';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const HERE = dirname(fileURLToPath(import.meta.url));
const FILE = join(HERE, 'audits', 'demo-accounts.json');
const API = 'http://localhost:5133';
if (!API.startsWith('http://localhost:')) throw new Error('verify only');
const ADMIN = { email: 'onise@example.com', password: 'correct horse battery staple' };
const LEGION = 'https://legionstudio.ge';

// ---------------------------------------------------------------------------------------------
// One client per account: its own cookies and its own antiforgery token.

function client() {
  const jar = new Map();
  const remember = r => {
    for (const line of r.headers.getSetCookie?.() ?? []) {
      const [pair] = line.split(';'); const eq = pair.indexOf('=');
      jar.set(pair.slice(0, eq).trim(), pair.slice(eq + 1).trim());
    }
  };
  async function call(method, path, body, { form = false, expect } = {}) {
    const headers = { Accept: 'application/json' };
    if (jar.size) headers.Cookie = [...jar].map(([k, v]) => `${k}=${v}`).join('; ');
    if (jar.has('XSRF-TOKEN')) headers['X-XSRF-TOKEN'] = jar.get('XSRF-TOKEN');
    let payload;
    if (form) payload = body;
    else if (body !== undefined) { headers['Content-Type'] = 'application/json'; payload = JSON.stringify(body); }
    const r = await fetch(API + path, { method, headers, body: payload });
    remember(r);
    const text = await r.text();
    let data = null;
    if (text) { try { data = JSON.parse(text); } catch { data = text; } }
    const ok = expect ? expect.includes(r.status) : r.ok;
    if (!ok) throw new Error(`${method} ${path} → ${r.status} ${data?.code ?? ''} ${data?.detail ?? data?.title ?? ''}`.trim());
    return { status: r.status, data, location: r.headers.get('location') };
  }
  const api = {
    get: (p, o) => call('GET', p, undefined, o), post: (p, b, o) => call('POST', p, b, o),
    put: (p, b, o) => call('PUT', p, b, o),
    async signIn(email, password) {
      await api.get('/api/v1/auth/me', { expect: [200, 401] });   // any read hands out the XSRF-TOKEN cookie
      await api.post('/api/v1/auth/login', { email, password, rememberMe: false });
    },
  };
  return api;
}

function idOf(result) {
  if (typeof result.data === 'string' && /^[0-9a-f-]{36}$/i.test(result.data)) return result.data;
  if (result.data?.id) return result.data.id;
  const tail = result.location?.split('/').pop();
  if (tail && /^[0-9a-f-]{36}$/i.test(tail)) return tail;
  throw new Error(`No id in the answer: ${JSON.stringify(result.data).slice(0, 120)}`);
}

const log = line => console.log(line);

// ---------------------------------------------------------------------------------------------
// The account, made once by the administrator.

const account = existsSync(FILE) ? JSON.parse(readFileSync(FILE, 'utf8')) :
  { email: 'ilia@example.test', displayName: 'ილია', role: 'Owner', password: randomBytes(18).toString('base64url') };
mkdirSync(dirname(FILE), { recursive: true });
writeFileSync(FILE, JSON.stringify(account, null, 1));

const admin = client();
await admin.signIn(ADMIN.email, ADMIN.password);
const users = (await admin.get('/api/v1/users')).data;
if (!(users.items ?? users).some(u => u.email === account.email)) {
  await admin.post('/api/v1/users', { email: account.email, displayName: account.displayName, password: account.password, role: account.role });
  log('Account created (password in audits/demo-accounts.json).');
} else log('Account exists.');

// The shared taxonomy: found by name, created where missing. The administrator makes it, as the
// admin's taxonomy screens do; any owner then points at it.
async function findOrCreate(path, items) {
  const have = (await admin.get(path)).data ?? [];
  const out = {};
  for (const item of items) {
    const hit = have.find(x => x.name === item.name || (item.slug && x.slug === item.slug));
    out[item.key] = hit ? hit.id : idOf(await admin.post(path, item.body));
  }
  return out;
}
const discipline = await findOrCreate('/api/v1/disciplines', [
  { key: 'web', name: 'Web', slug: 'web', body: { slug: 'web', name: 'Web', order: 10 } },
  { key: 'video', name: 'Video', slug: 'video', body: { slug: 'video', name: 'Video', order: 11 } },
  { key: 'unity', name: 'Unity', slug: 'unity', body: { slug: 'unity', name: 'Unity', order: 2 } },
]);
const tech = await findOrCreate('/api/v1/technologies', [
  ['angular', 'Angular', 'Framework'], ['aspnet', 'ASP.NET Core', 'Framework'], ['sqlserver', 'SQL Server', 'Database'],
  ['html', 'HTML', 'Language'], ['css3', 'CSS', 'Language'], ['javascript', 'JavaScript', 'Language'], ['bootstrap', 'Bootstrap', 'Framework'],
].map(([key, name, category]) => ({ key, name, body: { slug: key, name, category } })));

// ---------------------------------------------------------------------------------------------
// Everything else as Ilia.

const ilia = client();
await ilia.signIn(account.email, account.password);
const mine = (await ilia.get('/api/v1/portfolios')).data ?? [];
let portfolio = mine.find(p => p.slug === 'ilia')?.id;
const fresh = !portfolio;
if (fresh) {
  portfolio = idOf(await ilia.post('/api/v1/portfolios', {
    slug: 'ilia', fullName: 'ილია', headline: 'Legion Studio: საიტი, ვიდეო და რეკლამა ერთი გუნდისგან.', email: account.email,
  }));
  log('Portfolio `ilia` created.');
}

// A picture from legionstudio.ge, uploaded once: a second run finds it in Ilia's library by its
// alt text instead of uploading it again.
async function picture(id, alt) {
  const found = (await ilia.get(`/api/v1/media?kind=Image&page=1&size=100`)).data;
  const hit = (found?.items ?? found ?? []).find(m => m.altText === alt);
  if (hit) return hit.id;
  const r = await fetch(`${LEGION}/uploads/${id}.webp`, { headers: { 'User-Agent': 'Mozilla/5.0' } });
  if (!r.ok) throw new Error(`picture ${id} → ${r.status}`);
  const bytes = new Uint8Array(await r.arrayBuffer());
  const form = new FormData();
  form.append('file', new Blob([bytes], { type: 'image/webp' }), `${id}.webp`);
  form.append('altText', alt);
  return (await ilia.post('/api/v1/media/upload', form, { form: true })).data.id;
}

// Georgian is the site's own language; English is the translation.
await ilia.put(`/api/v1/portfolios/${portfolio}/locale`, { locale: 'ka' });

await ilia.put(`/api/v1/portfolios/${portfolio}/professions`, { entries: [
  { slug: 'web', title: 'Websites', headline: 'საიტები და ვებ-აპლიკაციები, დიზაინით.', disciplineIds: [discipline.web], isDefault: true },
  { slug: 'video', title: 'Video', headline: 'სარეკლამო ვიდეო, 3D და AI ვიდეო, მონტაჟი.', disciplineIds: [discipline.video, discipline.unity], isDefault: false },
] });

await ilia.put(`/api/v1/portfolios/${portfolio}/profile`, {
  fullName: 'ილია',
  headline: 'Legion Studio: საიტი, ვიდეო და რეკლამა ერთი გუნდისგან.',
  bio: 'Legion Studio-ს გუნდში ვარ. ვქმნით საიტებს, ვებ-აპლიკაციებს, დიზაინს, სარეკლამო ვიდეოებს და ვმართავთ რეკლამას. ერთი გუნდი, ერთი საუბარი, ერთი ვადა. აქ ნაჩვენები ნამუშევრები გუნდის საერთოა.',
  // The first portrait on legionstudio.ge/ka/team, the one beside Ilia's name.
  avatarId: await picture('98aaa42df37e400abefb67d6c2f4ba5e', 'ილია, პორტრეტი: თეთრ პერანგში, ღია ფერის კედლის ფონზე.'),
  location: 'თბილისი', availability: 'OpenToFreelance', availabilityNote: null,
});

await ilia.put(`/api/v1/portfolios/${portfolio}/translations/en`, {
  headline: 'Legion Studio: websites, video and ads from one team.',
  bio: 'I am part of the Legion Studio team. We build websites and web apps, design interfaces, shoot commercials and run ad campaigns. One team, one brief, one deadline. The work shown here is the team\'s.',
  availabilityNote: null, sectionTitles: null, responseTime: null, location: 'Tbilisi',
  faces: {
    web: { headline: 'Websites and web apps, with their design.', bio: null },
    video: { headline: 'Video ads, 3D and AI video, editing.', bio: null },
  },
});

await ilia.put(`/api/v1/portfolios/${portfolio}/contact`, {
  email: 'info@legionstudio.ge', phone: null, bookingUrl: null,
  socials: [
    { kind: 'Website', label: 'Legion Studio', url: `${LEGION}/ka` },
    { kind: 'YouTube', label: null, url: 'https://www.youtube.com/@legionstudioge' },
    { kind: 'Upwork', label: null, url: 'https://www.upwork.com/agencies/2124265870212551813/' },
    { kind: 'Other', label: 'Instagram', url: 'https://www.instagram.com/legionstudio.ge/' },
    { kind: 'Other', label: 'Facebook', url: 'https://www.facebook.com/legionstudio.ge' },
  ],
});
log('Profile, faces, English translation and contact set.');

// ---------------------------------------------------------------------------------------------
// The six pieces. Texts are legionstudio.ge's own, in both languages. Dates are the earliest
// public trace of each piece: the GitHub repository, the YouTube upload, the live site's
// Last-Modified, or the day its pictures went up on legionstudio.ge.

const text = (markdown) => ({ type: 'RichText', markdown, scrollReveal: false, interactive: false });
const embed = (id, caption) => ({ type: 'Embed', url: `https://www.youtube.com/watch?v=${id}`, embedProvider: 'YouTube', caption, scrollReveal: false, interactive: false });
const code = (technologyIds, liveUrl) => ({ type: 'Code', code: { technologyIds, repositoryUrl: null, liveUrl, packageUrl: null, myRole: null, teamSize: null, stats: null } });
const film = (format, role, seconds, [w, h], videoId) => ({ type: 'Film', film: {
  format, role, videoId: null, posterId: null, durationSeconds: seconds, client: null, toolIds: [],
  aspect: { width: w, height: h }, spokenLanguage: null, subtitles: [], externalUrl: `https://www.youtube.com/watch?v=${videoId}`, credits: [],
} });

const PIECES = [
  {
    slug: 'alljob', start: '2026-11-26', end: null, disciplines: [discipline.web],
    cover: ['2155f3d27ece4d03a7000f8be7076342', 'AllJobs-ის მთავარი გვერდი ლეპტოპსა და ტელეფონზე: ძებნა „იპოვე შენი სამუშაო ადგილი“ ფილტრებით, თეთრ ფონზე მწვანე ღილაკებით.'],
    facets: [code([tech.angular, tech.aspnet, tech.sqlserver], null)],
    ka: {
      title: 'AllJobs: სამუშაოს ძებნის პორტალი', summary: 'ვაკანსიები, კომპანიების გვერდები და CV-ის შემქმნელი ერთ პლატფორმაზე.',
      blocks: [
        text('სამუშაოს მაძიებლებისა და დამსაქმებლების პლატფორმა. მომხმარებელი ეძებს ვაკანსიებს სფეროს, ქალაქისა და გამოცდილების მიხედვით, ქმნის CV-ს პირდაპირ საიტზე და ეხმიანება განცხადებას. კომპანიებს აქვთ საკუთარი გვერდი და განცხადებების მართვა.'),
        text('საიტი მუშაობს ქართულად და ინგლისურად, ღია და მუქ რეჟიმში, კომპიუტერსა და ტელეფონზე. ტექნოლოგიები: Angular, ASP.NET Core, SQL Server. პროექტი გაშვების პროცესშია.'),
      ],
    },
    en: {
      title: 'AllJobs: job search portal', summary: 'Vacancies, company pages and a CV builder on one platform.',
      blocks: [
        text('A platform for job seekers and employers. Users search vacancies by field, city and experience, build a CV on the site and apply. Companies get their own page and manage their postings.'),
        text('Georgian and English, light and dark mode, desktop and mobile. Built with Angular, ASP.NET Core and SQL Server. The project is being prepared for launch.'),
      ],
    },
  },
  {
    slug: 'santeknika', start: '2026-11-26', end: '2026-11-26', disciplines: [discipline.web],
    cover: ['e496ae4d953b4735881e0ca6e4865625', 'სანტექნიკური სერვისის საიტი ლეპტოპსა და ტელეფონზე: მუქი ზურმუხტისფერი პირველი ეკრანი სათაურით, ზარის ღილაკით და სამი ციფრით.'],
    facets: [code([tech.html, tech.css3, tech.javascript], 'https://santeknika24.netlify.app')],
    ka: {
      title: 'სანტექნიკური სერვისის საიტი', summary: '24/7 გამოძახება და ზარი ერთი შეხებით.',
      blocks: [text('სადემონსტრაციო პროექტი ადგილობრივი სერვისის ბიზნესისთვის. მთავარი მიზანი ერთია: სტუმარმა რაც შეიძლება სწრაფად დარეკოს. ტელეფონის ნომერი და ზარის ღილაკი პირველივე ეკრანზეა, ქვემოთ კი სერვისების სია, გამოცდილება და გარანტია. Google-ის ტესტში SEO-ს ქულა 100-ია.')],
    },
    en: {
      title: 'Plumbing service website', summary: '24/7 call-out and one-tap calling.',
      blocks: [text('A demo project for a local service business. One goal: get the visitor to call as fast as possible. The phone number and call button are on the first screen, followed by services, experience and guarantee. Scores 100 for SEO in Google\'s test.')],
    },
  },
  {
    slug: 'restaurant', start: '2026-11-23', end: '2026-11-23', disciplines: [discipline.web],
    cover: ['e88ac69d575d469eb6f2f1c4b7f93a1b', 'რესტორნის მენიუ ლეპტოპსა და ტელეფონზე: კერძები თასებში მუქ, წითლად მოხატულ ფონზე, კატეგორიების ჩანართები და ჩხირები.'],
    facets: [code([tech.html, tech.css3, tech.javascript, tech.bootstrap], 'https://restaurant-one-zeta.vercel.app')],
    ka: {
      title: 'რესტორნის ონლაინ მენიუ', summary: 'მენიუ ფილტრებით და კალათით.',
      blocks: [text('სადემონსტრაციო პროექტი რესტორნისთვის. კერძები დაყოფილია კატეგორიებად, სტუმარი ფილტრავს სიცხარის, თხილისა და ვეგანური კერძების მიხედვით და არჩეულს კალათაში ამატებს.')],
    },
    en: {
      title: 'Restaurant online menu', summary: 'A menu with filters and a cart.',
      blocks: [text('A demo project for a restaurant. Dishes are grouped by category; guests filter by spiciness, nuts and vegan options and add what they choose to a cart.')],
    },
  },
  {
    slug: 'georgian-knight', start: '2026-11-17', end: '2026-11-17', disciplines: [discipline.unity],
    cover: ['73f24b480d3c443cbc972cd64e7be4e7', 'თამაშის კადრი: რაინდი ბალახიან ფერდობზე ცხენოსან მეომრებს ებრძვის ნაცრისფერი ცის ქვეშ, ეკრანზე სიცოცხლის ზოლი და უნარების ნიშნები.'],
    // Neither page names a platform or a release state, and the facet needs both: Windows and Demo
    // are this script's reading of a desktop project played on keyboard, mouse and gamepad, and
    // Ilia corrects them in the editor if they are wrong.
    facets: [{ type: 'Game', game: {
      engine: 'Unity', engineVersion: '6000.0', renderPipeline: 'URP', platforms: ['Windows'], status: 'Demo',
      inputs: ['KeyboardMouse', 'Gamepad'], genre: null, playableUrl: null, stores: [], teamSize: null, myRole: null,
      jamName: null, jamPlacement: null, buildSizeMb: null, playtime: null, systems: [], systemNames: [],
    } }],
    ka: {
      title: '„ქართველი რაინდი“: ვიდეო თამაში', summary: 'მესამე პირის საბრძოლო თამაში დიდგორის ბრძოლაზე (1121).',
      blocks: [
        text('თამაში Unity 6-ზე: ხმლითა და ფარით ბრძოლა სელჩუკთა ლაშქრის წინააღმდეგ სამ შემოტევად, შესავალი ფილმი, მენიუ ქართულად და ინგლისურად, მართვა კლავიატურით და პულტით.\n\nკოდი: [github.com/onise555/Georgian-Knight](https://github.com/onise555/Georgian-Knight)'),
        embed('6A1xfw6LP4A', '„ქართველი რაინდი“'),
      ],
    },
    en: {
      title: '"Georgian Knight": video game', summary: 'A third-person combat game about the Battle of Didgori (1121).',
      blocks: [
        text('A game built in Unity 6: sword-and-shield combat against the Seljuk army over three assaults, an intro film, menus in Georgian and English, keyboard and gamepad controls.\n\nCode: [github.com/onise555/Georgian-Knight](https://github.com/onise555/Georgian-Knight)'),
        embed('6A1xfw6LP4A', '"Georgian Knight"'),
      ],
    },
  },
  {
    slug: 'burger-ad', start: '2026-11-26', end: '2026-11-26', disciplines: [discipline.video],
    cover: ['0675844125ef4a81867d1949be3745f6', 'რეკლამის სამი ვერტიკალური კადრი: ბურგერის ფენები ჰაერში იშლება, ერთდება და ბოლოს მზა ბურგერი წარწერით „Burger Paradise“.'],
    facets: [film('Ad', 'FullProduction', 40, [9, 16], 'mc6nGR9AtME')],
    ka: {
      title: '„Burger Paradise“: ბურგერის სარეკლამო ვიდეო', summary: '40-წამიანი ვერტიკალური რეკლამა: ბურგერი ინგრედიენტებიდან ეწყობა კადრში.',
      blocks: [
        text('პროდუქტის სარეკლამო ვიდეო სოციალური ქსელებისთვის. კატლეტი ტაფაზე იწვება, ინგრედიენტები სათითაოდ ჩნდება ქართული წარწერებით და ჰაერში ეწყობა მზა ბურგერად, ბოლოს კი ბრენდის ლოგო ჩანს.\n\nფორმატი: 9:16, Reels-ისა და TikTok-ისთვის.'),
        embed('mc6nGR9AtME', '„Burger Paradise“'),
      ],
    },
    en: {
      title: '"Burger Paradise": burger ad video', summary: 'A 40-second vertical ad: the burger builds itself from its ingredients.',
      blocks: [
        text('A product ad for social media. The patty sizzles in the pan, the ingredients appear one by one with Georgian labels and assemble in mid-air into the finished burger, ending on the brand logo.\n\nFormat: 9:16, for Reels and TikTok.'),
        embed('mc6nGR9AtME', '"Burger Paradise"'),
      ],
    },
  },
  {
    slug: 'gorilla-documentary', start: '2026-11-26', end: '2026-11-26', disciplines: [discipline.video],
    cover: ['7ff3b42753d04c2b84a4840a52a3d637', 'ვერცხლისფერზურგა გორილა ფეხზე დგას ბილიკზე ნისლიან ტროპიკულ ტყეში.'],
    facets: [film('Documentary', 'Editor', 720, [16, 9], 'YJE6b6TU1Lw')],
    ka: {
      title: 'დოკუმენტური ვიდეო გორილებზე', summary: '12-წუთიანი დოკუმენტური ვიდეო YouTube-ისთვის.',
      blocks: [
        text('გრძელი ფორმატის დოკუმენტური ვიდეო ვერცხლისფერზურგა გორილაზე: კადრების შერჩევა და მონტაჟი, ტიტრები და ციფრებიანი ინფოგრაფიკა ერთ სტილში.\n\nფორმატი: 16:9, YouTube-ისთვის.'),
        embed('YJE6b6TU1Lw', 'დოკუმენტური ვიდეო გორილებზე'),
      ],
    },
    en: {
      title: 'Documentary video about gorillas', summary: 'A 12-minute documentary video for YouTube.',
      blocks: [
        text('A long-form documentary video about the silverback gorilla: footage selection and editing, titles and number-driven infographics in one style.\n\nFormat: 16:9, for YouTube.'),
        embed('YJE6b6TU1Lw', 'Documentary video about gorillas'),
      ],
    },
  },
];

const present = (await ilia.get(`/api/v1/portfolios/${portfolio}/work?pageSize=100`)).data?.items ?? [];
for (const p of PIECES) {
  const found = present.find(w => w.slug === p.slug);
  if (found?.state === 'Published') { log(`  ${p.slug} published already; kept.`); continue; }
  // A draft is a run that stopped half way: every step below is a PUT, so it is finished in place.
  const id = found?.id ?? idOf(await ilia.post(`/api/v1/portfolios/${portfolio}/work`, {
    title: p.ka.title, summary: p.ka.summary, slug: p.slug, start: p.start, end: p.end, disciplineIds: p.disciplines,
  }));
  for (const facet of p.facets) await ilia.put(`/api/v1/work/${id}/facets`, facet);
  await ilia.put(`/api/v1/work/${id}/cover`, { mediaId: await picture(...p.cover) });
  await ilia.put(`/api/v1/work/${id}/blocks`, { blocks: p.ka.blocks });
  await ilia.put(`/api/v1/work/${id}/translations/en`, { title: p.en.title, summary: p.en.summary });
  await ilia.put(`/api/v1/work/${id}/translations/en/blocks`, { blocks: p.en.blocks });
  await ilia.post(`/api/v1/work/${id}/publish`);
  log(`  ${p.slug} published.`);
}

// ---------------------------------------------------------------------------------------------
// The look: legionstudio.ge's own - a night page, one lime accent filling the main button, Space
// Grotesk over Inter, round corners. The site opens in the night, as the studio's does; a reader
// who asks for the day in the header gets a day palette in the same voice, the lime darkened to an
// olive that reads on white (4.7:1 on the page, its label 5:1).

const night = { background: '#0B0B0C', surface: '#141516', text: '#F2F2EE', mutedText: '#B4B8AE', accent: '#C6F432', border: '#2C2E30' };
const day = { background: '#F7F8F3', surface: '#FFFFFF', text: '#15171A', mutedText: '#5B6057', accent: '#4D7C0F', border: '#DADDD3' };
const look = {
  light: day, dark: night, defaultScheme: 'Dark', primaryFill: 'Accent',
  heading: { name: 'Space Grotesk', fallback: 'Sans' }, body: { name: 'Inter', fallback: 'Sans' },
  typeScale: [17, 20, 25, 32, 40, 52], spacing: [4, 8, 16, 24, 40, 64, 104], radius: [0, 12, 28, 999],
  motion: { smallMs: 150, mediumMs: 300, largeMs: 500, easing: 'Standard', intensity: 'Standard' },
};
const themes = (await ilia.get(`/api/v1/portfolios/${portfolio}/themes`)).data ?? [];
let theme = (themes.items ?? themes).find(t => t.name === 'Legion')?.id;
if (theme) await ilia.put(`/api/v1/themes/${theme}`, { name: 'Legion', theme: look });
else theme = idOf(await ilia.post(`/api/v1/portfolios/${portfolio}/themes`, { name: 'Legion', theme: look }));
await ilia.put(`/api/v1/portfolios/${portfolio}/theme`, { themeId: theme });
log('Theme "Legion" made and applied.');

// The layout, Legion's and not the sheet's: the work as a slider of glass cards - two and a bit on
// a laptop, one and the edge of the next on a phone - and the bio and the contact as rounded
// panels on the surface colour. The skills and references bands are off: the studio's site has
// neither. Every value here is one the Layout screen offers.
const track = (property, from, to) => ({ property, durationMs: 400, delayMs: 0,
  keyframes: [{ at: 0, value: from, easing: { kind: 'Standard', bezier: null, spring: null } }, { at: 1, value: to, easing: null }] });
const fade = { trigger: 'OnInView', tracks: [track('Opacity', 0, 1)], stagger: null, scroll: null, reducedMotionFallback: null };
const rise = { trigger: 'OnInView', tracks: [track('Opacity', 0, 1), track('TranslateY', 24, 0)],
  stagger: { stepMs: 80, from: 'First', order: 'Sequential' }, scroll: null, reducedMotionFallback: fade };
const panel = { tag: 'Section', fontStep: null, textRole: null, backgroundRole: 'Surface', paddingStep: 5, marginStep: null,
  radiusStep: 2, shadowStep: null, maxWidthPx: null, align: null };
const slider = {
  primitive: 'Carousel', grid: null,
  carousel: { axis: 'Horizontal', loop: false, snapAlign: 'Start', perspectivePx: 0, depth: 0, autoplayMs: null, dragInertia: 0.5,
    tiltDeg: 0, wheel: 'ScrollPage', reflection: false, floorShadow: true, dimBack: 0.4, frontScale: 1.03 },
  scene: null, sticky: null, responsive: [],
};
const glass = { shell: 'Glass', aspect: { width: 16, height: 9 }, mediaFit: 'Cover', slots: ['Media', 'Title', 'Summary', 'Meta', 'Actions'],
  sizing: { minPx: 440, maxPx: 560 }, enter: null, hover: null, press: null, titleFontStep: 2 };
const sections = ((await ilia.get(`/api/v1/portfolios/${portfolio}`)).data.content.sections).sort((a, b) => a.order - b.order);
const KEEP = ['kind', 'key', 'order', 'isVisible', 'title', 'filter', 'lens', 'faces', 'layout', 'motion', 'style', 'card'];
await ilia.put(`/api/v1/portfolios/${portfolio}/sections`, { sections: sections.map((s, order) => {
  const x = Object.fromEntries(KEEP.map(k => [k, s[k] ?? null]));
  x.order = order;
  if (s.key === 'work') { x.layout = slider; x.card = glass; x.motion = rise; x.style = null; }
  if (s.key === 'about' || s.key === 'contact') { x.style = panel; x.motion = rise; }
  if (s.key === 'skills' || s.key === 'testimonials') x.isVisible = false;
  return x;
}) });
log('Layout: the work as a slider of glass cards, the bio and the contact as panels; skills and references off.');

await ilia.post(`/api/v1/portfolios/${portfolio}/publish`, undefined, { expect: [200, 202, 204, 409] });
log('Portfolio published. The site: the folio-app-ilia launch configuration, http://localhost:4201');
