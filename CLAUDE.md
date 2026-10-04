# Folio — project brief for Claude Code

Read this first. It tells you what exists, what the rules are, and what to build next.

## What this is

A multi-tenant portfolio platform for Onise Tsotskhalashvili: backend engineer, AI filmmaker,
Unity developer, based in Tbilisi. The site has to present three disciplines without
becoming a mess, and it doubles as the proof of the engineering behind it.

## Repositories

| Path | What |
|---|---|
| `folio/` | ASP.NET Core 8 backend, twelve projects. Closed against both plans; see `docs/SPEC-AUDIT.md` for the four verification passes and `docs/OWNERSHIP.md` for which document governs what. |
| `folio-app/` | Angular 20 workspace, zoneless, SSR. Public: Home / Work / `work/{slug}` (the case study, all eight block kinds, the facet rail, related) / About / Contact (both forms), the section host and all ten section kinds, the profession switch, the Orbit wheel (from five pieces), the platform section, `FIELD-COVERAGE.md` and its guardrail. Owner (`/admin`, client-rendered, cookie + XSRF): sign in, the work list with publish/take down, the work editor (basics, cover upload, every block kind), the profile and faces editor. The design library (`projects/design`) exports `folio-work-card`, `folio-orbit`, `folio-icon` and the theme applier |

## Backend, already built

- **Domain**: 195 types, 70 enums. Twenty-two aggregates, strongly typed ids, invariants in constructors.
- **Application**: 225 use cases, hand rolled CQRS, no MediatR. One sealed handler each.
- **Infrastructure**: EF Core 8, TPH for WorkItem, outbox, audit interceptor, reference guard.
- **Api**: 238 Minimal API endpoints, 513 stable error codes, cookie auth `SameSite=Strict`, unknown JSON members refused.
- **Visits** (SPEC §4, §23): anonymous ingestion at `POST /api/v1/public/portfolios/{slug}/visits`,
  an engagement score with configurable weights (`Visits:Weights`, `Visits:HighIntentThreshold`),
  `HighIntentVisitor` raised once per session into the outbox, hourly daily rollups and a ninety-day
  retention sweep (`Visits:RollupInterval`, `Visits:RetentionDays`), owner summary and sessions
  reads, and an SSE live stream. No IP, no cookie, no fingerprint: the country is `CF-IPCountry`,
  the referrer is a host, the viewport is a bucket; `VisitRules` holds the tables to that.
- **Verification**: four suites, all passing; per-suite counts in `docs/VERIFICATION.md`. Guardrails
  assert dependency direction, EF model shape, DI resolution and live HTTP reachability.
  `dotnet test` runs all of them through an xUnit adapter that executes each suite as its own
  process; `run-tests.ps1` / `run-tests.sh` is what writes `docs/VERIFICATION.md`.
  A clean build emits 1324 analyzer warnings across 63 distinct rules: 402 in `src/`, 910 in the
  test projects. Three third-party analyzers (Sonar, Meziantou, Roslynator) run beside the
  compiler's own; `folio/analyzer-ceiling.txt` is the ratchet.

Full inventory in `BACKEND-MAP.md`.

## The parts that shape the frontend

**Three work subtypes, three presentations.** `SoftwareProject` (techStack, repositoryUrl,
liveUrl), `MediaProduction` (video, duration, role, client, tools), `DesignWork` (discipline,
client, gallery). They must not share one card component.

**Eight block types**, embedded as JSON in the work item: RichText, Media, Code, Diagram,
Comparison, Decision, Metrics, Embed. Each carries `Order` (contiguous, enforced) and
`Variant` (Default, Wide, Inset, SplitLeft, SplitRight).

**The composition engine.** Every section and block carries a `LayoutSpec`, `MotionSpec` and
`StyleSpec` authored by the owner. Nine layout primitives (Stack, Grid, Masonry, Split,
Carousel, Scene3D, Marquee, Orbit, Sticky), five card shells (Flat, Elevated, Outlined,
Glass, Bare), six card slots, seven motion triggers, per breakpoint `ResponsiveOverride`.
**This is why the frontend is a renderer, not a template.**

**Audience lens.** Recruiter, Engineer, Client. Sections appear and disappear, not merely
reorder: `/architecture` is in the header under Engineer and absent under Client. Stored in
localStorage, carried in `?lens=`, and a ShareLink sets its own default.

## Invariants the UI must respect, not re-implement

- An image cannot exist without alt text.
- A palette below WCAG AA on both background and surface cannot be saved.
- A motion spec that animates outside Opacity, Brightness, Saturate needs a reduced-motion
  fallback or the domain refuses it.
- Publish requires a cover and at least one block.
- Feedback moves Pending to Published only; a reply before approval is refused.
- Showcase caps at four.
- Shared taxonomy and media cannot be deleted while referenced (409 with a count).

The frontend surfaces these, it never duplicates the check.

## Data flow, which decides the layout

- **Home**: two parallel reads (portfolio, work list). Feedback is separate and paged, so it
  belongs low on the page.
- **Case study**: one read. Blocks travel with the item, no waterfall, so heavy content above
  the fold is free.
- **Showcase**: ids into the work list already fetched. Featuring costs nothing extra.
- **Theme**: a separate aggregate. Tokens must be inlined server side or the first paint flips.
- **Skills**: store TechnologyId, resolved to names in one batch. They render with the profile.

## Design decisions already made

- One family, Bricolage Grotesque, in every role — its optical-size axis makes it a text cut
  at 16px and a display cut at 48px — with Noto Sans Georgian by `unicode-range` so an English
  headline and a Georgian one sit on the same line at the same size. JetBrains Mono inside code
  blocks only, never as a label. See `folio-app/src/styles/typography.css`. The earlier
  display-serif-over-sans pairing on warm paper was the generic default of generated tooling
  and was replaced for that reason.
- Grey paper `#F4F4F2`, ink `#161616`, hairlines `#DDDDD8`, one accent `#C8102E` — the beacon
  red from the Signal Loss cover (5.3:1). These are read from `folio-app/src/styles/tokens.css`,
  which is the only place they are decided. Dark mode: `#111111` / `#ECECE8` / `#FF4D57`.
- Type is a major third: body 16–17px, section headings 23–25px, page titles 34–40px, the name
  42–52px. Nothing on a page is larger than the name. No tracked capitals, no monospace labels,
  no arrows on links: those are template chrome, not design.
- Reading column 62ch. Spacing on an 8px rhythm, nothing between steps.
- Index rows instead of card grids on the public site. Hover: underline sweeps left to right,
  siblings drop to 44% opacity.
- One motion idea: content rises 14px over 700ms, 60ms stagger. Transform and opacity only.
- No breadcrumbs (three levels total), no skill percentage bars (the API returns a level),
  no carousels on the home page, no cookie banner (nothing to consent to).

## Naming

`/work` not `/projects`. `/method` not `/about`. "References" not "Testimonials".
"Cost" not "Trade-offs". Contact is not in the nav; the email is the footer at display size.
No exclamation marks. Errors name the cause and the remedy in one sentence.

## Which plan to follow

`docs/OWNERSHIP.md` is the rule (BUILD-PLAN task D7). Two halves:

**Code > generated > written.** When a document disagrees with the running system, the document
is stale — not up for discussion. `DocumentationRules` enforces this on every run.

**One question, one document.** Structure → `ARCHITECTURE.html`. Behaviour → `SPEC.md`. Order →
`BUILD-PLAN.html` (134 tasks, S0–S7; S7 is the closing stage that took the backend to the whole of both plans). Reality → the code and `/api/v1/public/architecture`.
`SCHEMA.html` is a record of intent, superseded by ARCHITECTURE where they disagree.

## Known gaps, in priority order

The backend is closed against both plans. What remains needs something this repository does not
have rather than more code:

1. **Never run on CI.** The remote exists and `verify.yml` is pushed on every commit, and every
   run since September has ended in `startup_failure` under a synthetic workflow GitHub names
   `BuildFailed` - before the file is read, which is what Actions disabled for the repository or a
   spending limit looks like. Only the owner can switch it on (DEPLOYMENT.md §10, BUILD-PLAN C46).
   "Green" means green on one machine.
2. **Every integration is unexercised.** Telegram, SMTP, Twilio, web push, Redis, OTLP, Sentry,
   Turnstile, Cloudflare, GitHub, the embeddings endpoint and the model each read a configuration
   section and disable themselves when it is absent (ADR-25). Each is proved against a scripted
   transport; none has spoken to a real endpoint.
3. **77 of 82 identifier columns have no foreign key.** Aggregates reference each other by id
   only; the five FKs that exist are the projection tables cascading from `WorkItems`.
   Referential integrity lives in `ReferenceGuard`, which loads the tables it checks into memory.
4. **Every domain event has a subscriber and every notification kind a raiser.** Two of them
   still wait on the outside world: `BuildFailed` on a signed delivery at
   `/api/v1/ops/build-failed`, and the Telegram webhook on `setWebhook` being pointed at
   `/api/v1/telegram/webhook`. `HighIntentVisitor` is raised by the visitor module itself.
5. **Fault injection runs only where Docker is.** `FaultInjectionTests` stops a real Redis and a
   real SQL Server in containers and proves the degradation SPEC 9 names; without a Docker endpoint
   it prints `SKIPPED` and passes, so a run on this machine proves the Redis row through
   `CacheTests` alone.
6. **Public routes not built yet:** `/threads`, `/cv`, search, the owner's pages
   (`/{pageSlug}`), `redirects/resolve`, the sitemaps and structured data. They answer with the
   in-shell 404. **The admin now covers the 182 owner routes** (see "The admin" below); what it
   cannot do is add a browser push subscription (the API publishes no VAPID key).

## Next work on the frontend

`docs/FRONTEND-DESIGN.md` §20 is the order; steps 1, 2 and 3 are done (the case study lives in
`src/app/public/pages/case-study.ts` and the blocks are drawn there, not as library components;
the share link is `src/app/public/pages/share.ts`, and the case study reads through the token
on `/s/{token}/work/{slug}`). Next: **step 4** (throughlines, pages, CV with print, 404 with
redirect resolution), then the admin's second half - creating share links, feedback moderation,
taxonomy.

- **The admin** is hidden rather than secret: nothing on the public site links to `/admin`,
  `robots.txt` disallows it, the server adds `X-Robots-Tag: noindex` to every `/admin` response
  and the shell and sign-in pages write `<meta name="robots" content="noindex">`. Only the owner's
  cookie opens it. Six groups in one sidebar: Overview (digest, tiles, visits by day); Content
  (work, pages, throughlines, media, collections); Audience (feedback moderation with the policy,
  authors export and erase, imports; share links with views; visitors with the live stream;
  the assistant's conversations and the owner's copilot chat); Copilot (insights, interview prep,
  CV and repository imports); Site (profile, settings with sections, showcase, language, contact,
  slug, SEO and the site record, CV, vocabulary, themes and presets, redirects); System
  (notifications and suppressions, revisions, audit and outbox, account with two-factor and
  passkeys, users, export). Each area owns its API client (`audience/audience-api.ts`,
  `site/site-api.ts`, `system/system-api.ts`) and its routes file, mounted from `admin.routes.ts`.
- `/s/{token}` is both the API's JSON route and the page. The page owns the address; the
  browser reaches the API's share routes through `/share-api` (rewritten to `/s` by the dev
  proxy and, in production, by the reverse proxy - DEPLOYMENT.md §2). The admin media library is
  `/admin/media`.

- The Orbit wheel on Home (`folio-orbit`) is the composition engine's `Orbit` primitive; it
  draws from five pieces, the lead-and-two grid below that, and an owner who sets the Work
  section's layout to `Grid` gets the grid regardless.
- The admin (`src/app/admin/`) is client-rendered (`app.routes.server.ts`), signs in against
  `/api/v1/auth/login`, and relies on Angular's default XSRF interceptor (`XSRF-TOKEN` cookie →
  `X-XSRF-TOKEN` header), which is what the API's antiforgery middleware expects.
- `FrontendRules.FieldCoverageIsBuilt` (Guardrails) holds every component `FIELD-COVERAGE.md`
  names to the fields it lists. Keep it green; run `folio/run-tests.ps1`.
- Dev data is `folio/src/Folio.Api/folio-dev.db` (SQLite); the dev server needs
  `--environment Development` or the startup preflight refuses to run (see `.claude/launch.json`).
  A fresh database is empty: `node folio/scripts/seed-dev.mjs` (API running) creates the first
  account, the portfolio `onise`, three faces, the taxonomy and seven published pieces across every
  facet kind, with covers it draws itself. It refuses a database that already has the portfolio;
  `--add-missing` adds only what is absent.

## Conventions

- Standalone components, `OnPush`, signals. No NgModules.
- CSS custom properties only. No Tailwind: the theme is runtime data, Tailwind compiles at build.
- `Remote<T>` for every data-bound view: loading, ready and error are three states, never one null.
- Errors branch on the server's stable code, never on the HTTP status.
- Every interactive element reaches 44px and shows a visible focus ring.
