# UI plan — every page, every component, what the API gives it, and what it does not

Written 2026-10-03 against the code as it runs. `FRONTEND-DESIGN.md` is the design argument and
the order of work; this is the sheet beside it: the measurements, the component inventory, the
page-by-page composition, and the honest ledger of what the plan asked for that exists on the
backend, on the frontend, both or neither. When the two documents disagree, the code wins and
this one is corrected.

## 1. The system, in numbers

**Type** — Bricolage Grotesque (opsz 12–96) in every role, Noto Sans Georgian by `unicode-range`,
JetBrains Mono inside code only. A major third, fluid 375→1440:

| Step | px (375 → 1440) | Weight | Where |
|---|---|---|---|
| −1 | 14 → 14.4 | 400 / 500 for labels | metadata, captions, tags, form labels, footer lists |
| 0 | 16 → 17 | 400 | body, nav links, buttons, chips in the index |
| 1 | 19 → 20 | 500–600 | the face's headline, lead paragraphs, index-card titles, About bio |
| 2 | 23 → 25 | 600 | section headings on Home, lead-card titles, the piece in front of the wheel, Decision title, Contact email |
| 3 | 28 → 32 | 600 | faces in the switch, section headings on About, metrics, share-page headline |
| 4 | 34 → 40 | 600 | page titles: Work, About, Contact, the case study, the throughline claim |
| 5 | 42 → 52 | 600 | the name on Home - the only thing at this size |

Line-height 1.6 for body, 1.45 for step 1, 1.15 for headings, 1.0 for the name. Measure 66ch for
prose, 52ch for a summary beside a picture, 44ch for a headline. Letter-spacing −0.015em on
headings, none on text. Numbers in columns `tabular-nums`.

**Colour** — grey paper, black ink, one red. `#F4F4F2` / `#FFFFFF` surface / `#161616` ink /
`#5F5F5B` muted / `#C8102E` beacon red / `#DDDDD8` hairline. Dark: `#111111` / `#1A1A1A` /
`#ECECE8` / `#9A9A94` / `#FF4D57` / `#2A2A2A`. All pairs ≥ 5.3:1. The red appears in five places
and nowhere else: the availability dot, the chosen face's dot, a link under the pointer, the
Decision block's chosen option, a form error. Never a button face, never a background, never a tag.

**Space** — 4 · 8 · 16 · 24 · 40 · 64 · 104px (`--folio-space-1…7`). Sections on Home are 40px
apart with a hairline; on About 64px. Page padding 24px; page max width 1200px. Radius 2px on
inputs and chips' corners, 6px on pictures and cards, 999px on pills (the face switch, index chips).

**Motion** — one page-level motion (a navigation is a View Transition: root 300ms cross-fade,
named elements 500ms, `--folio-ease`), one hover (a cover scales to 1.03 over 500ms), one direct
manipulation (the comparison divider, no easing). Nothing moves on its own; the wheel's autoplay
is off. Reduced motion collapses all of it to 1ms.

## 2. Components

**Header** (56px, sticky, paper at 82% + blur, hairline once scrolled): the name at step 0 / 600
on the left; Work · About · Contact at step 0 on the right, the active page underlined in red;
the face switch as a pill group on every page except Home's first screen and a share page. On
<768 the name gives way before the links do, and the switch takes a second row.

**Face switch** — two sizes. Header: segmented pill, 32px tall, one ink pill sliding under the
chosen word. Home: a column of the faces at step 3 / 500, a 12px hollow dot before each, filled
red before the chosen one; ← → and ↑ ↓ move along it. Both change `?as=` and nothing else.

**Cards** — three, one component (`folio-work-card`) with a density decided by the list:

| Card | Cover | Title | Where |
|---|---|---|---|
| Lead | 16:10 | step 2 | first on Home's grid (<5 pieces), first on a share page |
| Index | 3:2 | step 1 | the Work index, the rest of Home's grid, related |
| Compact | 16:9 | step 0 | a throughline's evidence, a search hit, admin previews |

Every card: kind and year as words at step −1 muted ("Code, Game · 2026" — a comma between kinds,
a space before the year, no dots), the title, one line of summary at step −1 muted, the whole card
one link. Hover: cover 1.03, title underlined in ink. `view-transition-name: work-{id}` so a card
becomes its case study's cover.

**Wheel** (`folio-orbit`) — from five pieces: 8+ slots on a ring, 240–540px cards at 16:10, the
front one labelled (kind as a white pill, title at step 1 on a gradient), the rest dimmed by
cos of their angle. Drag, wheel, ← →, two round 44px buttons, bars under them; caption with the
front piece's kind, year, title at step 2, summary and "Open the case study".

**Index row** — the Work page's other shape, for when there are more than nine pieces: 96px
thumbnail · title at step 1 · kind · year, the whole row a link, hover lifts to surface. Rows on
≥768, cards on mobile. Not built yet; the index is cards until the count asks for rows.

**Tags and chips** — one shape at step −1: hairline pill, 36px tall in a filter, 24px tall on a
card, sentence case, ink on paper; the active filter is paper on ink. Facets, practices and
tags are the same chip. A card shows at most two.

**Buttons** — two. Primary: ink fill, paper text. Quiet: hairline, ink text. Both step 0 / 500,
44px, 6px radius, no arrows, no icons except a functional one (download). One primary per view.

**Forms** — label above at step −1 / 500 in ink, a muted hint after it in the same line; inputs
44px, surface fill, hairline, red ring on focus; the error in words under the field in red; the
submit says "Sending…" and success replaces the form with what happens next.

**Section** — a hairline above, the heading in a 3-of-12 rail (sticky on About) at step 2,
the body in the other 9; stacked under 1024. No numbers, no eyebrows. A section with nothing for
the face is not rendered.

**Icons** — Lucide geometry, 1.75 stroke, 1.05em. Used only where a word would be worse: socials,
mail, pin, download, the check in a list of rules. Never as a tag.

## 3. The pages

**Home** — `/` ·
hero (portrait 64px if any, the name at step 5, the faces at step 3, the face's headline at
step 1, one line of facts, two buttons, one line of proof from `/public/architecture`); then the
owner's `sections[]` as teasers: Work (wheel from five pieces, else lead + two), About (first
paragraph + one sentence of facts), Skills (one line per practice), one testimonial, Contact
(email, socials); then "Built on its own platform" from the API. Every section reads the face.

**Work** — `/work` · title at step 4 with the count beside it; two rows of chips (Kind, Practice)
sticky under the header; the grid of index cards, paged by 12; empty state names the filter.
*Next:* rows above nine pieces; `?tag=` from the server's tag filter.

**Case study** — `/work/{slug}` · kind, period and published date at step −1; title at step 4;
summary at step 1; cover 6px radius with the card's transition name; then 8-of-12 blocks and a
4-of-12 sticky rail. Blocks: prose (66ch), picture at Inline/Wide/FullBleed, code with language
bar, marked lines and Copy, diagram as numbered steps, before/after as slider, side-by-side or
toggle, Decision in a surface panel, Metrics as 1–8 numbers at step 3, Embed as a poster that
loads the player on request. Rail: the facet's facts as labelled lines (stack, role, repository
stats, engine, platforms, Play, systems; format, runtime, Watch, credits; tools, deliverables;
panels; pictures; generation steps), awards, tags. Then a gallery if the facet has one, three
related cards, "Back to the work".

**About** — `/about` · title at step 4 and "Print CV" (quiet button) on one line; the owner's
sections in full: bio at step 1 with the portrait and the place in the rail; Experience and
Education as timelines (years tabular, a dot per entry); Certificates and Awards as quiet lists;
Languages as one line; every skill by tier with level, practices and "Proved in …"; every
testimonial with the owner's reply. Section headings at step 3 here, step 2 on Home.

**Contact** — `/contact` · title, one sentence of facts, the email at step 2, the socials as
underlined words; then two forms side by side from 900px: a note (name, email, message, consent)
and the CV request (name, email, what for). *Needs the policy on the public DTO to shape itself
(§5).*

**Share** — `/s/{token}` · the owner's letter (step 1) when there is one, the name at step 4, the
link's headline, place and email; "What I would show you first" or "The work" as cards, the
highlighted ones leading; About, Skills, Experience, Education, Contact in full; a footer line
saying the page was made for the reader. No switch, `noindex`. Expired: "This link has
expired." with the public site beneath. `/s/{token}/work/{slug}` is the case study through the
token. *Needs the label and expiry on the opened DTO (§5).*

**Throughlines** — `/threads`, `/threads/{slug}` · *not built.* A list of claims at step 2; a
throughline page: the claim at step 4, then the evidence as compact cards with the owner's note
under each and, when `anchorBlockId` is set, a link into the block. Spare: claim, evidence,
nothing else. The API carries both routes.

**Page** — `/{slug}` · *not built.* The owner's own page (`/method`, `/now`): title at step 4,
the same block renderer as a case study in 66ch, `showInFooter` lists it in the footer. The API
carries it and the block renderer exists in the case study; it moves to a shared component.

**CV** — `/cv` · *not built.* One column, the lens from `?lens=`, sections in the lens's order,
`@media print` strips the chrome and prints link URLs. "Download" is the browser's print. The API's
`/cv` answers today.

**Search** — ⌘K / a button in the header · *not built.* An overlay: the query, hits grouped by
kind (work, page, thread) with the snippet, ↑ ↓ ⏎. The API's `/search` answers today.

**404** — the name, "Nothing at this address.", three links. *Next:* ask `/redirects/resolve`
first and answer 301 before admitting 404 - the API carries it.

## 3a. Navigation, end to end

Three levels and no breadcrumbs: Home → a page or an index → an item. Every move has one way
back that is a word, not an icon.

| From | To | How |
|---|---|---|
| anywhere | Home | the name in the header |
| anywhere | Work · About · Contact | the three words in the header, the current one underlined |
| anywhere | another face | the switch (header pill; the column on Home); `?as=` travels with every link |
| Home teaser | its page | "All work", "More about me", "All skills", "Write to me" — underlined words under the section |
| Work index | a case study | the card; the cover carries into the page (View Transition) |
| case study | the index | "Back to the work" in the foot; the header's Work stays underlined |
| case study | the next piece | three related cards; later "Next in the index" in the foot |
| About | the CV | "Print CV" at the top right |
| share page | a case study | the card; "Back to the work" returns to the letter |
| footer | the owner's pages, CV, llms.txt | the lists on the right |
| any address that moved | its new address | `redirects/resolve` before 404 (next) |

**On a phone** (<768): the header keeps the name and the three words; the switch takes a second
row of pills. When the owner's pages join the header (`showInHeader`), the words fold into one
"Menu" that opens a sheet: the links, the faces, the email. No bottom bar: the site has three
pages, and a bar would promise more.

**Search** (next): ⌘K anywhere, and a "Search" word in the header on ≥1024; an overlay over the
page, the query at step 1, hits grouped by kind (work, page, thread) with a snippet, ↑ ↓ ⏎.

**Admin**: a 220px sidebar (Work, Media, Profile; later Share links, Feedback, Pages, Threads,
Taxonomy, Themes, Settings), who is signed in, "View the site", "Sign out". The public header and
footer do not appear in the workroom. Every list row opens its editor; every editor has "All …"
back to its list at the top right.

## 3b. Feedback and testimonials, end to end

The API has two kinds in one aggregate - a **Note** (private, from the Contact form) and a
**Testimonial** (public, with consent) - and one state machine: Pending → Published, or
Rejected, or Withdrawn by the author. The frontend shows it in four places:

| Where | What shows | From |
|---|---|---|
| **Home**, "What people say" | one testimonial, the highest-rated: the body at step 2 in quotation marks, the author at step 0 / 500, their context, five marks for the rating, the month, the owner's reply as one quiet line | `GET /public/.../feedback`, published only |
| **About** | every published testimonial, newest first, in the same shape; "about *Signal Loss*" links to the piece when `workItemId` is set | same |
| **Case study** (next) | the testimonials about *this* piece under the related cards: "What was said about it" | same, filtered by `workItemId` on the client |
| **Contact** | the form that creates one: name, email, message, the consent box ("You may quote this on the site, with my name"); with consent it is a Testimonial, without it a Note; the policy (once on the public DTO) hides the name for anonymous, requires a rating when asked, or removes the form when feedback is off | `POST /public/portfolios/{id}/feedback` |

What a visitor never sees: a pending item, a rejected one, an email address, the private note.
What the author can do: withdraw (the API has the route; the link in the confirmation mail is
the owner's side to send). What the owner does, in the admin (next): a Feedback screen with
Pending / Published / Rejected tabs, each row the body, the author, the kind, the consent text
and when; Approve, Reject with a reason, Reply (shown under the quote on the site), and the
GDPR pair - export an author's entries, delete an author's entries by email. The moderation
routes exist (`/feedback/{id}/moderate`, `/reply`, `/withdraw`, `/consent`, the author export and
delete); only the screen is missing.

Nothing is a comment thread. A testimonial is a quotation the owner chose to publish; the
reply is the owner's one line under it. There is no public posting, no voting, no avatars from
a third party - which is also why the page has nothing to moderate in public.

## 4. Categories, as the reader meets them

Three vocabularies, each shown as words and never as a code:

| Vocabulary | Values | Where it shows | How |
|---|---|---|---|
| **Face** (profession) | the owner's, e.g. Fullstack · Game · Film · Everything | the switch; `?as=` | changes what every page shows |
| **Practice** (discipline) | Backend · Frontend · Game · Film | the Work index's second chip row; Skills on Home; a share link's filter | narrows; a skill or a role filed under none shows for every face |
| **Kind** (facet) | Code · Game · Film · Storyboard · Gallery · Design · Provenance | on every card; the Work index's first chip row; the case study's rail | describes what a piece is; one piece may be two kinds |
| **Tag** | the owner's | the case study's foot; `?tag=` on the index (next) | free |

A card carries kind and year. A case study carries kind, period, practices (through the rail's
labels) and tags. The index filters by kind and practice; a tag filter is one server parameter
away.

## 5. The ledger — plan, backend, frontend

What `FRONTEND-DESIGN.md` §2 and §18 asked for, and where each stands.

| Item | Backend | Frontend |
|---|---|---|
| Home from `sections[]`, ten kinds, two densities | ✓ | ✓ |
| Faces (professions), `?as=` | ✓ | ✓ |
| Lens (Recruiter / Engineer / Client) ordering | ✓ | ✓ as state; not a visible control (by design) |
| Work index with facet and practice chips, paging | ✓ (+ tags, cursor) | ✓ chips, paging; tags and rows next |
| Case study, eight blocks, facet rail, related | ✓ | ✓ |
| About in full, Print CV | ✓ | ✓ page; `/cv` not built |
| Contact forms shaped by policy | policy exists, **not on the public DTO** | forms built, unshaped |
| Share link page and case study through it | ✓ (`/s/{token}` collides with the page; routed at the edge) | ✓; label and expiry missing from the DTO |
| Throughlines | ✓ | ✗ |
| Owner pages | ✓ | ✗ |
| CV with print | ✓ | ✗ |
| Search | ✓ | ✗ |
| Redirect before 404 | ✓ | ✗ |
| sitemap, video sitemap, structured data, llms.txt | ✓ | llms.txt linked; the rest need `<head>` links only |
| Field coverage rule (§18.1) | ✓ guardrail | ✓ 719 green |
| Route coverage rule (§18.2) | — | ✗ (a guardrail that reads `portfolio-api.ts`) |
| Component states (§18.3) | — | partial: loading and error on pages, not per component |
| Playwright sequences, axe, budgets (§18.4–7) | — | ✗ |
| Theme from the API (`ThemeApplier`) | ✓ | library exists; nothing fetches the theme yet |
| Admin: work, cover, blocks, publish, media, profile, faces | ✓ | ✓ |
| Admin: taxonomy, themes, pages, threads, share links, feedback moderation, redirects, notifications, audit, revisions, assistant | ✓ (~125 routes) | ✗ |

## 6. What the backend is missing, found from the frontend

Each of these is a place where a page wanted something the API does not say. Small, and each
one unblocks a page.

1. ~~**`feedbackPolicy` on `PortfolioPublicDto`.**~~ Done 2026-10-03: the Contact form shapes
   itself from it (no form when feedback is off, name required, rating asked for, the
   after-approval sentence).
2. ~~**`label`, `headline`, `expiresAt` on `ShareLinkOpenedDto`.**~~ Done 2026-10-03: the share
   footer says who the link was sent for and until when. `label` withdrawn 2026-10-09: the admin
   promises the owner that the reader never sees the label, so the public answer no longer
   carries it.
3. **`showInHeader` on `PageSummaryDto`.** The design puts the owner's pages in the header in the
   owner's order; today only `showInFooter` exists. One field.
4. **One casing for `type`.** Facets answer `code`, blocks `richText`, every enum elsewhere
   `Code` / `RichText`. The frontend capitalises on the way in; the contract should not need it.
5. **A home for `/s/{token}` that is not also the page's address.** The page must own the sent
   URL; the JSON that records the view could live at `/api/v1/public/share/{token}` and the
   edge rule in DEPLOYMENT.md §2 would not be needed.
6. **Three short facts on `WorkItemSummaryDto`.** A card can say "Code, Game · 2026" and nothing
   else, because the summary carries no facet detail. `engine`, `runtime`, `techStack` names
   or a server-chosen `facts: string[]` (max three) would let a card say "Unity · 11 min" without a
   second request per card.
7. ~~**`tagIds` on `WorkItemSummaryDto`**~~ Done 2026-10-03: the index has a Tag chip row once the
   vocabulary has tags.
8. **Localisation.** `LocalizedText` is not started; a work item has `translations/{language}`,
   the profile, sections and pages do not. A Georgian/English site needs the profile and the
   section titles in both. The frontend already loads the Georgian face.
9. **Visitor analytics.** Only share links count views. A per-page view count and a referrer are
   the two numbers an owner asks about first; the outbox and the audit log are the place to
   put them.
10. **A `Model` media kind** for stage 6's glTF turntable. Not urgent.
11. ~~**`logoId` on `ExperienceDto` and `EducationDto`.**~~ Done 2026-10-03: an optional
    `Logo` media id on both entries, in the portfolio's JSON columns (no migration), guarded by
    ReferenceGuard, resolved into the public media list; the About tile shows it, else the
    initial. The admin profile editor does not set it yet - see §7.
12. ~~**`icon` and `websiteUrl` on the public `TechnologyDto`.**~~ Done 2026-10-03: the domain
    already held both; the vocabulary now says them, and `folio-brand` resolves the key to a
    Simple Icons glyph or the first letter. The admin taxonomy screen that sets the key is §7.
13. **Who opened a share link.** `ShareLinkDto` carries a view count; the owner asked for the
    list - when, from where (country from the address, never the address itself), which lens -
    and a Telegram message on each first open. The outbox already notifies on feedback; a
    `ShareLinkOpened` event through the same channel is one handler and one row per view.

None of these change the domain's rules; all are additive on the contract. The guardrails that
hold the documents to the code (`OpenApiSnapshotRules`, `FieldCoverageIsBuilt`) will name every
new field until a page reads it, which is the point.

## 7. Order

1. Content first: five pieces with real covers through the admin, so the wheel turns and the
   grid stops repeating. Nothing below shows without it.
2. Backend additions 1–3 (one afternoon), then the Contact forms shaped by policy and the share
   footer with the label.
3. Throughlines and owner pages — the block renderer moves to a shared component and both pages
   are an hour each after that.
4. CV with print; the redirect-before-404; the `<head>` links for the sitemaps.
5. Search overlay.
6. Index rows past nine pieces; `?tag=`.
7. The route-coverage guardrail, per-component states, Playwright against the dev API.
8. Admin: share links (create with label, lens, pitch, highlighted pieces, expiry; revoke; the
   opens list from §6.13), feedback moderation (approve, reply, withdraw, export), taxonomy
   (technologies with icon key and site, tools, tags, disciplines), the history editors with the
   logo picker (experience, education, certificates), pages, threads; then themes (the
   owner's palette and type within the system), notifications (Telegram and email channels,
   which events), redirects, audit, revisions, the assistant, passkey registration.
9. Motion: one specification for how things arrive - the view transition on the face switch
   (done), covers that fade from the blurhash (done), the Orbit's turn, section reveal on scroll
   (opacity and 8px, 300ms, once, never on reduced motion), the index cards staggering 40ms.
   Nothing bounces; nothing moves that the reader did not ask to move.
10. Covers: one style rule for every cover - 3:2 on cards, 16:10 on the lead, the owner's focal
    point honoured by `framing`, no text on images, the kind said by the card not the picture.

## 8. What the admin found the backend still lacks (2026-10-05)

The admin now reaches every owner route. Building it turned up these gaps; none blocks a
screen, each makes one worse than it could be. Fixed already: a page save cleared its social
image (31b0913).

- **Reads the owner lacks.** No owner GET lists or reads pages and threads (the admin uses the
  heavy `/export`); no per-list read for history; no read of saved preferences or of whether
  two-factor is on; no read of existing translations (the admin falls back to public `?lang=`).
- **Fields the DTOs drop.** `FeedbackAdminDto`: publishedAt, moderatedAt/By, the work title, a
  way to tell withdrawn from rejected. `ShareLinkDto`: the practice/kind/tag filter;
  update has no privateNote; views give a slug, not a title. `TechnologyDto` has no slug;
  `ToolDto` no slug/icon/site. `UserDto` no lock state; `CurrentUserDto` no role.
  `WorkItemSummaryDto` no award count, no SEO.
- **Enums nobody lists.** TechCategory, ToolCategory, FacetKind, AudienceLens, PageKind,
  EmploymentType, LanguageProficiency, SkillTier/Level, notification kinds/channels/urgencies,
  supported languages - all copied into the admin by hand, all able to drift.
- **Behaviour.** Quiet hours drop notices rather than holding them; POST two-factor enrols
  without checking a code; PUT pages needs If-Match but no read gives an ETag; sections PUT
  cannot clear a layout/motion/style; a preset cannot be applied and its shape differs from a
  section's; old-slug redirects cover only the portfolio and work lookups; the public site never
  calls `redirects/resolve`, so owner redirects do nothing yet; site settings (robots,
  canonical host, favicon…) are stored but nothing public reads them.
- **Notifications plumbing.** No service worker and no VAPID key endpoint, and `WebPushSender`
  does not sign with VAPID, so web push cannot work end to end; no `/start` flow to link a
  Telegram chat (the chat id is pasted by hand); no report of which channels the server has
  configured.
- **Assistant.** Conversations are keyed by a session key the DTO does not carry, so one
  started in another tab can be read but not continued; older turns lose their citations.
- **Frontend.** The public site has no routes for owner pages or throughlines yet.
