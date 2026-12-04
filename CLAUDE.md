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
| `folio-app/` | Angular 20 workspace, zoneless, SSR. Public: Home / Work / `work/{slug}` (the case study: the eight block components, one component per facet, the film, storyboard, systems, gallery and generation-step stages, related) / About / Contact (both forms) / `threads` and `threads/{slug}` / `cv` (lens, focus, print) / `architecture` / the owner's pages at `/{pageSlug}`, search as a ⌘K overlay, the section host and all ten section kinds, the composition engine (`public/composition`: every layout primitive, style, card and motion spec), the owner's theme inlined server side, languages by `?lang=` with hreflang, the site settings in the head, the profession switch, the Orbit wheel (from five pieces), the platform section, the share link, the 404 that resolves the owner's redirects first (a real 301/302 under SSR), JSON-LD in the server-rendered head, the visit beacon, the "Ask about my work" assistant, `FIELD-COVERAGE.md` and its guardrail. Owner (`/admin`, client-rendered, cookie + XSRF): every one of the 255 owner routes a browser should reach - round 1's screens plus round 2 (`docs/admin/ROUND2.md`): the facets editor, tags, schedule, layout, blocks, bin and import from a repository; media detail, register and collections; contact, locale, onboarding, deletion and password reset; the System group (integrations, audit, outbox, error codes, the composition schema, architecture); the Telegram deep link, webhook registration and web push; and round 3 (`docs/admin/ROUND3.md`): owner reads with ETags, translations read back, enums from the API, every filter and new field, presets applied and parts cleared. The design library (`projects/design`) exports `folio-work-card`, `folio-orbit`, `folio-icon` and the theme applier |

## Backend, already built

- **Domain**: 216 types, 74 enums. Twenty-four aggregates, strongly typed ids, invariants in constructors.
- **Application**: 297 use cases, hand rolled CQRS, no MediatR. One sealed handler each.
- **Infrastructure**: EF Core 8, TPH for WorkItem, outbox, audit interceptor, reference guard.
- **Api**: 318 Minimal API endpoints, 715 stable error codes, cookie auth `SameSite=Strict`, unknown JSON members refused.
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
  A clean build emits 1955 analyzer warnings across 62 distinct rules: 550 in `src/`, 1405 in the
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

- The design sheet is the reference for every screen: `docs/design/template.html`, built by
  `docs/design/v13.py` over v12 and published as the Folio design artifact. Its measurements
  (sizes, gaps, radii, breakpoints) are the ones the app uses; nothing older is.
- Geist in every role, Geist Mono for meta labels and code, Noto Sans Georgian by
  `unicode-range` for Georgian. A meta label is mono, 11.5-12.5px, tracked capitals in Latin and
  none in Georgian (Georgian has no case). See `folio-app/src/styles/typography.css`.
- Cool ink on white paper and one cobalt: page `#FFFFFF`, ground `#F5F6F8`, ink `#0B0C0F`, text
  `#23252B`, hairline `#E2E4E9`, control edge `#CDD1D9`, accent `#1D4ED8`, signal `#15803D`.
  Dark: page `#0B0C10`, surface `#15171E`, ink `#F4F5F8`, accent `#8AB0FF`. Decided in
  `folio-app/src/styles/tokens.css` and tabulated in FRONTEND-DESIGN section 6; a guardrail holds
  the two together.
- Navigation words stay English on the Georgian site (Work, About, Contact, Menu, EN/KA,
  Throughlines). Numbers, dates and units stay Latin.
- Nothing scrolls sideways (a phone reads a table as cards) and nothing is cut with an ellipsis.
  A control is 44px; a small one is 36 with a 44px hit area.
- The admin: a 240px rail on the ground colour (64px of icons on a tablet, a full-screen menu on
  a phone), a 56px top bar with the path, Jump to and the bell, the screen at most 1120 wide.
- Every screen is checked at phone, tablet and laptop widths, light and dark, English and
  Georgian, before it is called done.
- No skill percentage bars (the API returns a level), no carousels on the home page, no cookie
  banner (nothing to consent to).

## Naming

`/work` not `/projects`. "References" not "Testimonials" on the public site. "Cost" not
"Trade-offs". No exclamation marks. Errors name the cause and the remedy in one sentence.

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
6. **The machine files and the legacy share JSON have no page of their own, by design.** `robots.txt`, the two
   sitemaps and the two llms files reach the site's origin through the proxy; `/s/{token}` still answers JSON
   for links sent before the page existed, and nothing calls it. Every other operation has a caller
   (`docs/admin/ROUND3.md`, "Verified").

## Current state (2026-12-04) - read this first

**The full audit, the dependencies, and Home on a phone (2026-12-04, later).**
- Dependencies: Angular 20.3.35 / CLI and SSR 20.3.43, proxy-addr 2.0.8, body-parser 2.4.0, qs 6.16
  (`npm audit --omit=dev`: 0, was 1 critical + 6 high), System.Formats.Cbor pinned 9.0.24 (.NET: 0
  vulnerable). Left: 11 advisories in dev tooling only, all inside `@angular/cli`'s package fetcher
  (`ng add`/`ng update`); npm's one fix is the CLI two majors down. CI now fails on a vulnerable site
  package (`npm audit --omit=dev`) and runs the unit specs headless.
- The transfer cache had never worked: the render asked `http://127.0.0.1:5133/api/...`, the browser
  `/api/...`, so no key ever met, the browser read every public route a second time, and Home's
  sections stood empty meanwhile - on a phone the footer rose into view and dropped (CLS 0.66; the
  Georgian Home flashed English). Angular 20.3.35 also refuses `no-cache` responses, which public
  reads are. Now requests are relative on both sides and the render's own `HttpBackend`
  (`core/api/server-backend.ts`, `SERVER_API_ORIGIN`) sends them to the internal address and takes
  `no-cache` off public reads only. On the live build, phone (perf.py): Home CLS 0.664 -> 0.001 and
  LCP 3.47 -> 0.78 s, Work CLS 0.44 -> 0, Georgian Home 0.675 -> 0.012 (the late Google font),
  Contact LCP 3.05 -> 0.64 s. CV CLS 0.27 -> 0: the swap to Geist widened its chips onto a second
  row; until Geist arrives the page is now drawn in Arial scaled to Geist's width and metrics
  (`typography.css`, "Folio Sans Fallback", within 0.1% at 400/500/600; Android has no Arial).
  Still open: phone TBT 250-380 ms. `tools/verify/shifts.py` names the element behind every shift
  and the LCP element.
- Audit on this stack: `api-sweep.py` 2281 calls over 316 operations, 0 findings; `contract.py`
  294/294; `func.py` 86 routes + 201 links clean; `flows.py` 15/15; unit specs 7/7.

**The model, the share card, the site in the open (2026-12-04).**
- Every model feature (assistant, CV reader, alt text, feedback screen, reply drafts) calls the
  Messages API through one builder, `Folio.Infrastructure/Assistant/ModelCall.cs`: `claude-opus-5-5`,
  `output_config.effort` low (`Model:Effort`), the server-side fallback on a refusal (`Model:Fallback`,
  beta `server-side-fallback-2026-07-01`), and an answer read only when `stop_reason` is `end_turn`.
  Found: the current models always think and the thinking counts in `max_tokens`; caps of 200-800
  left nothing for the answer, and each feature fell back silently. Caps now leave room (1024-16000).
- The head carries og:type (a piece is an article), og:url, og:locale and twitter:card.
- `tools/verify/live.mjs` + `tunnel.mjs`: the production build on a cleaned copy of the data
  (`tools/verify/data/live`: invented pieces unpublished, test accounts and references gone, only what
  is true left public), reachable through a Cloudflare quick tunnel; it reads `folio/secrets.local.env`.
  `perf.py` (Core Web Vitals) and `load.mjs` (load) measure it: the API 550-3,200 req/s, p95 11-79 ms;
  on a phone, layout shifts on Home, Work, CV and the Georgian Home are the next fix.
- Suites Domain 1631 / Application 1190 / Infrastructure 989 / Guardrails 1295.

**Fonts, the case studies and the production rehearsal (2026-10-26, later).**
- Geist and Geist Mono are served from `/fonts` (the `geist` package 1.7.2, SIL OFL, licence beside
  them; the version is in the file name because static files are cached a year). Only Noto Sans
  Georgian still comes from Google. Found on the way: the Georgian face of "Folio Sans" declared
  `font-weight: 400 700` against Geist's `100 900`, and faces join by unicode-range only when their
  descriptors match, so a 600 heading chose the Georgian face and every Latin letter fell to the next
  family - it had been Google's "Geist" all along. Both faces now say `100 900`.
- Case studies: a Split block shares its row with the prose beside it (three fifths to two, dense
  flow) and takes the row when there is none - Signal Loss's shot stood at 60% with nothing to its
  left; a game's buttons are one per address ("Play in the browser" when it runs on the Web, its
  stores by name - Lantern Run offered Play and Live to one itch.io page); a phone's facts box
  leaves no cell empty (dense, and an odd last fact takes its row); ranges read with the sheet's
  " — ", "now" translated.
- Home's Orbit had gone: a composition run that stopped inside a case left Grid + Outlined on the
  Work band, and the next run took that as the owner's. Taken off through the owner API;
  `composition.py` now puts the sections back after any case, and restores an unfinished run's
  backup before it reads "before".
- Production rehearsal without Docker (DEPLOYMENT.md 7a; Docker Desktop on this machine fails on
  stale sockets, and its engine hangs under a two-image build): `dotnet ef` builds the schema on an
  empty database, the API's preflight passes in Production, `first-run.py` sets the site up over
  TLS through `tools/verify/rehearsal.mjs`, every response carries HSTS and the nonce CSP, the page
  is server-rendered.
- Hosting waits on the owner: a server (a VPS for the compose shape), a domain (Cloudflare,
  passkeys and a trusted certificate all need one), then section 7 of DEPLOYMENT.md.

**The sheet's geometry, measured (2026-10-26).** The admin, sign-in and the controls against the v13
sheet, value by value:
- Palette: every colour the sheet names, 16 in each theme, equals its token (32 of 32). The two
  deliberate departures stay: a field's edge is `--folio-control` (3:1 against the page, WCAG
  1.4.11) where the sheet draws `--edge`, and a textarea reads at 1.5.
- The rail keeps the sheet's 38px rows at every window height and scrolls under 960 (it was squeezed
  to 32); its edge rows keep their hit areas inside the scroller.
- Every admin button is drawn at the sheet's 36 or 44 and pressed at 44 (`.button::after` on the
  hit tokens; a fixed -4px gave 42). Chips, tabs, summaries, the reveal eye, quiet links and a
  colour well likewise. Fields cannot carry a hit area: the toolbar's 38 and the Layout list's 36
  are 44 under `(pointer: coarse)`.
- Fields side by side share their rows (subgrid in `.row--2`/`.row--3`): a label of two lines no
  longer pushes its control below its neighbour's.
- The Work list's five filters are a grid with no hole in any row at 1280 and 820; a figures
  column's head stands at the end, over its figures (`thead th.num` - scoped styles had let
  `thead th` win).
- Tools: `deep-audit.js` reads a scroller's edge and an inline link through `<b>`, and no longer
  takes a smaller count beside a heading for a second line; `live-audit.js` measures what a clipping
  box leaves visible; `composition.py` reports a section with nothing drawn yet instead of stopping.
- Measured after: the deep sweep (107 routes, both themes, 375/820/1280) went from 24/155/101
  findings to the admin's fields at the sheet's 38/36 under a mouse and two rows of content-sized
  buttons; `flows.py` 15/15, `composition.py` ok, `csp.py` 70 pages 0 findings, `elements.py`,
  `cards.py` and `materials.py` differ only where named above, the production build is clean apart
  from the `admin.css` budget, unit tests 2/2.
- Found on the production check: Angular SSR renders only for the hosts in `NG_ALLOWED_HOSTS`; any
  other `Host` silently falls back to the browser (no inlined theme, no JSON-LD). DEPLOYMENT.md §2
  now says so; the local compose file already sets it.

**The composition engine, end to end (2026-10-20).** What the Layout screen saves is now what the
site shows; `tools/verify/composition.py` (31 cases at 375/820/1280, light and dark, reduced motion,
and the Layout form itself) holds it there:
- Home and About drew every section the v13 sheet's way and ignored the section's layout, motion,
  style, card and a Work band's filter. A composed section is now drawn by the section host
  (`composedSection`); one without a design is the sheet's. Orbit is Home's ring; the About
  section's style and motion are the bio's.
- Public reads told the browser `max-age=60, stale-while-revalidate=300`: an owner who saved and
  reloaded saw the old page for minutes (the server's new page, then the browser's stale copy over
  it on hydration). Now `no-cache` + ETag for the browser, `CDN-Cache-Control` for the edge, and the
  `Cache-Tag` the purge-by-tag was always sent for (SPEC 6).
- The engine: "Fewer columns on narrow screens" did nothing (the formula gave the full count at
  every width) and is now the default; Masonry, Split and Orbit-as-grid fit a phone; a span rule no
  longer adds a column past the edge; a carousel built on the loading outline is rebuilt on the
  real list (it had no controls); the owner's style wins over a section's own frame; framed card
  shells hold their words off the frame; Actions and Meta slots are honoured on work cards; items
  stretched to a row keep their lines together.
- The outbox drains a burst instead of one batch a poll (seven hundred cache evictions had held a
  password reset for over ten minutes).
- Case studies: "1 iteration", C# for a system's snippet, a system without code reads full width,
  the game panel labels its playtime and download, durations read the same everywhere (1:32), a
  board's pictures line up, a decision's cost no longer repeats "Cost:".
- The verify site had seven duplicate Work bands (left by testing on 2026-10-09/10); removed.

**Review and verification pass (2026-10-19, branch `review/area-agents`).** What three area agents
left half-done is finished, and every tool in `tools/verify/` ran against the result:
- Suites Domain 1631 / Application 1190 / Infrastructure 972 / Guardrails 1292
  (`docs/VERIFICATION.md`); frontend unit tests 2/2; the production build is clean apart from the
  `admin.css` budget warning.
- `flows.py` 15/15; `first-run.py` (new: the very first visit, on the empty instance
  `folio-api-empty`) ok; `api-sweep.py` 2281 calls over 316 operations, 0 findings; `contract.py`
  294 typed calls, all match; `csp.py` 70 pages of the production build, 0 findings;
  `leftovers.py` 0.
- Fixed on the way: a session whose account was erased after sign-in answers 401
  `auth.account_gone`; a PUT with no form answers 415, not 500; replacing a media file whose old
  copy is locked no longer fails; Telegram, SMS and web push survive an open circuit; a deleted
  piece takes its drawn Open Graph card with it; an admin screen is a cut, not a view transition
  (a press during one goes to the document - "Create your portfolio", pressed as the admin
  opened, was lost); `user.owns_portfolio` says what an administrator can actually do (only the
  owner deletes a portfolio; there is no transfer); a SQLite database's folder is made at start.
- Left as it is, deliberately: admin rows are 36px under a mouse (WCAG AA asks 24px; 44px under a
  coarse pointer).

The front is being brought to the **v13 design sheet** (`docs/design/template.html`, 94 frames;
served by the `folio-mock` launch config on :8768) value by value, measured, not eyeballed. The
tools that measure it are in `tools/verify/` (see its README). The owner's rules for this work:
answer in Georgian; every page and state to the sheet in light and dark at 375/820/1280; no
squeezed, stretched or off-centre element, no ellipsis, no horizontal scroll; nav words stay
English, numbers/dates/units Latin; real pictures only (licensed or drawn); verify data changes go
through the owner API only - never touch `folio/src/Folio.Api/folio-dev.db`; no secrets in chat.

**The verify instance lives in the repo now** (git-ignored): `tools/verify/data/` holds its database,
media and the design-sheet copy; `tools/verify/mail-sink.py` and `telegram-stub.py` catch what it
sends (`tools/verify/mailbox/`, `telegram/`). The launch configurations are in `.claude/launch.json`:
`folio-api-verify`, `folio-app`, `folio-mock`, `folio-mail-sink`, `folio-telegram-stub`.

**Done and verified** (main, suites Domain 1631 / Application 1121 / Infrastructure 941 /
Guardrails 1283 green; `tools/verify/func.py`: 86 routes + 193 links, no console error, no failed
request, no button without a listener - the 8 links it lists are the not-found probes' own
lens and language switches):
- Public pages (Home, Work, case study for film/game/code, About, Contact, CV, share link, search,
  assistant, throughline, 404/states) to their frames; type scale and palette are the sheet's.
- Every control state (button, chip, field, tile, link, tag, card) measured against the sheet's
  "every state" and "cards" frames in both themes.
- CV speaks as the face being viewed (`GET /cv?face=`); history fields the sheet draws:
  `ExperienceEntry.Location/.Technologies`, `CertificateEntry.CredentialId`,
  `ProfileTranslation.Location`; search answers About (jobs, schools, certificates, awards).
- Sign-in states and the admin screens follow their frames structurally.

**Next, in order:**
1. **Collaborator role - DONE (2026-10-09, 933a725 + 88144cc).** As the owner decided: drafts
   only, no Inbox or Visits (docs/ROLES.md is the rule; RoleRules holds the code to it, 38 = 38).
   Backend: Portfolio.Collaborators, POST/DELETE /portfolios/{id}/collaborators (owner),
   WorkItem.ReadyAt/ReadyBy + POST/DELETE /work/{id}/ready, ForEditor/ForDraftEditor/ForReader,
   the media library is the owner's (MediaAccess.LibraryOf). Admin: AdminSession.helping,
   roleGuard, the rail per role, a helper's Overview/Work/editor, the owner's hand-over in
   "Needs you" and "Who helps" on Account & security. Verified with test accounts on verify
   (tools/verify/role-accounts.mjs + func-roles.py): no refused request, no console error.
2. Admin gaps against the sheet. DONE (2026-10-09): Work list - "Every face" filter, `?sort=updated`
   (the sheet's "9 pieces · sorted by updated"), the shared pager `shared/ui/pager.ts` ("1–7 of 9"
   + arrows; also Inbox, audit, outbox); Media - `GET /media/summary` (chip counts, unused, bytes,
   limit), `Media:LibraryLimitMegabytes` enforced on every way in (`media.library_full`), uploads
   keep their file name (`MediaAsset.RecordFileName`, never a path), "uploaded 28 Sep" from the
   row's CreatedAt; one global `.meta` (12.5/11.5) instead of seven local copies. Notifications -
   the sheet's switches beside Channels (on = connected Telegram + email), the per-channel matrix
   folded under them. Unknown `/admin/...` addresses get an admin not-found inside the shell, and
   the rail's words (`/admin/layout`, `/inbox`, `/look`, `/insights`, ...) redirect. Layout - Home
   per face: `PortfolioSection.Faces` (profession slugs, empty = every face; `portfolio.section_face`;
   a removed face is pruned and a band left with none is switched off), the editor's "Home and
   About · <face>" picker with per-face switches, the public pages filter by `SiteStore.onFace`.
   **Sessions and the new-device notice - DONE (2026-10-10).** BACKEND-MAP §12: a `SignInSession`
   per sign-in, named by the cookie (`folio:sid`), checked with the account in one query; the
   `folio.device` cookie; `GET/DELETE /auth/sessions`; `NotificationKind.NewDeviceSignIn` (High,
   Telegram "Not me - sign it out"), helpers emailed directly; "last seen" written off the request.
   **The address moves only from the new address - DONE (2026-10-10).** BACKEND-MAP §13: link to
   `/confirm-email`, "Verified", the old address told. **Account & security to the sheet - DONE**:
   one two-column grid in the sheet's order, the sheet's heads (`shared/rows.css`: `.fset__h`,
   `.act`, `.steps2`), name + address box, "Changed 3 months ago", two-factor steps with the
   pairing day, passkey rows, sessions, delete row, Users (with the tab's count). Field hints sit
   at the label's right end, as the sheet's `.fld` puts them, on every admin form. Anchor links
   (`#sessions`, `#delete-portfolio`) wait for their panel. Still the sheet's and not built:
   deleting the *account* itself with a seven-day grace (today the portfolio is deleted under Site
   settings and the account stays) - the owner's decision.
3. **Skills editor autofill - DONE (2026-10-09).** `GET /portfolios/{id}/skills/suggestion?technologyId=`
   (SuggestSkillHandler, owner only): the pieces that use the technology - code stack, a game's
   engine by name ("Unity 6"), a film's or design's tools by name - published first, as evidence;
   their practices; Primary from two pieces or a job; Proficient from one piece, Advanced from
   three published, never Expert. The editor fills only what the row has blank and says where it
   came from under the picker; nothing is saved until the owner saves.
4. Remaining frame checks: assistant on a phone, Home tablet + dark, About dark phone, the
   elements frames, sign-up (first run) and setup dark, messages (email/Telegram/SMS/push).
5. `tools/verify/sweep.py 375 820 1280` - symmetry/overflow on every route, fix what it finds.
6. Waiting on the owner: hosting (a server and a domain), Noto Sans Georgian self-hosted too, and real
   integration keys (`folio/scripts/test-integrations.ps1`, run by the owner), CI (Known gaps 1).

## Next work on the frontend

`docs/FRONTEND-DESIGN.md` §20 is the order; steps 1 to 4 are done. The case study is
`src/app/public/pages/case-study.ts`, drawn from `src/app/public/work/` (`blocks.ts`,
`facets.ts`, `related.ts`); throughlines, owner pages, the CV and the colophon are beside it in
`pages/`; the share link is `pages/share.ts`, and the case study reads through the token on
`/s/{token}/work/{slug}`. Nothing on either side is missing from the other (`docs/admin/ROUND3.md`).
The design pass against the v13 sheet is under way - see "Current state" above for where it stands.

- `/s/{token}` is the page; the browser reads the share data from `/api/v1/public/share/{token}`
  like any other public read (the API still answers `/s/{token}` with JSON for old links, and
  nothing calls it). `robots.txt`, the two sitemaps and the two llms files are reachable at the
  site's origin through the proxy (DEPLOYMENT.md §2). The admin media library is `/admin/media`.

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
