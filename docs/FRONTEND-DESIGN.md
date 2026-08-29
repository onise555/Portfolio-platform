# Folio — frontend structure and wireframes

Everything the front end will contain, drawn before it is built. Nothing here contradicts the
roadmap; it fills in the part the roadmap only named.

---

## The one rule behind every decision

Generated portfolios share a small, recognisable set of tells. Naming them is more useful than
naming a style, because they are avoidable individually:

| Tell | What is done instead |
|---|---|
| Centred hero, gradient headline, two buttons | Name hard against the left edge, one link, no gradient |
| A grid of identical cards | First card spans two columns and uses a wider ratio |
| `rounded-2xl` cards, soft shadow, light-grey page | Hairline rules, one border radius token, warm paper |
| Inter everywhere | A serif display face, split from Georgian by `unicode-range` |
| Purple-to-blue accent | One accent derived from something — burnt sienna |
| Emoji headings, bento boxes, glassmorphism | None of them |
| Symmetry everywhere | Deliberate asymmetry in the hero and the work grid |
| Motion for its own sake | Motion only where it explains something |

Anything below that looks unusual is unusual on purpose.

---

## Folder structure — final shape

```
folio-app/
  projects/design/src/
    lib/
      components/       work-card, section-heading, prose, metric-row, decision-panel,
                        comparison-slider, code-block, media-figure, embed-frame, tag-chip,
                        lens-switch, availability-badge, timeline-entry, skill-list
      theme/            theme-applier (PresentationProfile -> CSS custom properties)
      motion/           reveal directive, stagger directive (both honour reduced-motion)
      a11y/             skip-link, visually-hidden
    public-api.ts       the only surface; deep imports fail the guardrails

  src/
    styles.css          tokens, typography, reset — document-level, so app-level
    styles/
      tokens.css        colour, type scale, spacing, radius, motion, measure
      typography.css    Latin + Georgian, matched by unicode-range

    app/
      core/
        api/            generated schema, typed client, ApiProblem
        async/          Remote<T> — loading | ready | error, never two states
        lens/           the three readings, as data
        seo/            title, description, Open Graph, JSON-LD
        i18n/           language switch, Accept-Language (stage G)
      public/
        home/
        work/           list with filters
        case-study/     the eight block types
        about/
        contact/
        share/          /s/{token}
      admin/            lazy, behind auth (stage G)
        auth/ portfolio/ work-editor/ media/ feedback/ sharing/ theme/

  tools/                architecture rules, contract drift check
  e2e/                  axe, server-rendered output, keyboard
```

---

## Grid and breakpoints

One 12-column grid, `1240px` maximum, gutters from the spacing scale. Three breakpoints, chosen
because the layout actually changes there — not because of device names.

| | Columns | What changes |
|---|---|---|
| `< 640px` | 4 | Single column. Lead card loses its span. Lens switch scrolls horizontally. |
| `640–1024px` | 8 | Two columns. Lead card spans both. Sidebar drops below content. |
| `> 1024px` | 12 | Three columns. Lead spans two. Case study gains its margin column. |

Type scales with `clamp()` and never jumps at a breakpoint. Spacing uses the same scale, so
nothing is a magic number.

---

## Home

```
┌──────────────────────────────────────────────────────────────┐
│  OPEN TO WORK                          ← accent, uppercase   │
│                                                              │
│  Onise                                 ← step-5, serif       │
│  Kobakhidze                            ← max-inline-size 14ch│
│                                                              │
│  Fullstack .NET / Angular developer.   ← step-1, muted, 46ch │
│  I build systems that explain          │
│  themselves.                           │
│                                                              │
│  [ RECRUITER ] [ Engineer ] [ Client ] ← the one interaction │
├──────────────────────────────────────────────────────────────┤
│  Selected work                         ← changes with lens   │
│  Four projects, newest first.          ← intro, also changes │
│                                                              │
│  ┌───────────────────────┬───────────┐                       │
│  │                       │  ┌─────┐  │                       │
│  │   LEAD CARD  16/10    │  │ 3/2 │  │  ← asymmetry lives   │
│  │                       │  └─────┘  │     here              │
│  │  SOFTWARE      2025   │  MEDIA    │                       │
│  │  Subtitle Translator  │  CEO Ep4  │                       │
│  └───────────────────────┴───────────┘                       │
│  ┌───────────┬───────────┬───────────┐                       │
│  │   3/2     │    3/2    │    3/2    │                       │
│  └───────────┴───────────┴───────────┘                       │
│                                                              │
│  3 more under Engineer.       ← never hides, states instead  │
├──────────────────────────────────────────────────────────────┤
│  About  ·  Work  ·  Contact  ·  CV        onise@example.com  │
└──────────────────────────────────────────────────────────────┘
```

The hero occupies roughly 70vh on desktop and does not fight for it — no scroll indicator, no
video background. The first thing below the fold is work, because that is what the visitor came
for.

---

## Case study — the page that matters

```
┌──────────────────────────────────────────────────────────────┐
│  ← Work                                                      │
│                                                              │
│  SOFTWARE · 2025 · C#, TypeScript, Cloudflare D1              │
│                                                              │
│  Subtitle Translator                    ← step-4             │
│  Real-time Georgian subtitles           ← step-1, muted      │
│  in the browser.                                             │
│                                                              │
│  [ Repository ]  [ Live ]     ← Engineer lens only           │
├──────────────────────────────────────────────────────────────┤
│                    ████████████████████                      │
│                    ██  COVER  16/9  ██                       │
│                    ████████████████████                      │
├─────────────┬────────────────────────────────────────────────┤
│  ON THIS    │  ## The problem                                │
│  PAGE       │  Prose at 68ch. Never wider — reading breaks    │
│             │  down past that regardless of screen size.      │
│  Problem    │                                                │
│  Decisions  │  ┌──────────────────────────────────────────┐  │
│  Results    │  │ DECISION                                 │  │
│             │  │ Why Cloudflare D1                        │  │
│  ← sticky,  │  │                                          │  │
│    desktop  │  │ Context   A shared translation memory    │  │
│    only     │  │           across every user.             │  │
│             │  │ Choice    D1 over Postgres.              │  │
│             │  │ Cost      Vendor lock-in; no full-text   │  │
│             │  │           search.                        │  │
│             │  └──────────────────────────────────────────┘  │
│             │   ↑ the one block no template produces —        │
│             │     accent left rule, surface background,       │
│             │     three labelled rows                         │
│             │                                                │
│             │  ┌────────┬────────┬────────┐                  │
│             │  │  392   │  19    │  <40ms │  ← metrics,      │
│             │  │  TESTS │ DEVICES│ LATENCY│    step-3 figures│
│             │  └────────┴────────┴────────┘                  │
│             │                                                │
│             │  ```csharp                                     │
│             │  // Shiki, highlighted on the server —          │
│             │  // zero highlighting JS reaches the browser    │
│             │  ```                                           │
│             │                                                │
│             │  [ before ▏after ]   ← comparison slider        │
└─────────────┴────────────────────────────────────────────────┘
│  Next: CEO Series →                                          │
└──────────────────────────────────────────────────────────────┘
```

**The eight block types, and how each is drawn:**

| Block | Treatment |
|---|---|
| `RichText` | 68ch measure, `text-wrap: pretty`, generous leading |
| `Media` | Inline, wide or full-bleed; caption in `step--1`, muted |
| `Code` | Shiki on the server, tokens from the theme, no copy button unless asked |
| `Diagram` | Mermaid, lazy, only on pages that contain one |
| `Comparison` | Draggable divider, keyboard-operable, labelled |
| `Decision` | Accent rule, surface fill, three labelled rows — the signature element |
| `Metrics` | Figures at `step-3`, labels uppercase at `step--1` |
| `Embed` | 16/9 frame, lazy, `loading="lazy"`, never autoplay |

---

## Work list

```
  All  Software  Media  Design        ← kind filter
  performance  chrome-extension  ai   ← tag filter, wraps

  ┌───────────────────────────────────────────────────┐
  │  2025 · SOFTWARE                                  │
  │  Subtitle Translator                              │
  │  Chrome MV3 extension…                    [cover] │
  └───────────────────────────────────────────────────┘
  ┌───────────────────────────────────────────────────┐
```

A list rather than a grid, because a list reads as an index and a grid reads as a gallery. Rows
are separated by hairlines, not boxes.

---

## About

Two columns on desktop, one below `1024px`. Left: bio at 68ch, then experience and education as
a timeline — role and company at `step-1`, dates in the margin, highlights as a tight list.
Right: skills grouped by tier, languages, certificates.

**Skills carry emphasis and level, never a percentage.** A bar at 80% claims a precision nobody
has; "Primary · Advanced · 3 projects" is a claim that can be checked.

---

## Contact

The feedback form, and it is honest about what happens: "Messages are reviewed before they
appear." Rating is optional unless the policy requires it — the form reads the policy rather
than assuming it.

---

## Share link — `/s/{token}`

The one page a recruiter is most likely to open first.

```
  A note for you
  "These two match your posting most closely."   ← intro, serif, step-1

  ┌──────────────────┬──────────────────┐
  │   HIGHLIGHTED    │   HIGHLIGHTED    │        ← only what was chosen
  └──────────────────┴──────────────────┘

  ─────────────────────────────────────────
  See everything →
```

Lens comes from the link, not the switcher. `noindex` is already sent by the API.

---

## Motion — where, and only where

Four uses. Everything else is still.

1. Section reveal on scroll: opacity plus 12px rise, 320ms, once, staggered 60ms
2. Card cover scale on hover: 1.03, 500ms
3. Lens change: 180ms cross-fade on the list, so the reorder is legible rather than a jump
4. Comparison slider: direct manipulation, no easing

All four collapse to 1ms under `prefers-reduced-motion` — the domain refuses to store a
motion-heavy spec without a safe fallback, and this is the other half of that promise.

---

## Dark mode

Not a toggle. `prefers-color-scheme` picks the dark palette if the theme defines one, and both
palettes have already cleared WCAG AA on construction. A manual switch is a stage-G addition
once there is an admin to set it.

---

## What is built, and what is not

| | |
|---|---|
| Done | tokens, typography, work card, lens (real), three-state loading, SEO, guardrails |
| Stage B | case study, all eight blocks, motion directives, section heading, prose |
| Stage C | work list, about, contact, share link, footer, 404 |
| Stage D | axe over every route, Lighthouse budgets in CI |
| Stage G | admin, composition editor, language switch |
