# Folio — design system

Derived from the API, not from a moodboard. 201 endpoints - twenty-seven of them public - decide what pages exist, what each
one must be able to show, and therefore what components have to exist and in which states.

Generated with `ui-ux-pro-max` (pattern: Portfolio Grid · palette: Portfolio monochrome) and then
reasoned against the domain.

The typefaces it proposed — Playfair Display and Source Serif 4 — are **not** the ones that were
built, and neither is the display-serif-over-sans pairing that followed them. `typography.css`
loads Bricolage Grotesque and Noto Sans Georgian, and the code is what a browser renders, so it
is what this document now describes. The generated names survived here long enough to become a
second answer to a question that already had one.

One rejection worth recording: the tool's default palette for this query was a saturated violet
with a green CTA. That is the exact SaaS-template look the project is trying not to have, so the
monochrome Portfolio/Personal palette from the same database was used instead.

---

## 1. What the API says the site is

Every public endpoint is a page or a piece of one. Reading them backwards gives the sitemap:

| Endpoint | Page | Must display |
|---|---|---|
| `GET /public/portfolios/{slug}` | Home | profile, availability, sections, showcase, skills, contact |
| `GET /public/portfolios/{slug}/work` | Index | paged list, filter by kind, empty state |
| `GET /public/portfolios/{slug}/work/{workSlug}` | Case study | 8 block types, seo, kind-specific fields |
| `GET /public/portfolios/{slug}/search` | Search | results, min-2-char rule, empty result |
| `GET /public/portfolios/{slug}/cv?lens=` | CV | three lenses, print stylesheet |
| `GET /public/portfolios/{slug}/feedback` | Home + About | published testimonials, owner reply |
| `POST /public/portfolios/{id}/feedback` | Contact | form, rate limit 5/10min, policy-driven fields |
| `GET /s/{token}` | Share link | intro message, highlighted items, noindex |
| `GET /public/.../llms.txt`, `sitemap.xml` | — | no UI |

Nine routes. Everything else is admin, and admin is a later stage.

**Consequence:** the site has three depth levels — home, index, case study — so breadcrumbs are
wrong here (the database's own rule: breadcrumbs need 3+ levels *below* the root). A persistent
back-to-index link on the case study is the correct pattern instead.

---

## 2. Grid

One 12-column grid, four breakpoints. Content max width is 1240px; prose is capped separately at
68ch because line length is a reading constraint, not a layout one.

| Breakpoint | Columns | Gutter | Margin | Index rows | Feature card |
|---|---|---|---|---|---|
| 375 (mobile) | 4 | 16px | 20px | stacked, no meta column | full width, 4:3 |
| 768 (tablet) | 8 | 20px | 32px | number + title + year | full width, 3:2 |
| 1024 (laptop) | 12 | 24px | 40px | full row | 7 of 12 image, 5 text |
| 1440+ (desktop) | 12 | 24px | auto (1240 max) | full row | 7 of 12 image, 5 text |

The case study body is a two-track grid: `minmax(0, 68ch)` for prose and `1fr` for the rail.
Media blocks span both tracks, which is what lets a screenshot break the measure without
breaking the page.

---

## 3. Type scale

A perfect fourth (1.333), fluid between 375 and 1440 with `clamp()` so nothing steps.

| Token | Min | Max | Used for |
|---|---|---|---|
| `--step--1` | 13.3px | 14.2px | metadata, captions, labels |
| `--step-0` | 16px | 18px | body |
| `--step-1` | 21.3px | 24px | index row titles, lead paragraphs |
| `--step-2` | 28.4px | 32px | section headings, decision title |
| `--step-3` | 37.9px | 42.6px | case study title |
| `--step-4` | 50.5px | 56.8px | metrics |
| `--step-5` | 67.3px | 75.7px | home headline |

Body 16px minimum, line-height 1.7 for serif prose and 1.5 for the display face. Georgian gets
1.75, because it sits taller at the same size.

**Two families, split by `unicode-range`.** Geist covers Latin in every role, display and text;
Noto Sans Georgian covers `U+10A0–10FF` (and the Mtavruli and Nuskhuri blocks). The browser picks
per glyph, so a Georgian headline is the same size on the same line as an English one. Geist Mono
sets the meta labels and code. `folio-app/src/styles/typography.css` is the source; this paragraph
once named Bricolage Grotesque and JetBrains Mono, which the site has not loaded since v12.

All load with `font-display: swap`. Geist and Geist Mono are served from the site's own `/fonts`
— a third-party font stylesheet costs a DNS lookup, a TLS handshake and a round trip before the
first glyph, which lands on LCP. Noto Sans Georgian still comes from Google Fonts until it is
self-hosted too. Until Geist arrives the page is drawn in Arial scaled to Geist's width and given
its ascent and descent (`size-adjust`, `ascent-override`, `descent-override`), as the v10 sheet's
font-loading note asks: the words take the room they will keep, and nothing reflows on the swap
(the CV on a phone had CLS 0.27 from exactly that).

---

## 4. Colour

Monochrome with one accent, and the accent is deliberately rare.

The values live in one place - `FRONTEND-DESIGN.md` §6 - and a guardrail reads that table
against `tokens.css` on every run. This section used to carry its own table, in token names the
stylesheet never had (`--ink`, `--bg`) and in a cool grey the browser never rendered. Two
designs, and a document that could not have matched the code because it did not share its
vocabulary. The same document had already caught itself once on
the typefaces and written the rule down; the palette was the second time. There is one table now.

The accent appears in exactly five places: availability status, hovered index number, the
Decision label and its choice, code keywords, and the one inline link in a paragraph. In a
monochrome system a single colour only works while it stays scarce.

Every pair clears WCAG AA against both grounds - measured, not asserted. The domain refuses to
persist a `ThemePalette` that fails contrast, so a runtime theme that broke this could not be
saved in the first place.

---

## 5. Spacing

An 8px base with a modular ramp. Nothing between steps.

`4 · 8 · 16 · 24 · 40 · 64 · 104`

Section rhythm: 104px between major sections on desktop, 64px on mobile. Card internals use
16/24. Touch targets are 44×44 minimum with 8px between them.

---

## 6. Component inventory

Every component, with every state it must handle. A component missing a state is how a dead API
ends up looking like a slow one.

### Chrome

**Header** — sticky, 56px, hairline bottom, backdrop blur. Contains name, three links, and the
lens switch on desktop only. On mobile the lens moves into the hero, because a 375px header
cannot hold both. Content gets `scroll-margin-top: 72px` so anchors are not hidden under it.

**Footer** — next-in-index link, email, three social links. No sitemap, no newsletter.

### Home

**Hero** — availability dot, headline, standfirst, metadata rail. States: loaded, loading
(skeleton for headline and standfirst), error (message plus retry).

**Lens switch** — segmented control, three options, `aria-pressed`, arrow-key navigable. Changes
order, count and emphasis of the index; writes `?lens=` to the URL so the state is shareable and
the back button works.

**Featured card** — 7/5 split on desktop, stacked below 768. Image is `<img>` with explicit
width and height so nothing shifts. Hover: image scales to 1.03 over 600ms, title gains an
underline. Focus: same treatment, triggered by `:focus-visible` on the wrapping link.

**Index row** — number, title, subtitle, kind, year. Hover and focus: background lifts to paper,
number turns accent, title goes italic. The whole row is one link, 64px tall, which clears the
44px target with room.

**Skill list** — grouped by tier, never a percentage bar. The API returns tier, optional level
and a note; a bar would invent precision the data does not have.

**Testimonial** — quote, author, context, optional owner reply. Reply is visually nested, since
it is a response and not a second testimonial.

### Index page

**Filter bar** — All / Software / Media / Design, driven by the API's `filter` parameter. Writes
to the URL. Shows result count. Empty state names the filter that produced it.

**Pagination** — the API is paged at 12; the UI uses a "Load more" button rather than numbered
pages, because an index of six to twenty items has no page two worth naming.

### Case study

**Masthead** — kind, dates, title, standfirst, metadata rail (role, stack, links).

**Eight blocks**, each its own component:

| Block | Notes |
|---|---|
| Rich text | prose column only, drop cap on the first paragraph |
| Media | three widths — inline, full, bleed; alt text required, mirroring the domain |
| Code | file name header, no client-side highlighting; Shiki runs on the server |
| Diagram | source plus written steps; Mermaid lazy-loads only on pages that have one |
| Comparison | native `<input type="range">`, keyboard-operable before hydration |
| Decision | context → choice → cost, as a sequence; the choice is set at display size |
| Metrics | up to four, tabular numerals, no icons or deltas |
| Embed | link card by default; the iframe loads on request, not on page load |

**Next in index** — a footer link, since a case study with no exit is a dead end.

### Contact

**Feedback form** — name, email, optional rating, message. Labels are always visible; validation
runs on blur; errors sit next to their field with `role="alert"`. The submit button shows
pending, then success or the server's error code translated into a sentence.

The form's shape is not fixed — it comes from the portfolio's `FeedbackPolicy`. If the policy
requires identity the email field is required; if it requires a rating the stars appear. The UI
reads the policy rather than hard-coding fields.

### Universal states

Every data-bound component implements four: **loading** (skeleton matching the final layout, so
nothing shifts), **ready**, **empty** (says what is missing and what to do), **error** (says what
happened, offers a retry, shows the trace id).

Skeletons match the real dimensions exactly. A skeleton of the wrong size trades a spinner for a
layout shift, which is worse.

---

## 7. Motion

Three durations, one easing. `cubic-bezier(0.2, 0, 0, 1)` throughout.

| Duration | Used for |
|---|---|
| 150ms | colour, border, background |
| 300ms | position, opacity, small transforms |
| 600ms | image scale on hover |

Index rows and cards enter with a staggered reveal — 400ms, 60ms apart, `back.out(1.4)`, which is
the database's Standard tier. It runs once on first paint and never on filter changes, because
re-animating a list the reader is already looking at is disorienting rather than delightful.

`prefers-reduced-motion` collapses every duration to 1ms. This is not decoration: the domain
refuses to store a motion-heavy spec without a reduced-motion fallback, and honouring the
preference in CSS is the other half of that promise.

Never animate `width`, `height` or `top`. Transform and opacity only.

---

## 8. Loading strategy

Server-rendered HTML arrives complete — the first paint is content, not a shell. Hydration
replays events, so a click during load is not lost.

Above the fold: hero image `fetchpriority="high"`, fonts preloaded, no lazy-loading. Below:
`loading="lazy"` and `decoding="async"` on every image, with width and height always set.

Route-level code splitting; the admin bundle never reaches a visitor. Mermaid and any embed
iframe load on demand.

Budgets, enforced in CI: LCP under 2s, CLS under 0.05, INP under 200ms, initial JavaScript under
150KB.

---

## 9. Accessibility

Not a checklist item — the same guarantee the domain already enforces, carried into the DOM.

Sequential headings, one `h1` per page. Skip link, first in tab order. Focus visible everywhere,
never removed, styled to match. Colour never the only signal — the active lens is filled, not
merely tinted. Every image has alt text, which the domain makes impossible to omit. Forms have
visible labels and errors announced with `role="alert"`.

Verified by Playwright plus axe-core over every public route, in the same CI file that runs the
backend's four suites.

---

## 10. What this rejects, and why

**Card grids of equal tiles.** The strongest single tell of a generated portfolio. The index is a
numbered list; only the featured piece gets a card.

**Percentage skill bars.** The API returns tier and level, not a number. A bar would invent
precision.

**Icon rows and emoji.** The database's own rule, and correct: an emoji is not an icon.

**Carousels on the home page.** Content that hides itself is content nobody reads.

**A cookie banner.** There is nothing to consent to — no third-party scripts, no analytics
cookies, and share-link attribution is data you sent yourself.
