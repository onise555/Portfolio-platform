# Folio — project brief for Claude Code

Read this first. It tells you what exists, what the rules are, and what to build next.

## What this is

A multi-tenant portfolio platform for Onise Tsotsonava: backend engineer, AI filmmaker,
Unity developer, based in Tbilisi. The site has to present three disciplines without
becoming a mess, and it doubles as the proof of the engineering behind it.

## Repositories

| Path | What |
|---|---|
| `folio/` | ASP.NET Core 8 backend, twelve projects. Closed against both plans; see `docs/SPEC-AUDIT.md` for the four verification passes and `docs/OWNERSHIP.md` for which document governs what. |
| `folio-app/` | Angular 20 workspace, zoneless, SSR. Stage 1 — the design library exports two symbols and only the home route exists. The `folio-app-v0.5` patch bundle is not applied |

## Backend, already built

- **Domain**: 166 types, 63 enums. Twenty-one aggregates, strongly typed ids, invariants in constructors.
- **Application**: 193 use cases, hand rolled CQRS, no MediatR. One sealed handler each.
- **Infrastructure**: EF Core 8, TPH for WorkItem, outbox, audit interceptor, reference guard.
- **Api**: 199 Minimal API endpoints, 448 stable error codes, cookie auth `SameSite=Strict`, unknown JSON members refused.
- **Verification**: four suites, all passing; per-suite counts in `docs/VERIFICATION.md`. Guardrails
  assert dependency direction, EF model shape, DI resolution and live HTTP reachability.
  `dotnet test` runs all of them through an xUnit adapter that executes each suite as its own
  process; `run-tests.ps1` / `run-tests.sh` is what writes `docs/VERIFICATION.md`.
  A clean build emits 66 analyzer warnings: 24 in `src/`, 42 in the test projects.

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

- Two families per role, split by `unicode-range`, because a display face with real
  character almost never covers Georgian and a face that covers Georgian is almost always
  neutral. The browser picks per glyph, so an English headline and a Georgian one sit on
  the same line at the same size. Display: Instrument Serif + Noto Serif Georgian.
  Text: Public Sans + Noto Sans Georgian. Technical: JetBrains Mono.
  See `folio-app/src/styles/typography.css` — earlier revisions of this file said
  "Source Serif 4", which was never what the code used.
- Hairline borders `#E4E0D6`, canvas `#FBFAF8`, ink `#16150F`, one accent `#A6402A` (6.2:1).
  These are read from `folio-app/src/styles/tokens.css`, which is the only place they are decided;
  the four values written here before were a fourth palette nobody had implemented.
  Dark mode lifts the accent to `#E2714F` to keep AA.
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
`BUILD-PLAN.html` (88 tasks, S0–S7). Reality → the code and `/api/v1/public/architecture`.
`SCHEMA.html` is a record of intent, superseded by ARCHITECTURE where they disagree.

## Known gaps, in priority order

The backend is closed against both plans. What remains needs something this repository does not
have rather than more code:

1. **Never run on CI.** No remote, so `verify.yml` has never executed on a real runner. "Green"
   means green on one machine.
2. **Every integration is unexercised.** Telegram, SMTP, Twilio, web push, Redis, OTLP and the
   model each read a configuration section and disable themselves when it is absent (ADR-25).
   None has spoken to a real endpoint.
3. **77 of 82 identifier columns have no foreign key.** Aggregates reference each other by id
   only; the five FKs that exist are the projection tables cascading from `WorkItems`.
   Referential integrity lives in `ReferenceGuard`, which loads the tables it checks into memory.
4. **Three domain events have no subscriber**: `ShareLinkOpened` (SPEC 5 names it as a
   notification kind), `PasswordResetRequested` (should send mail), `UserRegistered`.
5. **Fault injection needs a container runtime.** The Redis row of SPEC 9's degradation matrix is
   proved by `CacheTests`; the rest waits for Docker.
6. **No SSR front end.** Deferred deliberately.

## Next work on the frontend

Port `folio-demo.html` into the Angular workspace:

- `projects/design/` gets the block components, the nine layout primitives and the five shells.
- `src/app/public/` gets home, work, case study, about, cv, contact, search, share, 404.
- `src/app/admin/` gets the content editors and the composition inspector.
- Keep `tools/architecture.mjs` passing; it enforces the library boundary.
- Keep `npm run check:contract` passing; it regenerates types from swagger and fails on drift.

## Conventions

- Standalone components, `OnPush`, signals. No NgModules.
- CSS custom properties only. No Tailwind: the theme is runtime data, Tailwind compiles at build.
- `Remote<T>` for every data-bound view: loading, ready and error are three states, never one null.
- Errors branch on the server's stable code, never on the HTTP status.
- Every interactive element reaches 44px and shows a visible focus ring.
