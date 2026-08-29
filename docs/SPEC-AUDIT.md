# Specification audit

Every chapter of the original specification, checked against the code rather than remembered.
Run after the claim "the backend is ~92% done" started sounding like an assumption.

---

## Verified present

**§1.4 — all seven named invariants.** Publish requires a cover and at least one block; a slug
change raises a history event; block order stays contiguous; palettes are refused below WCAG AA;
feedback moves Pending → Published only; share links expire; the showcase caps at four.

**§7 — five of six security headers.** CSP (split for Swagger), nosniff, Referrer-Policy,
Permissions-Policy, X-Frame-Options.

**§3.4 — the assistant's security model.** Tools run through the same handlers as the API, so
`portfolio.forbidden` stops the model in code rather than in a prompt.

**§10, §12** — SEO surface and ADRs.

**§13 — partially.** 494 checks against a specified pyramid of roughly 200, but the pyramid asked
for **nine levels and four were built**. More assertions at fewer levels is a different shape, not
an excess. Missing: OpenAPI contract snapshots, E2E, visual, performance budgets, vulnerability
scanning.

---

## Missing, and what it costs

### 1. `Strict-Transport-Security` — one line, real exposure

§7.1 listed it. Without HSTS a first visit over http can be intercepted before the redirect.
Free to add, and it belongs in the deploy stage rather than later.

### 2. `Server-Timing` — §8 asked for it

The header that makes a slow response explain itself. Without it, "the page feels slow" has to
be debugged by guessing which layer is responsible.

### 3. Preview tokens — §11 marked this **critical**

`Draft` state exists; `/preview/{token}` does not. The consequence is concrete: there is no way
to show an unpublished case study to anyone. Reviewing work before publishing means publishing
it first, which defeats the draft state entirely.

### 4. Version snapshots and rollback — §11 marked this **critical**

The spec called for a snapshot on every publish, with rollback. Nothing writes one. A bad edit
to a published case study is unrecoverable — and the audit log records *that* something changed,
not what it used to say.

This is the most serious gap in the list. It is also cheap while the schema is young: one
`ContentSnapshot` table, written by an outbox handler on `WorkItemPublished` and
`PortfolioPublished`, both of which already fire.

### 5. Distributed cache and OpenTelemetry — deliberately deferred

§6 named five cache layers; four exist. Redis matters only with more than one instance, and
there is one. OpenTelemetry likewise: Serilog with trace ids covers a single-node deployment.
Both stay on the list as decisions, not oversights.

---

## Also outstanding, already known

Localization (27 fields, lands with the admin zone) · EXIF stripping · Telegram moderation ·
account lockout · antiforgery token · load testing · mutation testing.

---

## What this audit missed

Re-checked against the source on 2026-08-29. The first pass verified what was claimed present
rather than searching for what was silently absent, so these went unrecorded:

| Item | Spec | Reality |
|---|---|---|
| `Conversation` aggregate | §1.1 names it as one of eight | Does not exist. `grep` over `src/` returns nothing |
| `LocalizedText` | §19 | Does not exist, though CLAUDE.md and BACKEND-MAP both said it did |
| schema.org / JSON-LD | §10.2 | Does not exist. This audit marked §10 verified |
| Markdown sanitization | §7.3, marked **mandatory** — "the main XSS vector" | Does not exist. `RichTextBlock` stores Markdown that nothing sanitises |
| Passkeys, TOTP | §7.2 wanted passkeys primary, TOTP fallback, password last | Password only. A weaker posture than specified, never recorded as a decision |
| `COOP` / `CORP` headers | §7.1 | Missing. This audit counted "five of six" headers; it is five of eight |

Two more corrections of fact:

- The suite total is **494**, not 493 — the Application suite holds 200 checks, not 199.
- Analyzer warnings are **not** zero. A clean build emits 66, of which 24 are in `src/`.
  The zero figure came from an incremental build that skipped up-to-date projects.

The lesson is the one this file was written to apply, turned on itself: an audit that checks
the claims finds fewer problems than an audit that checks the code. The next pass should start
from the specification's own table of contents and ask of each chapter "what file proves this",
rather than starting from what the summary says was done.

## What this changes in the plan

Two items move earlier, because both are cheap now and expensive later:

**Snapshots before content.** Writing real case studies into a system with no undo is the wrong
order. The outbox already carries the events; the handler is an afternoon.

**HSTS and Server-Timing with the deploy stage.** Two headers, ten minutes, and one of them
closes a real hole.

Preview tokens can wait for the admin zone — they only matter once there is an editor to preview
from, and until then Swagger publishes directly.
