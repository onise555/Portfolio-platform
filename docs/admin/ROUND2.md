# Admin round 2 — the last 43 operations

Round 1 (a87b2e7) gave the admin 35 screens and the front end 82% of the API's 236 operations
(193). Round 2 takes it to every operation a browser should reach. It was started and landed on
2026-10-05; what it could not reach without a backend change is listed at the end.

Every area follows `docs/admin/BRIEF.md` then `docs/admin/BRIEF2.md`. One more rule, from the
owner: **nobody ever types or pastes an id** — GUID, media id, chat id, block id, snapshot id.
Every id field is a picker that shows names (media by thumbnail through `folio-media-picker`,
technologies with their brand marks, work items by title, tags as chips). An id the UI cannot
choose from a list the API offers is a backend gap to report, not a text box.

## The seven areas (run in parallel; each owns only the files named)

### 1. Work facets — owns `admin/work/facets/` only
`FacetsEditor` in `admin/work/facets/facets-editor.ts`, selector `folio-facets-editor`,
`item = input.required<WorkItemDto>()`, `saved = output<void>()`.
- PUT `/api/v1/work/{id}/facets` — every field of all seven kinds: Code, Game, Film, Sequence
  (storyboard panels), Gallery, Design, Provenance (model, prompt, negative prompt, seed,
  references, output, private flags). Read FacetDto.cs, FacetMapper.cs and the domain facets.
- DELETE `/api/v1/work/{id}/facets/{kind}` — with a confirm step.

### 2. Rest of the work editor — owns `admin/work-editor.ts`, `admin/work-list.ts`, `admin/work/` (not `work/facets/`)
- PUT `/work/{id}/tags`; PUT/DELETE `/work/{id}/schedule` (publish later); PUT `/work/{id}/layout`
  (JSON with GET `/schemas/composition` as reference); POST `/work/{id}/blocks` and DELETE
  `/work/{id}/blocks/{blockId}` beside the existing PUT; DELETE `/work/{id}` (to the bin);
  GET `/portfolios/{id}/work/bin` + POST `/work/{id}/restore`; POST
  `/portfolios/{id}/work/from-repository` + `/confirm` (repository address → reviewed draft).
- Leave `<!-- FACETS-EDITOR-SLOT -->` in work-editor's template for area 1's component.
- Fix NG8102 at work-editor.ts (`c.altText ?? ''`).

### 3. Media — owns `admin/media-library.ts`, `admin/media/`
GET `/media/{id}` (detail: status, variants, focal point, usage); POST `/media` (read
CreateMediaRequest); PUT `/media/{id}/library`; PUT `/media/{id}/rendition`; collections: GET,
POST, PUT `/{id}`, PUT `/{id}/items` (picked from the library), DELETE.

### 4. Portfolio & auth — owns `admin/profile-editor.ts`, `admin/login.ts` (keep the passkey sign-in and `landed()`), `admin/portfolio/`
PUT `/portfolios/{id}/contact` (email, phone, booking URL, socials by named kind); PUT
`/portfolios/{id}/locale`; POST `/portfolios` (first-run onboarding when the owner has no
portfolio, `admin/portfolio/new`); DELETE `/portfolios/{id}` (danger zone, type the slug);
POST `/auth/forgot-password` and `/auth/reset-password` (`admin/forgot`, and the reset screen at
the exact link the email contains, token read from the query string).

### 5. System — owns `admin/system/`
GET `/audit`, GET `/outbox`, GET `/errors` (searchable catalogue), GET `/schemas/composition`
(browsable), the architecture summary, and an Integrations panel explaining the two webhooks the
browser never calls: POST `/ops/build-failed` (GitHub, HMAC-SHA256 under Ops:WebhookSecret) and
POST `/telegram/webhook` (URL and secret header) as copyable values.

### 6. Backend + UI: Telegram and web push — the only area that changes `folio/` and runs dotnet; owns `admin/notifications/` and `folio-app/public/sw.js`
1. Telegram linking by deep link: an owner endpoint returns `https://t.me/<bot>?start=<code>`
   (single use, expiring); the webhook handles `/start <code>` and links the chat; the screen
   polls until linked. The manual chat-id field goes.
2. An owner endpoint that registers the webhook (setWebhook + getWebhookInfo) and a control for it.
3. An owner GET of which channels the server can send on (no secrets).
4. Web push: a public GET of the VAPID public key; `WebPushSender` signs with VAPID (RFC 8292)
   and, if done correctly, encrypts the payload (RFC 8291); `public/sw.js` shows the
   notification and opens the admin on click; registered from the notifications screen. The
   pasted "Application key" field goes.
5. Tests for each, error codes published, `run-tests.ps1` green, api-surface re-approved.
6. Regenerate `schema.ts` from an API on a spare port against a scratch database.

### 7. Public site — owns `public/`, `core/` (not schema.ts), `app.ts`, `app.routes.ts`, `proxy.conf.json`, `index.html`
1. POST `/public/portfolios/{slug}/visits` — the visit beacon (session per tab, batched,
   sendBeacon on pagehide, the privacy line SPEC draws).
2. GET `/public/portfolios/{slug}/redirects/resolve` from the not-found page (server-side 301 if
   the SSR server allows).
3. GET `…/structured-data.json` as JSON-LD in the head during SSR.
4. Sitemaps and llms files linked from the head and footer; robots/sitemap reachable at the origin.
5. Share links read from `/api/v1/public/share/{token}` …; the `/share-api` proxy workaround goes.
6. A visitor AI assistant ("Ask about my work"): a quiet glass launcher, streamed answers with
   citations, handoff to the owner, shown only when the backend enables it.

## After the seven land (the coordinator)
Add routes to `admin.routes.ts` and a System group to the sidebar; put the facets editor in the
slot; regenerate `schema.ts`; `npx tsc` and `npx ngc` clean; smoke-test every admin route on the
verification database (launch config `folio-api-verify`, seeded by `folio/scripts/seed-dev.mjs`,
signed in with the seed script's own test account — never the owner's); run the full backend
suite; commit and push.

## Where it landed
All seven areas and the coordinator's steps, in one commit. Every admin route was opened on a
verification database seeded by `folio/scripts/seed-dev.mjs`, signed in as the seed's own
account; the public pieces were driven in a browser (the beacon's batches read back from the
owner's visit log, a redirect answered 301 by the server render, a redirect loop answered 404,
the assistant asked, declined and handed off, the share link read through `/api/v1/public/share`).

What is left needs the backend, not the admin:
- **No public switch for the visitor assistant.** The launcher shows wherever the portfolio was
  read and goes for the visit when `StartConversation` refuses; a flag on the public portfolio
  would let it stay away instead.
- **The API names public URLs `/p/{portfolio}/{piece}`; the site serves `/work/{piece}`.** The
  sitemap, the JSON-LD, llms.txt, search results, IndexNow and the assistant's citations all use
  the API's shape (`SeoQueries`, `StructuredDataQueries`, `CorpusBuilder`, `SqlSearchIndex`,
  `PublishedContentAnnouncer`). The site answers it with a 301, so nothing is broken; a sitemap
  of redirects is still not what a crawler wants.
- **`WorkItemSummaryDto` carries no `scheduledPublishAt`,** so the work list cannot mark the
  pieces that will publish themselves; the editor reads it from the item.
- **`PUT /portfolios/{id}/notifications/telegram` is no longer reached:** the deep link connects
  the chat, as this plan asked, and the route that took a typed chat id stays for scripts.
- **The self-hosted faces `typography.css` names are not in the repository** (`/fonts/*.woff2`
  answers 404 on every page that sets mono or Georgian); the Google Fonts link in `index.html`
  is what draws them.
