# Folio — project brief for Claude Code

Read this first. It tells you what exists, what the rules are, and what to build next.

## What this is

A multi-tenant portfolio platform for Onise Tsotsonava: backend engineer, AI filmmaker,
Unity developer, based in Tbilisi. The site has to present three disciplines without
becoming a mess, and it doubles as the proof of the engineering behind it.

## Repositories

| Path | What |
|---|---|
| `folio/` | ASP.NET Core 8 backend, nine projects. ~92% of the content backend, roughly half of the specification — chapters 3, 4, 5, 16, 20 and 21 have no code. Target design in `docs/ARCHITECTURE.html` |
| `folio-app/` | Angular 20 workspace, zoneless, SSR. Stage 1 — the design library exports two symbols and only the home route exists. The `folio-app-v0.5` patch bundle is not applied |

## Backend, already built

- **Domain**: 133 types, 53 enums. Thirteen aggregates, strongly typed ids, invariants in constructors.
- **Application**: 120 use cases, hand rolled CQRS, no MediatR. One sealed handler each.
- **Infrastructure**: EF Core 8, TPH for WorkItem, outbox, audit interceptor, reference guard.
- **Api**: 125 Minimal API endpoints, 185 stable error codes, cookie auth `SameSite=Strict`.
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
- Hairline borders `#DFDCD6`, canvas `#FAF9F7`, ink `#111014`, one accent `#A03A20`.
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

## Known gaps, in priority order

1. **First EF migration not generated.** `EnsureCreated` cannot evolve a schema. Do this before
   any real content is entered.
2. **Version snapshots and rollback.** The spec marked this critical, nothing writes one. A bad
   edit to a published case study is currently unrecoverable. The outbox already carries
   `WorkItemPublished` and `PortfolioPublished`; the handler is an afternoon.
3. **Preview tokens for drafts.** Draft state exists, `/preview/{token}` does not, so an
   unpublished case study cannot be shown to anyone.
4. `Strict-Transport-Security` and `Server-Timing` headers. Ten minutes, with the deploy stage.
5. EXIF stripping on upload. A phone photo carries GPS.
6. Localization: not started. `LocalizedText` **does not exist** — this file previously claimed it
   did. Lands with the admin zone because public DTOs do not change shape.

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
