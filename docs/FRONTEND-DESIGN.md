# Folio — frontend design

Every page, every component, every state, every number — decided before it is built, and derived
from two sources that cannot drift: the API's contract (`/swagger/v1/swagger.json`, which now
declares what every operation returns) and the tokens the browser actually renders
(`folio-app/src/styles/tokens.css`). Where an earlier revision of this document disagreed with
either, the code was right and the document was stale. That happened twice — the typefaces and
the palette — and both times the rule was the same: **the code is what a browser renders, so it
is what this document describes.**

The previous revision was written against 104 endpoints. There are 201, twenty-seven of them
public. It did not know about throughlines, the share link's own page, or the four sub-resources
a game case study has. This one is derived from the contract, and the field-coverage guardrail
(§18) is what stops it going stale again.

---

## 1. The one rule behind every decision

Generated portfolios share a small, recognisable set of tells. Naming them is more useful than
naming a style, because they are avoidable individually:

| Tell | What is done instead |
|---|---|
| Centred hero, gradient headline, two buttons | Name hard against the left edge, one link, no gradient |
| A grid of identical cards | First card spans seven of twelve columns at 3:2; the rest are rows |
| `rounded-2xl` cards, soft shadow, light-grey page | Hairline rules, a 2px radius, warm paper |
| Inter everywhere | Instrument Serif for display, Public Sans for text; Georgian by `unicode-range` |
| Purple-to-blue accent | One accent, burnt sienna, in five places and nowhere else |
| Emoji headings, bento boxes, glassmorphism, WebGL backgrounds | None of them — SPEC §12 rejects the last by name |
| Symmetry everywhere | Deliberate asymmetry in the hero and the work grid |
| Motion for its own sake | Motion only where it explains something |
| A hero carousel | Never. Two "sliders" exist and both compare rather than hide |
| Placeholder copy and stock imagery | Real work, real screenshots, real decisions. Half of what makes a page look built by a person is that a person had something to show |

Anything below that looks unusual is unusual on purpose.

---

## 2. Pages

Derived from the twenty-seven public routes. Ten templates, fourteen routes.

**Navigation goes to pages, never to anchors.** An earlier mock-up linked Work, About and
Contact to sections of Home. That makes one long page pretending to be a site, and it makes the
header say three things that are all "scroll down". Each is a page of its own; Home opens the
subject in a line or two and the header is how a reader gets to the rest.

| Route | Template | Data | Rendered |
|---|---|---|---|
| `/` | **Home** | `GET /public/portfolios/{slug}` + `/work` | SSR, cached 60s. A hub of about a screen and a half: hero, a work teaser, three lines of About |
| `/work` | **Index** | `/work` (paged) or `/work/cursor` | SSR |
| `/about` | **About** | `/public/portfolios/{slug}` + `/feedback` | SSR. The whole person: bio, experience, education, certificates, languages, awards, every skill with evidence, testimonials |
| `/contact` | **Contact** | the policy from the portfolio; `POST /feedback`, `POST /cv/request` | SSR. Email, socials, the two forms |
| `/work/{slug}` | **Case study** | `/work/{slug}` + `/related`; `/panels` `/systems` `/play` when the facet is Game | SSR, View Transition from the card |
| `/threads` | **Throughlines** | `/threads` | SSR |
| `/threads/{slug}` | **Throughline** | `/threads/{slug}` | SSR |
| `/{pageSlug}` | **Page** | `/pages/{slug}` | SSR — owner-authored pages such as `/method`, `/now` |
| `/cv` | **CV** | `/cv?lens=&focus=` | SSR, print stylesheet. The About page's history, reordered by the lens and formatted to print — "Print CV →" from About |
| `/s/{token}` | **Share** | `/s/{token}/portfolio` + `/s/{token}/work` | SSR, `noindex`, the whole portfolio tailored |
| `/s/{token}/work/{slug}` | Case study | `/s/{token}/work/{slug}` | Same template, share-scoped data |
| `/search` | — | `/search?q=` | Not a page: a ⌘K overlay on every route |
| `*` | **404** | `/redirects/resolve?from=` first | A moved URL answers 301 before it answers 404 |

Three depth levels — home, page or index, item — so no breadcrumbs. A case study carries a persistent
"← Work" link and a "next in index →" in the footer instead.

`sitemap.xml`, `video-sitemap.xml`, `structured-data.json`, `llms.txt` and `/architecture` have
no UI; the SSR layer emits the first three into `<head>` and the last is a link in the footer.

---

## 3. Navigation

**Header** — sticky, 56px, hairline bottom, `backdrop-filter: blur(8px)` over the paper. Left:
the name in Instrument Serif at `--step-0`. Right: the links — Work, About, Contact, then any
owner page flagged `showInHeader` — and the lens switch on ≥1024. Every link is a route. The
three fixed ones are the site's shape; the owner pages after them are the owner's, in the order
the owner set, so the header is data the same way Home's sections are. Below 1024 the lens moves into the hero, because a 375px header cannot
hold both. Content gets `scroll-margin-top: 72px` so an anchored section is never hidden under
it. On a share link the header shows the pitch's headline instead of the portfolio's, because the
recipient was sent a specific person.

**Lens switch** — a segmented control, three options: Recruiter · Engineer · Client. `role="group"`
with `aria-pressed`, arrow keys move between options. It writes `?lens=` to the URL, so the state
is shareable and the back button works. What it changes is documented in §7.

**⌘K / Ctrl+K** — opens search from any route. Also a magnifier button in the header for people
who do not know the shortcut. Two characters minimum (the API refuses one), results grouped by
kind, arrow keys, Enter navigates, Esc closes, focus returns to where it was.

**Footer** — three columns on ≥768, stacked below. Next in index (title and kind). Email, as text,
not a form. The socials the contact carries, as their kind's name. A line for `/architecture` and
`llms.txt`, small, `--faint`. No sitemap, no newsletter.

**Skip link** — first focusable element on every page, visible on focus.

---

## 4. Grid and breakpoints

One 12-column grid. Content max width 1240px. Prose is capped separately at 68ch, because line
length is a reading constraint and not a layout one.

| Breakpoint | Columns | Gutter | Margin | Index row | Featured card |
|---|---|---|---|---|---|
| 375 | 4 | 16px | 20px | stacked, no meta column | full width, 4:3 |
| 768 | 8 | 20px | 32px | number · title · year | full width, 3:2 |
| 1024 | 12 | 24px | 40px | full row | 7 of 12 image, 5 text |
| 1440+ | 12 | 24px | auto | full row | 7 of 12 image, 5 text |

The case study body is two tracks: `minmax(0, 68ch)` for prose and `1fr` for the rail. A media
block with `Wide` layout spans both tracks; `FullBleed` breaks the page container to the viewport
edge. That is what lets a screenshot break the measure without breaking the page.

Container queries (`@container`) rather than media queries inside components, so a card is the
same card in the index, in the share page's showcase, and in the admin preview.

---

## 5. Type

One family, **Bricolage Grotesque**, in every role: its optical-size axis (12–96) makes it a text
cut at 16px and a display cut at 48px, so one voice runs from the name on Home to a caption under
a picture. **Noto Sans Georgian** covers `U+10A0–10FF` by `unicode-range`, so a Georgian headline
is the same size on the same line as an English one. **JetBrains Mono** appears inside code
blocks only — never as a label. The earlier pairing, a display serif over a neutral sans on warm
paper with a terracotta accent, is the single most common look generated tooling produces; it was
replaced for that reason, not for taste. The families load from Google Fonts until they are
self-hosted in `/fonts`.

A major third (1.25), fluid between 375 and 1440 with `clamp()` so nothing steps. Five steps stay
within reading distance of each other; nothing on a page is larger than the name. These are the
values in `tokens.css`:

| Token | 375 | 1440 | Used for |
|---|---|---|---|
| `--folio-step--1` | 14px | 14.4px | Metadata, captions, labels — sentence case, never tracked capitals |
| `--folio-step-0` | 16px | 17px | Body. Line-height 1.6; Georgian 1.7 |
| `--folio-step-1` | 19px | 20px | Lead paragraphs, the face's headline, card titles |
| `--folio-step-2` | 23px | 25px | Section headings on Home, the piece in front of the wheel, the Decision title |
| `--folio-step-3` | 28px | 32px | Page titles' second rank, section headings on About, metrics |
| `--folio-step-4` | 34px | 40px | Page titles — Work, About, Contact, the case study |
| `--folio-step-5` | 42px | 52px | The name on Home |

Headings get `text-wrap: balance`. Prose gets `text-wrap: pretty`. Numbers in columns get
`font-variant-numeric: tabular-nums`. `font-optical-sizing: auto` is on, so the display cut is
used from `--step-3` up and the text cut below.

---

## 6. Colour

White paper, cool ink, and one cobalt. The greys carry a trace of the cobalt, so they read as
chosen rather than default; the accent is still the only colour that is not a neutral, and it
is scarce on purpose: a link, the current page's dot in the island, the focus ring, a filled
control under white text. These are the values the browser renders (the design sheet's v12
palette, "ink"):

| Token | Light | Dark | Role |
|---|---|---|---|
| `--folio-bg` | `#FFFFFF` white | `#0B0C10` | The page |
| `--folio-ground` | `#F5F6F8` | `#0F1116` | A solid panel ground: the admin rail, a soft panel, a band of facts |
| `--folio-surface` | `#FFFFFF` | `#15171E` | Cards, the island header over content |
| `--folio-raised` | `#EEF0F3` | `#1E2129` | Hover, chips, skeletons, the ground a cover arrives on |
| `--folio-text-title` | `#0B0C0F` | `#F4F5F8` | Headings, names. 19.6:1 light, 17.9:1 dark |
| `--folio-text` | `#23252B` | `#D2D5DC` | Ink. 15.3:1 light, 13.3:1 dark |
| `--folio-text-muted` | `#575C68` | `#A0A5B1` | Metadata. 6.7:1 light, 7.9:1 dark |
| `--folio-text-faint` | `#646974` | `#878D9A` | Meta, dates, captions. 5.5:1 light, 5.9:1 dark; 4.8:1 on raised |
| `--folio-accent` | `#1D4ED8` cobalt | `#8AB0FF` | 6.7:1 light, 9.1:1 dark |
| `--folio-signal` | `#15803D` | `#3DD68C` | The dot that says "available": a mark, never text |
| `--folio-error` | `#C62828` | `#FF6B6B` | A field's error edge and message. 5.6:1 light, 7.0:1 dark |
| `--folio-border` | `#E2E4E9` | `#272A33` | Hairlines only |
| `--folio-edge` | `#CDD1D9` | `#363A46` | The edge of a control - button, field, chip, brand tile - a step darker than a hairline, so it reads as pressable before the pointer reaches it |

The accent appears where a reader needs it and nowhere else: a link, the current page's dot,
the focus ring, and a filled control (`--folio-accent-solid` under `--folio-on-accent`). In a
monochrome system a single colour only works while it stays scarce. Backgrounds never take it; a
band that wants weight goes dark instead.

Every text token clears WCAG AA on both grounds - the ratios above are computed from these
values, not asserted - and a guardrail reads this table against `tokens.css` so the two cannot
disagree again. The two marks that are not text, the availability dot and a field's edge under
the pointer (`--folio-control`, 3.5:1 light, 3.8:1 dark), clear the 3:1 the standard asks of a
component. The domain refuses to persist a `ThemePalette` that fails contrast, so a runtime theme
that broke this could not be saved.

**Dark** is a switch, not the OS. The site is light unless asked: the switch sets
`data-theme="dark"` on the root element and removes it for light, and `prefers-color-scheme` is
not consulted. One band can go dark inside a light page (`.folio-band-dark` re-declares the dark
column), which is how a film still sits on black without the page around it changing. Images are
not dimmed; the paper simply goes dark around them.

**Runtime themes.** A `PresentationProfile` from the API is written onto these same custom
properties by `ThemeApplier`, so the whole site re-themes with no rebuild - which is why every
value above is a custom property and why Tailwind is not here.

---

## 7. What the face changes, and what the lens changes

Two dimensions, and the order matters.

**The face** - the profession - is the switch the site is built around. "Fullstack developer",
"Game developer", "Film director" are the owner's `professions`: a title, a headline and the
disciplines that version shows, one of them the default. Home opens on the default; `?as=game`
on any address opens the game developer's portfolio and a share link carries it. Every section
narrows to the face's disciplines - the work is fetched already narrowed, and a skill, a role, a
degree or a certificate filed under another discipline is not shown. A section with nothing for
the face is not shown either. The hero's title and headline are the face's. The switch sits at
the right of the header on every page, short titles ("Fullstack · Game · Film"), the active one
pressed; choosing changes the address, so the back button undoes it. The first version of this
site built the lens below as the visible switch and showed every discipline at once, which put
"who also ships games and films" beside a name that was meant to read "Fullstack developer" -
the owner's thesis is that a reader sees one profession, and can be handed another.

**The lens** - Recruiter, Engineer, Client - is the second dimension: the same face, reordered
and re-emphasised for whoever is reading. It is kept as state and used for ordering; it is not a
visible control until the face has been proven on every page.

| | Recruiter | Engineer | Client |
|---|---|---|---|
| Hero standfirst | Availability and a one-line summary first | The stack, in one line | What was delivered, for whom |
| Work order | Most recent, published, with a cover | Most technically dense (Code facet, Decision blocks) first | Most visible outcome (metrics, film, playable) first |
| Featured card | Latest | The one with the most Decision blocks | The one with a playable or a film |
| Index row metadata | Year · kind | Stack · year | Outcome · year |
| Case study rail | Role, dates, links | Stack, decisions, systems | Metrics, media, play |
| CV | Chronological | Skills first | Outcomes first |

Changing the lens runs the reorder as a **View Transition** on the list, 240ms, with each card
keyed by its id so a card that moves is seen moving rather than replaced. Under reduced motion it
is a 1ms cross-fade. The switch is the thesis made visible; this is the one place motion is doing
the explaining.

---

## 8. Home

Sections are **data**. The portfolio declares which exist, in what order, with what visibility
and — for Work — a filter. The API's default is `Work · About · Skills · Testimonials · Contact`;
the domain knows ten kinds. Home is a `<section-host>` that reads `sections` and renders the
component for each kind in the declared order. Hard-coding the order would make the owner's
reordering do nothing, which is the same defect the backend was found to have nine times over.

**Drawn as the sheet, or as composed (2026-10-20).** The v13 sheet draws Home's work as the ring
and the parts of the person as one bento, and About's parts as cards on a timeline; a section
with no design of its own is drawn that way. A section the owner composed — a layout, motion,
style or card of its own, or a Work band narrowed by a filter — is drawn in its place by the
section host and the composition engine instead (`composedSection` in `section-host.ts`), so what
the Layout screen saves is what the page shows; the About section's style and motion are its
bio's. Orbit is the ring. `tools/verify/composition.py` holds the two together.

**Hero** (always first, not a section). Left-aligned, seven columns of twelve on ≥1024.

- Eyebrow: the availability dot (8px, accent, `animation: pulse 2.4s` only when `OpenToWork` or
  `OpenToBoth`, still under reduced motion) and the word beside it. `OpenToWork` → "Open to work",
  `OpenToFreelance` → "Open to freelance", `OpenToBoth` → "Open to work and freelance",
  `Unavailable` → nothing rendered. Never the enum name.
- Name at `--step-5`, Instrument Serif, `text-wrap: balance`.
- Standfirst: the headline at `--step-1`, Public Sans, `--text-muted`, max 32ch. What it says
  depends on the lens (§7).
- Metadata rail below, `--step--1` uppercase: location · default locale · the three social kinds
  as links. Absent fields are absent, not dashes.
- On <1024 the lens switch sits here, under the rail.
- States: loaded; loading (skeleton for name and standfirst, same box height so nothing shifts);
  error (the message and a retry — never a blank).

**Work** (`SectionKind.Work`). Heading "Selected work" at `--step-2`, hairline above. The section's
own `filter` (facets, disciplines, tags) is applied to `/work` before the lens reorders it. First
item is the featured card (§10); the next up to seven are index rows; then "All work →". Empty
state: "Nothing published yet." in `--text-muted`, and the section is still rendered so the owner
sees where it will go.

**About** (`SectionKind.About`). Bio as prose at 68ch — Markdown, with the one accent inline link
allowed. Beside it on ≥1024, in the rail: the avatar at 4:5, greyscale until hover.

**Skills** (`SectionKind.Skills`). Grouped by tier (Primary, then the rest), each a row: technology
name at `--step-0`, level as a five-segment bar in `--border` with the reached segments in
`--text` — not the accent — and **evidence**: the work items that prove it, as small links. A
skill nobody can point at is shown without evidence, quietly. This is the section that separates
a portfolio from a résumé, and the API carries it.

**Experience** (`SectionKind.Experience`). A timeline: role at `--step-1`, company, dates in
tabular numerals, the summary at 68ch, highlights as a plain list. Company URL as the name's link.
`type` (FullTime, Contract, …) as an eyebrow. Disciplines are what a filtered share link uses to
narrow this; they are not shown.

**Education** (`SectionKind.Education`). Same timeline component, sparser: institution, programme,
dates, description if present.

**Certificates** (`SectionKind.Certificates`). A quiet list, not a wall of badges: title,
issuer, month and year, and the credential URL as "Verify →" when present. Image only when the
owner attached one, at 48px, inline. Absent by default in the section order; the owner turns it
on.

**Awards**, **Languages** — same list component. Languages as "Georgian — native · English —
professional", one line.

**Where the rest went.** Experience, Education, Certificates, Awards, Languages, the full
Skills list and the Testimonials are the About page (§15), rendered by the same section
components from the same `sections[]` order. On Home a section of those kinds renders as its
one-line teaser and a link; on About it renders in full. One component per kind, two densities,
decided by a `density` input rather than by a second component.

**Testimonials** (`SectionKind.Testimonials`). From `/feedback` — published only. On Home, a
teaser of one pull quote; on About, all of them. Each: the body
as a pull quote at `--step-1` in Instrument Serif, the author's name and context (Client,
Colleague, …) beneath at `--step--1`, the rating as five small marks in `--text` when present, and
the owner's reply, indented, when there is one. At most three on Home; "More →" to `/about`.

**Contact** (`SectionKind.Contact`). Two things side by side on ≥768. Left: the email as a large
link at `--step-2` and the socials. Right: the feedback form, shaped by the policy — the API says
whether it accepts feedback, needs approval, allows anonymity, requires a rating — so fields
appear only when the policy asks for them. The CV request is a second, smaller form: email only,
"Send me the CV". Both post, both show the rate-limit refusal in words, both say what happens
next ("waiting for approval", "the link is in your inbox").

---

## 9. Case study — the page that matters

`/work/{slug}`. Title at `--step-3`; the facets as eyebrows (`Code · Game`); the period in tabular
numerals; the summary as a lead at `--step-1`. Then the cover, `Wide`, with its stored width and
height so it reserves its box. Then the blocks, in order, in the two-track grid.

**The eight blocks**, each a component in `projects/design`:

| Block | Component | Layout |
|---|---|---|
| RichText | `prose` | 68ch. Markdown → HTML on the server, sanitised. Headings inside a block start at `--step-2`. Code spans in Public Sans Mono |
| Media | `media-figure` | `Inline` 68ch · `Wide` both tracks · `FullBleed` viewport. Image or video (§11). Caption in `--step--1` |
| Code | `code-block` | Wide. Language label top-right, `highlightRange` as a marked band, `scrollReveal` reveals lines on scroll when the owner asked for it. Keywords in the accent. Copy button |
| Diagram | `diagram-step` | Wide. `steps[]` rendered as a stepper: v1 → v2 → final, arrow keys, the current step's source as an SVG/Mermaid render. SPEC §12's "interactive case study" |
| Comparison | `comparison-slider` | Wide. Before and after. `Slider` is a draggable divider with direct manipulation and no easing; `SideBySide` two figures; `Toggle` a two-option switch. Keyboard: arrow keys move the divider 2% |
| Decision | `decision-panel` | 68ch. Title, context, the choice — in the accent — and the trade-off. The one block that says why |
| Metrics | `metric-row` | Wide. One to eight, each value at `--step-4` tabular, label beneath. Counts up on first view, 600ms, once; static under reduced motion |
| Embed | `embed-frame` | Wide, 16:9 reserved. YouTube, Vimeo, CodePen, Figma. A poster with a play button first; the iframe loads on click. Nothing third-party runs before the reader asks |

**The rail** (five columns on ≥1024, after the body on mobile): what the lens asks for (§7). For
a Game facet it also carries the three sub-resources — `/panels` (systems overview cards),
`/systems` (the architecture list), `/play` (the playable link, as a large button with the
platform and the engine beneath). For a Film facet: the external link as a poster with a play
button, the runtime, the role.

**Related** — `/related`, three cards at the end, ranked by the API.

**Footer of the page** — "← Work" and "next →", the next item in index order.

**View Transition** — the card's cover on Home carries `view-transition-name: cover-{id}`; the
case study's cover carries the same name. Navigating morphs one into the other, 400ms with
`--folio-ease`. Under reduced motion, a 1ms cross-fade. This is the single most expensive-looking
thing available for free, and it is the definition of motion that explains: the card *becomes*
the page.

---

## 10. Cards, rows and covers

**Featured card** — seven of twelve columns for the image at 3:2, five for text. Hover: image
scales to 1.03 over 500ms, title gains an underline in `--text`. Focus: identical, via
`:focus-visible` on the wrapping link. Eyebrow: facets as `CODE · GAME`, then the year.

**Index row** — a full-width row: number (tabular, `--text-muted`, turns accent on hover) · title
at `--step-1` · kind · year. Hover and focus lift the background to `--surface`. The whole row is
the link.

**Compact card** — used in the share page's showcase, in Related, and in the admin preview. Cover
at 16:9, title, one line of summary. Same component with a container query, not a variant.

**Cover images** — the API resolves every cover to `{url, width, height, altText, placeholder}`.
The `<img>` gets explicit `width` and `height` so nothing shifts, `loading="lazy"` below the
fold and `fetchpriority="high"` on the featured one, `decoding="async"`, and the placeholder as a
`background-image` blur-up under it. `alt` is the stored alt text; an empty alt is `alt=""`, never
the title repeated.

---

## 11. Media and video

`MediaKind` is `Image` or `Video`. Images as above.

**Video** in a media block: `<video>` with `poster` (the placeholder or a first-frame variant),
`preload="metadata"`, `playsinline`, native controls. Muted autoplay only when the owner marked
the block for it *and* reduced motion is off; otherwise a poster and a play button. Never audio
on load. A `Wide` video reserves its box from the stored dimensions.

**Film** work: the film itself lives on YouTube or Vimeo (ADR-9) and arrives through the Embed
block or the Film facet's external link — never as a self-hosted file. Poster first, iframe on
click.

**Game** work: the playable lives on itch.io, reached through `/play`. A large button, not an
iframe.

**3D** — stage 6. A `Model` media kind does not exist yet; when it does, a `model-viewer`
component renders a glTF turntable in one WebGL canvas behind the DOM, lazy, client-only, with a
poster fallback. 3D as content; never as background.

---

## 12. Motion — where, and only where

Six uses. Everything else is still. Durations and the easing are the theme's own tokens
(`--folio-duration-small/medium/large` = 150/300/500ms, `--folio-ease: cubic-bezier(0.2, 0, 0, 1)`),
so a theme with calmer motion calms all of it.

| Where | What | Values |
|---|---|---|
| Section reveal | Scroll-driven, `animation-timeline: view()`, pure CSS | `opacity 0→1`, `translateY(12px→0)`, over the first 20% of the section entering, once |
| Card cover hover | Scale | 1 → 1.03, `--duration-large` |
| Lens change | View Transition on the list | `--duration-medium`; cards keyed by id |
| Card → case study | View Transition on the cover | `--duration-large`; `view-transition-name: cover-{id}` |
| Metrics | Count-up on first view | 600ms, `--folio-ease`, once |
| Comparison slider | Direct manipulation | No easing — the divider is under the finger |

The availability dot pulses (`pulse`: `scale 1 → 1.4`, `opacity 1 → 0`, 2.4s, infinite) only
when the owner is open to something.

Keyframes are declared once in `styles/motion.css`; components reference them by name. Springs
are approximated with the single ease above — a real spring library is 20KB for a difference
nobody on this site would see.

**Every one collapses to 1ms under `prefers-reduced-motion`.** The domain refuses to store a
motion-heavy spec without a safe fallback, and this is the other half of that promise. View
Transitions honour it through `@media (prefers-reduced-motion) { ::view-transition-group(*) { animation: none } }`.

---

## 13. Buttons, links and forms

Two buttons, no more.

| | Fill | Text | Border | Hover | Use |
|---|---|---|---|---|---|
| Primary | `--text` | `--bg` | none | fill lightens 8% | Send, Play, Request the CV — one per view |
| Secondary | none | `--text` | 1px `--border` | border → `--text` | Everything else |

Both: `--step-0`, Public Sans 500, `padding: 10px 18px`, `--folio-radius-1` (2px), 44px minimum
hit target, `:focus-visible` a 2px `--text` ring offset 2px. Never the accent. Never uppercase.
Disabled is `opacity: .5` with `cursor: not-allowed` and stays focusable so a screen reader can
say why.

**Links** in prose: underlined, `text-decoration-thickness: 1px`, `text-underline-offset: 3px`,
`--text`; the single accent link per paragraph is the owner's choice in Markdown. Navigation
links: no underline until hover.

**Forms**: labels above, always visible; `--step--1` uppercase like eyebrows. Inputs 44px tall,
hairline border, `--surface` fill, `:focus` border → `--text`. Errors in words beneath the field
in `--accent`, `aria-describedby`, and the field gets `aria-invalid`. The server's error code is
the key into the translation table, so `feedback.rate_limited` reads correctly in both languages.
Submit disables and says "Sending…"; success replaces the form with what happens next.

**Tags / chips** (`tag-chip`): `--step--1`, hairline, 2px radius, never filled. Facets use the
same chip.

---

## 14. Share link — `/s/{token}`

The whole portfolio, tailored. `/s/{token}/portfolio` returns the same DTO as Home with the lens
applied, the filter applied to skills and history, the showcase and evidence trimmed to reachable
work, and the pitch's headline and bio in place of the portfolio's. So it is the Home template on
a different data source — one set of components, two routes — and the header shows the pitch's
headline because the recipient was sent a specific person.

Differences from Home: `noindex`, no lens switch (the owner chose it), the intro message as a
short letter above the hero in Instrument Serif at `--step-1` when present, and "Sent by Onise
for {label}" in the footer. Opening it records a view and tells the owner.

A revoked or expired link answers a page, not a 410 body: "This link has been withdrawn." with the
portfolio's public URL beneath. Being sent somewhere and finding a JSON error is the worst first
impression a link can make.

---

## 15. Throughlines, pages, CV, 404

**About** (`/about`) — the whole person, in the section order the owner set: the bio at 68ch with
the avatar in the rail, then Experience and Education as timelines, Certificates and Awards as
quiet lists, Languages as one line, every Skill by tier with its evidence, and every published
Testimonial with the owner's replies. "Print CV →" at the top right goes to `/cv`. This is the
page allowed to be long, because somebody who came here wants all of it.

**Contact** (`/contact`) — the email at `--step-2`, the socials, and the two forms shaped by the
portfolio's policy: leave a note (fields appear only as the policy asks), and "Send me the CV"
(email only). Each says what happens next. The same forms open as a modal from the header on
every other page, so nobody has to leave a case study to write.

**Throughline** (`/threads/{slug}`) — the claim at `--step-3` in Instrument Serif, then the
evidence: two or more work items, each a compact card with the owner's note beneath and, when an
`anchorBlockId` is set, a link straight to that block. The design argument of the whole site —
one thesis proved in two practices — so the page is spare: claim, evidence, nothing else.

**Page** (`/{slug}`) — owner-authored, the same block renderer as a case study, in 68ch. Title
from the page; `showInFooter` puts it in the footer's line.

**CV** (`/cv`) — one column, 68ch, the lens from `?lens=` and `focus` from `?focus=`. Sections in
the lens's order (§7). `@media print`: header and footer gone, links show their URL after them,
page breaks avoided inside entries, `--bg` white. "Download" is the browser's print — a PDF
pipeline is not needed to produce a PDF.

**404** — the name, "There is nothing at this address.", and the three navigation links. Before
it renders, the route asks `/redirects/resolve?from=` and follows a 301 if the owner moved the
page. A `Content-Type` of `text/html`, a real 404 status, no illustration.

---

## 16. Accessibility

Not a stage. Built in.

- Every page has one `<h1>`, landmarks (`header`, `nav`, `main`, `footer`), a skip link.
- Every interactive element reachable by keyboard in reading order; `:focus-visible` everywhere;
  nothing traps focus except the search overlay, which returns it.
- `lang` on `<html>` from the portfolio's default locale, and `lang` per card from
  `primaryLanguage`, so a screen reader reads Georgian with a Georgian voice.
- Images: the stored alt or `alt=""`. Video: a poster and native controls. Embeds: a `title`.
- Colour is never the only signal: the availability has a word, levels have a count, errors have
  text.
- Contrast: enforced by the domain on themes; checked by axe on every route in CI.
- Reduced motion: §12. Reduced transparency: the header blur falls back to an opaque surface.
- Touch targets 44×44 with 8px between.

---

## 17. Performance budgets — asserted, not hoped

| Metric | Budget | How |
|---|---|---|
| LCP | ≤ 2.5s on a 4G profile | SSR, self-hosted fonts, `fetchpriority=high` on the featured cover |
| CLS | ≤ 0.1 | Every image with width and height; skeletons the same size as content |
| INP | ≤ 200ms | No layout-thrashing scroll listeners; scroll-driven animation is CSS |
| Initial JS | ≤ 120KB gzipped | Public zone eager, admin lazy, Three.js behind a click |
| Fonts | 4 files, ≤ 160KB | Subset to Latin + Georgian ranges |

Lighthouse CI fails the build on any of these. A recruiter gives twenty seconds.

---

## 18. Controls — what makes "nothing missed" structural

The backend's lesson, applied: every defect found was built and never joined. These are the joins,
asserted.

1. **Field coverage.** Every property the contract declares on a public DTO is rendered by some
   component, or named in an allowance with a reason. The rule that would have caught `sections`
   being ignored and `seo` never read. Built: `FIELD-COVERAGE.md` places all 504 fields the 23
   public GET routes return - 380 shown, 76 spec, 7 head, 41 mechanics - and
   `OpenApiSnapshotRules.EveryPublicFieldHasAHome` holds it to the contract in both directions,
   and `FrontendRules.FieldCoverageIsBuilt` holds the code to the map: every component the map
   names must read every field the map gives it once the component exists, and the ones not yet
   built are listed, in the map's words, as the remaining work. The mock-up showed twenty-five
   of those fields; this is why a mock-up is not a plan.
2. **Route coverage.** Every public route in the contract is consumed by some page, or named.
3. **Component states.** Every component renders loading, empty, error and loaded; a Storybook-
   less story file per component enumerates them and a test renders each.
4. **Real-browser sequences.** Load, switch the lens, open a case study, back, reload on the case
   study, resize to 375, JS disabled (SSR alone), reduced-motion on. Playwright, against the real
   API in a container.
5. **Design ↔ code.** This document's palette and type tables are read by a test against
   `tokens.css`. When they disagree, the test fails and the document is what gets fixed.
6. **Budgets.** §17, in CI.
7. **axe** on every route.

The generated client (`npm run api:types`) is the eighth: a DTO that changes on the server breaks
this build, not a page in front of a visitor.

---

## 19. What building this needs

Named so it can be checked against, not assumed.

- **Angular 20** — standalone components, signals and `computed`, the new control flow, `input()`
  and `output()`, SSR with hydration and `withViewTransitions()`, lazy routes, `@defer`.
- **CSS** — custom properties as the theme surface, `clamp()` fluid type, container queries,
  `scroll-snap`, scroll-driven animations (`animation-timeline: view()`), View Transitions,
  `text-wrap: balance`, `unicode-range` font splitting, `@media (prefers-reduced-motion)`.
- **Typography** — pairing a display serif with a text sans, optical sizing, a modular scale, the
  Georgian script's metrics.
- **Accessibility** — ARIA patterns for a segmented control, a combobox (search), a slider; focus
  management; screen-reader testing.
- **Performance** — Core Web Vitals, image sizing and formats, font subsetting, bundle budgets.
- **TypeScript against a generated contract** — the types are the API's; the application aliases
  them and never restates them.
- **Three.js** — one canvas, glTF loading, a turntable, disposal; only when stage 6 arrives.
- **Playwright** — real-browser sequences against a containerised API.

---

## 20. Order of work

1. Section host + Hero + Work section + field-coverage rule. Home assembles from `sections`.
2. Case study with all eight blocks and the View Transition from the card. Two pages, one
   transition — the point at which "amazing or not" is visible.
3. Share link on the same components. The thesis, visible.
4. Index, throughlines, pages, CV with print, 404 with redirect resolution.
5. Search overlay, contact forms shaped by policy.
6. Playwright sequences, axe, Lighthouse CI.
7. Stage 6: the glTF turntable, and the `Model` media kind behind it.

Each step in the order the backend proved works: the control first, then the feature, then the
control broken to show it watches.
