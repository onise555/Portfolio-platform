# Interaction design

Layout is the part everyone draws. What separates a professional front end from a competent one
is everything around it: the states a component has when it is not sitting still, and what
happens between one page and the next.

---

## Every interactive element has five states

Not one. Designing only the resting state is the most common way a build looks unfinished
without anyone being able to say why.

| State | Rule |
|---|---|
| **Rest** | The default |
| **Hover** | Pointer devices only — `@media (hover: hover)`. On touch, hover styles stick after a tap and look broken |
| **Focus-visible** | 2px accent outline, 3px offset. Never removed, only styled |
| **Active** | A visible change under the finger or cursor within 100ms, or the control feels dead |
| **Disabled** | 40% opacity, `cursor: not-allowed`, `aria-disabled` — and it explains *why* nearby |

Focus and hover are not the same state and must not share styles. A keyboard user navigating
with Tab needs a stronger signal than a mouse user who already knows where the pointer is.

**Touch targets are at least 44×44px**, including the lens buttons and tag chips. Padding
counts; the visible box does not have to grow.

---

## Every page has four states

| State | What it shows |
|---|---|
| **Loading** | A skeleton shaped like the content — never a spinner |
| **Ready** | The content |
| **Empty** | "No published work yet." — a sentence, not a blank area |
| **Error** | What failed, in plain language, plus the trace id |

Empty and error are different. Empty means the request worked; error means it did not. Showing
the same thing for both is how a broken API reads as an empty portfolio.

**Skeletons, not spinners.** A spinner says "something is happening"; a skeleton says "this is
what is about to be here" and eliminates the layout shift that a spinner guarantees. And because
the public pages are server-rendered, the first paint already has content — skeletons only ever
appear during client-side navigation, which is exactly where they help.

**Minimum display time of 400ms.** A skeleton that appears and vanishes in 80ms reads as a
flicker and feels *slower* than no skeleton at all.

---

## Navigation

**View Transitions.** Angular's `withViewTransitions` uses the browser API, so a route change
cross-fades instead of blinking. The cover image carries a `view-transition-name` from the card
to the case-study page — the image the visitor clicked is the image that grows into the header.
That single continuity does more for perceived quality than any amount of scroll animation.

**Focus moves to the `<h1>` on every route change.** Without it a screen-reader user stays where
they were and hears nothing. This is the single most-skipped accessibility requirement in single
page applications.

**Scroll position is restored on back, reset on forward.**

**Links prefetch on intent** — pointer over the card, or focus. By the time the click lands the
data is usually there, and nothing was fetched for links nobody looked at.

---

## Images

Every image reserves its aspect ratio before it loads. Layout shift is the cheapest score in the
budget to protect and the most annoying to experience.

- `aspect-ratio` on the container, always
- `loading="lazy"` and `decoding="async"` below the fold; the hero cover is eager
- A flat surface-coloured placeholder rather than a blur — the blur costs a second request and
  the placeholder is visible for under 200ms
- `alt` comes from the API and is never invented in the template. The domain refuses to store an
  image without it, so an empty `alt` here means a bug upstream, not a decorative image

---

## Motion, in four places only

1. **Section reveal** — opacity plus 12px rise, 320ms, once, staggered 60ms between siblings
2. **Card cover** — scale 1.03 over 500ms on hover
3. **Lens change** — 180ms cross-fade so the reorder is legible rather than a jump
4. **Comparison slider** — direct manipulation, no easing at all

Everything else is still. Motion earns its place by explaining something — where an element came
from, that a list reordered, that a value changed. Motion that only decorates costs frame budget
and attention.

All four collapse to 1ms under `prefers-reduced-motion`. The domain refuses to store a
motion-heavy spec without a safe fallback; this is the other half of that promise.

---

## Forms

The feedback form is the only one on the public site, and it is where amateur builds show most.

- Validate on **blur**, never on keystroke — validating while someone types tells them they are
  wrong before they have finished being right
- The submit button shows a working state and stays disabled until the response lands
- Server errors map by `code`, and each one focuses the field it belongs to
- Success replaces the form rather than sitting above it, and says what happens next:
  "Thank you — this will appear once reviewed."
- `autocomplete` attributes on every field. Free, and most sites forget

---

## Cards and links

A card is one link, not a nest of them. A heading link inside a card link is invalid HTML and
unusable with a keyboard — the whole card is the target, and the heading is styled to look
clickable.

External links carry `rel="noopener"` and a small outbound mark. Internal ones do not, because
marking everything marks nothing.

---

## What is deliberately absent

No page-load spinner, no scroll-jacking, no parallax on text, no cursor followers, no
auto-playing video, no scroll-triggered counters, no toast for every action.

Each of those is a signal that motion was chosen before meaning.
