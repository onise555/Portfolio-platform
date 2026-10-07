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

## Second pass — 2026-09-01

Re-run the way the first pass said it should have been run: from the specification's own table
of contents, asking of each chapter "what file proves this". Every line below was checked by
searching the source, not by re-reading this file.

### Closed since the first pass

| Item | Spec | What closed it |
|---|---|---|
| Version snapshots **and rollback** | §11, critical | `ContentSnapshot` aggregate, written by an outbox handler; `RollbackWorkItemCommand` / `RollbackPortfolioCommand`, both exposed on `ContentSnapshotEndpoints` |
| Preview tokens | §11, critical | `PreviewWorkItemQuery` / `PreviewPortfolioQuery` behind `/s/{token}/work`. See below - the gap was worse than "missing" |
| Markdown sanitization | §7.3, mandatory | `MarkdownSafety`, enforced inside `Markdown.Create` so no call site can forget it |
| `Strict-Transport-Security` | §7.1 | Sent over TLS, withheld on loopback so a local `max-age` cannot pin a developer's whole machine |
| `COOP` / `CORP` | §7.1 | Both `same-origin`. The header count is now **eight of eight**, and each is asserted by a live request |
| `Server-Timing` | §8 | `UseFolioServerTiming`, written on `OnStarting` because headers are gone once the first byte ships |
| schema.org / JSON-LD | §10.2 | `/structured-data.json` emits one `@graph`: Person, ProfilePage, WebSite, a typed node per work item, and per-item breadcrumbs |
| Video sitemap | §10.2 | `/video-sitemap.xml`, listing only items that actually carry a film |
| Account lockout | outstanding list | Wired into `SignInHandler`, checked before the password so a locked account answers identically to a wrong one |
| TOTP | §7.2 | `User.TotpSecret` with enable/disable. Passkeys are still absent - see below |

**The preview gap was not simply absence.** `ShareLink.IncludesDrafts` and `ShareLink.ScopedTo`
existed, were persisted, and were reported in the API's own DTO - and *nothing anywhere read
them*. No command could even set them: `CreateShareLinkCommand` did not take the parameters, so
every link ever minted had `IncludesDrafts = false`. The capability was advertised in three
layers and could not happen in any of them. That is worse than a missing feature, because it
reads as a present one.

### Closed in the third pass

| Item | Spec | What closed it |
|---|---|---|
| `Conversation` aggregate | §1.1, the eighth of eight | `Conversation` with a transcript, a session lifetime, and the confirm step from §16.1. Privacy is the invariant: a visitor conversation carrying a `UserId` is refused outright, and an expired one is deleted rather than archived |
| Assistant layer | §3, §16 | `IAssistantResponder` with a grounded retrieval implementation, six use cases, and `/api/v1/assistant/conversations` |
| EXIF stripping | outstanding list | `MetadataStripper`, run before anything is written. JPEG, PNG and WebP; unhandled formats pass through untouched rather than half-rewritten |
| Antiforgery | outstanding list | Double-submit token layered under `SameSite=Strict`, checked on every cookie-authenticated write |
| Passkeys | §7.2, wanted primary | WebAuthn over `Fido2NetLib`, with the sign-counter clone check as a domain rule |
| Notification preferences | §5 | `NotificationSettings` with the exact record §5 specifies: kind, channels, quiet hours, minimum urgency |
| Telegram | §5 | `TelegramSender` behind `INotificationSender`, delivered through the outbox so a failure retries rather than vanishing |
| i18n | §19 | A Georgian version per work item, optional, with `hreflang` alternates in the sitemap |

**On passkeys, one decision worth recording.** The signature verification is a vetted library
rather than this repository's own code. Checking a WebAuthn assertion means validating a
COSE-encoded signature over authenticator data against rules about origin, relying-party hash,
user presence and flags - the kind of security-critical code where a plausible mistake is silent.
What is written here is only what is this system's own business: where the challenge lives, that
it is consumed exactly once, and that a registration challenge cannot complete a sign-in.

### Closed in the fourth pass

| Item | Spec | What closed it |
|---|---|---|
| Email, SMS and WebPush senders | §5 | All three behind `INotificationSender`, alongside Telegram |
| Suppression list | §20 | `EmailSuppression`, honoured by `EmailSender` before every send. A hard bounce is permanent, a soft one expires, a repeat soft bounce escalates, and a complaint can never be lifted |
| CV by signed link | §20 | `RequestCvHandler` mints a real `ShareLink` - expiring, revocable, and recording who opened it - instead of attaching a file |
| MX check, per-address rate limit, daily cap | §20 | `IEmailDeliverability`, a `cv-request` limiter partitioned on address or IP, and a 50-a-day ceiling under it |
| L1 + L2 cache with Redis | §6 layer 5 | `TwoLayerCache`, with per-key stampede protection |
| Redis fails → site works | §9 degradation matrix | Every L2 operation is wrapped; a failure is logged once and swallowed, and `CacheTests` injects the outage to prove it |
| Polly: retry, jitter, circuit breaker, timeout | §9 | `AddFolioResilience`, applied to the HTTP client so a new integration inherits it |
| OpenTelemetry traces and metrics | §9 | Registered only when an OTLP endpoint is configured; health checks excluded, SQL text excluded |
| Feature flags | §9 | `IFeatureFlags` over configuration. Unknown flags are off, because a mistyped name must not enable the risky path |
| Mutation testing | §21 | `stryker-config.json`, scoped to the domain, break threshold 60 |
| k6 smoke load | §21 | `k6/smoke.js` — p95 under 300ms as a gate, not a report |
| Test data builders | §21 | `Some.WorkItem()` and friends, which fail loudly rather than silently producing an invalid fixture |
| A model behind the assistant | §3 | `ModelResponder` wraps the retrieval one. Grounded: the model sees only the retrieved passages, is never called when retrieval found nothing, and falls back to the plainer answer on any failure |

### Still missing

| Item | Spec | Why it is still open |
|---|---|---|
| axe-core in Playwright, deterministic animation mode | §21 | Frontend gates; they land with the frontend |
| Fault injection with Testcontainers | §21 | Needs a container runtime this machine does not have. The degradation path that mattered most - Redis down, site up - is covered by `CacheTests`, which injects the failure directly |
| SPF, DKIM, DMARC | §20 | DNS records, not code. Documented in `DEPLOYMENT.md` as a deploy step |
| Sentry, uptime monitor | §9 | External services. OpenTelemetry carries the traces; wiring an account is configuration |
| SSR front end | §2, §23 | Deferred by the owner, deliberately and explicitly |

## The updated plans, audited separately — 2026-09-01

The passes above worked from `SPEC.md`, the original specification. The updated plans - the HTML
documents - had never been checked against the code, and the sweep that was supposed to do it
failed outright. This is that check, done by hand.

### ARCHITECTURE.html

The document ends with its own list of what it does not close, in the order it should be filled:
**the frontend plan, the admin zone, deploy, content.** Three of the four are not backend work,
and deploy is documented in `DEPLOYMENT.md`. Its own summary line is the honest one: *this plan
closes the backend in 21 layers; the other three documents have not been written.*

Two of its concrete asks were verified rather than assumed:

| Ask | Reality |
|---|---|
| Five projection tables, real FK with `ON DELETE CASCADE`, a reverse index on each | All five present, all cascading, all five reverse indexes exist |
| "A guardrail that compares JSON to the projection for every work item" | **Was missing.** `ProjectionTests` proved the interceptor on the items it built; nothing proved parity across the table. `ProjectionParityTests` now does, in both directions, and is proved to bite by deleting a projection row |
| Five pipeline behaviors: logging, validation, authorization, idempotency, transaction | Idempotency and validation were absent, logging was missing the actor, transaction was per-`SaveChanges`. All four are now closed; authorization stays in the shared access helpers, which is one definition called from many places rather than many definitions |

### SCHEMA.html

It names 26 tables. The database has 32. The difference is worth stating precisely rather than
counted as agreement:

**Four tables the schema names do not exist as tables.** `MEDIAVARIANTS`, `THREADEVIDENCE` and
`MEDIACOLLECTIONITEMS` are stored as JSON on their parent aggregate; `IDEMPOTENCYKEYS` exists as
`IdempotencyRecords` with a composite `(ActorId, Key)` key rather than the schema's `Key` alone -
deliberately, because two callers may both choose the key `1`.

The first three are not drift: ARCHITECTURE's *"JSON stays the source, an index stands beside
it"* supersedes them, and the projection tables are that index. The cost is real and visible -
`ReferenceGuard` loads every media collection, work item and portfolio into memory to count
references, and its own comment says the fix is a join table if that ever stops being tolerable.

**`PORTFOLIOS` is never defined as a table.** The schema draws six relationships from it and
never lists its columns. The table exists and is correct; the gap is in the document.

### INVENTORY.html and FIELD-REFERENCE.html

Seven facets named, seven exist. Eight block types named, eight exist.

---

## Working the build plan — 2026-09-02

`BUILD-PLAN.html` — the final work plan, 88 atomic tasks across S0–S7, each with a verification
condition — had never been audited. It is newer than SPEC and older than ARCHITECTURE, and it is
the document that says what order things happen in.

### Closed

| Task | What it was | What closed it |
|---|---|---|
| D7 | Documents' precedence rule | `OWNERSHIP.md`: code > generated > written, and which document owns which question |
| M14 | `Feedback`: consent text, published/moderated stamps | A timestamp says consent happened; the wording says what was consented to. An imported testimonial now says so in its own record |
| M15 | `ShareLink`: focus, creator, private note | Focus changes weight, never contents - hiding a discipline by omission destroys the argument the portfolio makes |
| M17 | `Technology`/`Tool`: website, icon | Facts about the technology, stored once rather than per work item |
| M18 | `User`: time zone, locale, avatar | The account's own preferences, distinct from the portfolio's profile |
| A4 | `RelatedWorkQuery` | Inverted similarity: a different discipline is rewarded, and at least one result comes from one when any exists - a constraint, not a preference |
| A11 | ETag + If-Match | 428 when the header is missing, 412 when it is stale. Two codes because the remedies differ |
| A12 | Cursor paging | Offset paging lies on a changing list; a cursor names the last row seen |
| A10 | `/api/v1` | 138 routes moved. Public reads are their own group, as ARCHITECTURE 11 asks |
| P8 | Migration rollback | Down to zero and up again on a real SQL Server: 8 migrations reverse, no table left behind |
| P9 | `ReferenceGuard` → COUNT | Was loading every work item, portfolio and collection on each delete. Now 1-4 queries |
| H7 | Query-count guardrail | `DbCommandInterceptor` per route. A budget is only a budget when it is a test |
| H11 | Vulnerability scan in CI | **Found two real ones**, one High - see below |
| H14 | Analyser ceiling in CI | A ratchet: the count may fall and may not rise |
| H15 | `dotnet format` in CI | 141 issues fixed to get there, of which 22 were correctness rather than style |

### What the new gates found immediately

**Two vulnerable dependencies, one High.** `SQLitePCLRaw.lib.e_sqlite3` 2.1.6 arrived transitively
through EF Core carrying GHSA-2m69-gcr7-jv3q; `OpenTelemetry.Exporter.OpenTelemetryProtocol` 1.9.0
carried GHSA-4625-4j76-fww9 and had been added the same day. Both are lifted.

**A culture-sensitive comparison in production.** `ContentType.StartsWith("video/")` without
`StringComparison.Ordinal`: on a Turkish locale the dotted-I rule answers differently, and an
uploaded video quietly becomes an image.

**Twelve unforwarded cancellation tokens**, all in tests written the same day - an operation that
cannot be cancelled.

**An incomplete projection.** `WorkItemDisciplines` was built from the item's own discipline list
and not from `DesignFacet.Discipline`, which points at the same taxonomy. Two things were quietly
wrong: filtering by that discipline did not find the item, and deleting it was permitted because
nothing appeared to reference it.

### Two places the plan was overtaken

`D5` says `LocalizedText` is decided now and built in v2; `D6` says passkeys are v2 and TOTP is
v1, because Fido2 is an extra dependency on .NET 8. Both were built anyway, on the owner's
instruction to leave nothing open. `D6`'s stated cost was real: Fido2 required raising the
`Microsoft.Extensions.*` family to 9.0.0.

---

### Corrections to this file's own numbers

- Analyzer warnings are **140 distinct** on a clean build (`--no-incremental`): 69 in `src/`,
  71 in `tests/`. The earlier figure of 66/24 was true of a smaller codebase. The largest group
  is CA1861 (63), which is a style preference; CA1305 and CA1310 (33 between them) are
  culture-sensitivity warnings and are the ones actually worth reading.
- The suite total is not restated here on purpose. `docs/VERIFICATION.md` owns it, is rewritten
  by every run, and `DocumentationRules` fails the build if any authored document restates it.

---

## First pass — what it found and what it missed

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

---

# Working ARCHITECTURE's registries — 2026-09-02

The build plan's queue was empty, so this pass went through `ARCHITECTURE.html`'s own registries
and checked each entry against the code rather than against the sentence next to it. Four
sections: the invariant registry, the index catalogue, the N+1 registry, and the query budgets.

## What held

**All thirteen invariants are enforced.** Reset tokens really are SHA-256, single-use and valid
for an hour; panel order really is contiguous after sorting; showcase, palette contrast, alt
text, motion fallbacks, facet uniqueness and rollback targeting all have code behind them.

Three rows name a code the system does not use — `auth.token_invalid`, `snapshot.write_failed`,
`snapshot.mismatch`. In each case the code is better than the document. The reset path
distinguishes `auth.reset_invalid`, `auth.reset_expired` and `auth.reset_not_requested`, which is
three answers where the registry imagined one; rollback targeting is `snapshot.wrong_target`; and
a failed snapshot write is not a domain error at all but a retryable outbox message, which is
what it should be.

**"The API never repeats the check" is exactly true.** Zero of eighteen endpoint files re-validate
an emptiness or size rule the domain owns. The only two such checks in the whole API project are
an `If-Match` header and an optional telemetry endpoint, neither of which is a domain rule. This
is now a guardrail, so it stays true.

**All thirteen indexes serve their stated query.** Two are declared differently from the
catalogue and both are right as built: the projection tables index the lookup column alone,
because SQL Server appends the clustered key to a nonclustered index and the pair the catalogue
asks for is what physically exists; and `ContentSnapshots` is keyed on `Revision` rather than
`CreatedAt`, which is what the listing query orders by and does not depend on a clock.

## What did not

**The output cache had never stored a single response.** The antiforgery middleware issued a
token on every safe request, and storing one makes ASP.NET stamp `Cache-Control: no-store,
no-cache` and attach two `Set-Cookie` headers. Each of those alone disqualifies a response from
the output cache, from a CDN, and from the browser's own. So the sitemap, `llms.txt`, the CV and
the structured data were all declared cached for ten minutes and none of them was ever cached
anywhere, by anyone — and neither was any other GET in the API.

Nothing was lost by narrowing it: only an authenticated write is ever validated, so a token
handed to an anonymous visitor was never going to be asked for. Tokens now go to authenticated
callers and to the sign-in path. The second call to a cached route now runs **0 queries**, which
is the one number on the budget table that proves the cache is answering rather than merely
being written to.

**Ten mutators changed public content and announced nothing.** `UpdateContact`, `UpdateSeo`,
`UpdateFeedbackPolicy`, `ReplaceSections`, `SetShowcase`, `ReplaceExperience`,
`ReplaceEducation`, `ReplaceCertificates`, `ReplaceLanguages` and `ReplaceSkillEmphases` raised
no event, so nothing evicted anything. The public CV is built from exactly the lists four of
those write. Editing a job title left the published CV showing the previous one until the entry
expired. They now raise `PortfolioContentChanged`, carrying which area changed.

This also fixes rollback, where the comment had been right and the code had not: restoring a
snapshot puts content back through the domain's own mutators, and nine of those ten were putting
it back silently.

**Withdrawal announced nothing either.** `Portfolio.Unpublish`, `WorkItem.Unpublish` and
`WorkItem.Archive` changed state and raised no event. Publishing may reach a cache late without
harm; taking something down may not. Three events, three subscribers.

**Search cost three queries against a budget of two.** The index re-loaded the portfolio row to
read one string for the result URL — a string the calling handler already had, and could not hand
over, because the other caller (the assistant) has only an id. Joined instead: two queries, and
one when there are no results.

**A write cost five against a budget of three.** One was removable — the projection interceptor
read `MediaReferences` on every portfolio write, including writes that cannot touch media. The
remaining four are load, audit, outbox, update, and the document's three is the number that is
wrong: it predates the decisions that every write is audited in its transaction and that every
content change raises an event. The budget is now four, and the four are named in the assertion.

## Two new guardrails, both proved by breaking them

**Every event is heard.** Fifteen domain events, twelve with subscribers, three declared unheard
with a stated reason. Removing one registration fails the run and names the event. This is the
check that would have caught six of eleven events sitting unsubscribed — including three rows of
SPEC 6.1's own cache table — and it is written where it is because nothing throws when an event
has no handler. The dispatcher finds nothing and moves on, and the feature simply does not
happen.

It would not have caught the worse half, which is a method that raises nothing at all. That is
the same blind spot; this is the half a test can see.

**The API translates, it does not re-check.** Eighteen endpoint files, zero re-validations.

## The count

1816 → **1841 checks**. Two documented totals moved with the three new events, and the
documentation guardrail caught both before a human did.

## The security registry and the pyramid — same day

Six of the twelve security rows were marked missing when the document was written and are not
missing now: **HSTS**, **COOP/CORP**, **Markdown sanitization**, **EXIF stripping** (wired into
the storage path, not merely present), **account lockout**, and passkeys where the row asked for
TOTP — which is what the specification wanted in the first place, the row's own note saying a
password alone is a downgrade.

Two remain out of scope by choice: Turnstile is v2, and TOTP is redundant next to passkeys.

**One was genuinely missing, and is now built.** *GDPR export / delete — for the feedback author.*
A testimonial holds someone else's name, email address and description of themselves,
indefinitely, and `Withdraw` deliberately keeps all three. That is right for withdrawal and is not
erasure. There was no way to answer a subject access request and no way to honour an erasure one.

Both are owner-operated, and that is a decision rather than a shortcut: feedback is left
anonymously, so there is no account to authenticate against, and a self-service portal would
itself be a way to read strangers' addresses out of the database. The request arrives as an email
and the owner answers it. Erasure deletes rather than anonymises, because a testimonial body
frequently names its own author — *"we hired him at Acme and he shipped in six weeks"* identifies
the writer to everyone who was there, and an erasure that leaves that behind is not one.

Proved by breaking it twice: disabling the removal fails the follow-up export, and widening the
predicate to match every author fails five checks including *"nobody else's record was touched"*.

### Observability: three of four metrics did not exist

ARCHITECTURE 09 names four numbers "that will actually be read". The exporter was wired and the
built-in instrumentation covered one of them — 4xx/5xx by status code, which ASP.NET Core already
emits and which is not worth counting a second time by hand.

The other three had nothing behind them. Now: **command duration** tagged by use case and outcome,
recorded from the logging decorator that was already timing every command and only writing it to
a log; **outbox lag in seconds**, taken from the batch the dispatcher has already fetched, and as
age rather than depth because a queue of two thousand that drains is healthy and a queue of one
that is stuck is not; and **cache lookups** tagged hit/miss and by layer, as two counters rather
than a pre-divided ratio, since a ratio cannot be re-aggregated across instances afterwards.

Tested by subscribing a real `MeterListener` and reading what arrived, not by checking that the
instruments exist. The failure mode here is never a missing histogram — it is a recording that
does not happen on the path that matters, or a meter that is never registered with the exporter.
Both are one line, and both look exactly like working.

### The pyramid: OpenAPI snapshot

The one level on ARCHITECTURE 15's list that catches something nothing else here can. Renaming a
route, dropping a response code, making a required parameter optional: all valid, all compile, all
pass every test, all break callers.

183 operations, snapshotted as method, path and response codes — deliberately not summaries or
schema bodies. A snapshot that churns on every reworded sentence gets re-approved without being
read, which turns a real diff into a keystroke. Removals are reported separately from additions,
because adding an operation cannot break anyone.

It has a guard of its own. The first local run writes the baseline rather than failing, which is
what makes it adoptable — and on CI that same behaviour would be precisely the failure it exists
to prevent: a checkout without the committed snapshot would write it, skip, and report success
forever. `CI` set means a missing baseline fails.

**`docs/api-surface.txt` has to be committed for any of this to hold.**

### Still open, and honestly so

Fault-injection tests for the degradation matrix, the weekly backup-and-restore drill, and k6 load
smoke. Mutation testing stays blocked by the hand-rolled runner. None of these is pretending to
exist.

1841 → **1867 checks.**

## Section 20's algorithm, and section 05's boundary — same day

**The interceptor order differs from the document and it does not matter.** ARCHITECTURE 20.2
prescribes concurrency stamp → audit → projection → outbox. The registration is concurrency stamp
→ outbox → projection → timestamp → audit. Nothing breaks, and the reason is worth stating: each
interceptor filters the change tracker by type rather than relying on its position, so the audit
pass ignores the outbox rows and projection rows added before it. Order-independence is a better
property than a correct order, and it is the one that is actually there.

**Step (f) in the document would be a bug.** It asks for `ClearDomainEvents` in
`SavedChangesAsync`, "only on success", because clearing earlier loses events on a retry. The code
clears during `SavingChanges` — and that is right, because by then the events have already become
tracked `OutboxMessage` entities, which survive a failed save and are inserted on the retry. Moving
the clear as prescribed would re-collect the same events on that retry and write a *second* set of
rows, with new message ids the inbox cannot dedupe. The durable thing is the tracked row, not the
event list.

**"No foreign key crosses an aggregate boundary" is exactly true.** `HasOne`, `WithMany` and
`HasForeignKey` appear five times in the whole model, all from a projection table to `WorkItems`,
all `ON DELETE CASCADE` in both providers' migrations. Zero between aggregates. This is now a
guardrail: a single `HasOne` written for convenience makes two aggregates one transactional
boundary, and nothing about that surfaces until an unrelated delete starts cascading.

### The audit log had never been exercised by anything

The security registry marks it present and correct. It is registered in DI — and the persistence
harness did not register it, so every write in the entire suite ran without it and the audit table
was empty. `AuditContentTests` found zero rows.

The harness had the right reasoning written down two lines away: the query counter is registered
there "or a budget test against this harness would count nothing and pass for the wrong reason".
The same sentence applies word for word to the audit interceptor, and it had not been followed
through.

With it registered, the log works — and it was writing `ConcurrencyStamp, Seo` on every
modification. The stamp changes on every write by construction, so it is on every row forever and
says nothing about what the write was for. Now filtered by metadata (`IsConcurrencyToken`) rather
than by name, so it stays right if the property is renamed.

The registry's own claim — *"records what changed, not the values, which is right"* — is now
asserted by looking for the written text anywhere in the row. Proved by making the interceptor
record values: two checks fail and the failure message displays the leaked string.

1867 → **1878 checks.**

## The traced visit and the boundary — sections 19 and 21

**The TPH → facet replacement map is complete, all seven rows.** `work/software`, `work/media`,
`work/design`, the six `Create*ProjectRequest` records, `?filter=Software|Media|Design|All` and
`WorkItemKind` appear zero times in the source. `PUT /work/{id}/facets` and
`PUT|DELETE /work/{id}/facets/{kind}` exist; the list filters are `?facets=&disciplines=&tags=`;
`WorkItemDto` carries `Facets` instead of twelve kind-specific nullables; `WorkItemSummaryDto` has
`Facets` and `DisciplineIds` instead of `Kind`; `SectionDto.Filter` is a `WorkFilterDto`, not a
string. The map's own warning — *"without this table S1 would silently delete an existing
feature"* — did not come true.

**Section 19's status table is stale in the good direction.** It says the model does not yet exist
for T3, T6, T7, T8 and T10, and that `/architecture` is planned. `GameFacet.PlayableUrl` and
`GameFacet.Systems` exist, `RelatedWork` exists, `/api/v1/public/architecture` is served. The one
step still short is T10: threads exist and are public, but only as a list — a thread has no slug,
so a page about one throughline cannot be linked to by a stable, readable URL. That is a real
limitation for a portfolio whose point is sending someone a link, and it is a domain change with a
migration, so it is named here rather than done quietly.

**T11's v1 row was a false alarm on my part.** The document names `ShareLink.LastOpenedAt`; the
property is `LastViewedAt`. Searching for the documented name found nothing and reading the
aggregate found it immediately — the same lesson this file keeps re-learning, in miniature.

### T12 claimed a privacy property the code did not have

The section lists what deliberately does not happen on a visit, and one line is *"no IP is stored;
country comes from a header, aggregated."*

The Serilog request enricher set `ClientIp` on **every request**. A request log is storage: it is
written to a file, usually shipped onward, and kept for as long as whoever runs the aggregator
decided. In this system's shape that is not a general privacy slip — `/s/{token}` is a link sent to
one named person, so a log line pairing that token with an address is exactly the deanonymisation
the same section says does not occur.

The principle was already being kept in two other places by the same author: the audit log records
property names and never values, and the EF instrumentation sets `SetDbStatementForText = false`
so a form's contents stay out of a trace, with a comment saying an observability tool is not a
place for personal data. This was the third instance and it was inverted.

Removed. Rate limiting still partitions on the address — in memory, for a window, written nowhere
— and that is now the only sanctioned reader, enforced by file: any second one has to argue for
itself in a diff somebody reviews.

1878 → **1879 checks.**

## T10 closed: a throughline has an address

The gap named a section earlier. A thread is the one thing in this system most worth sending to
somebody on its own — "look at how the pipeline argument holds across three disciplines" is a
link, not a scroll position — and it could only be fetched inside the list of every thread the
portfolio has, or by a guid nobody puts in a message.

`Slug` on the aggregate, unique per portfolio, kept separate from `Title` for the reason work
items and pages keep theirs: renaming a heading must not break links already sent. `ChangeSlug`
is a distinct act from `Rename`, and both are asserted. No redirect history, deliberately —
threads are `noindex` and shared by hand, so the redirect machinery would answer a question
nobody asks.

`GET /api/v1/public/portfolios/{portfolioSlug}/threads/{threadSlug}` serves it, cached like every
other public read, answering not-found for a draft portfolio the same as its neighbours.

**The migration would have failed on real data, and the scaffolder wrote it that way.** EF
generated `AddColumn` with `nullable: false, defaultValue: ""` immediately followed by a unique
index on `(PortfolioId, Slug)` — so any portfolio holding two threads gives two empty strings under
a unique constraint. A backfill deriving the slug from the row's own id now sits between them, in
both providers. No database has applied it yet, which is exactly why it was worth reading before
running: this is the same class of defect the README records finding in the SQL Server migrations,
where unexecuted SQL had never met a database.

**Every guardrail fired on this change, which is the point of them.** Documentation counts (three
of them), and the OpenAPI snapshot on its first real diff — naming the new operation and refusing
to pass until the surface was re-approved in the same commit.

1879 → **1887 checks.**

## Section 13: the distinguishing layer

Four of the five ideas are built. `/api/v1/public/architecture` serves the dependency graph read
from the running assemblies; `llms.txt` and the JSON-LD both exist; the audience lens returns the
CV in three depths and `ShareLink` carries a default.

`ProvenanceFacet` matches its specification field for field — order, kind, model, model version,
prompt, negative prompt, seed, references, output, iterations, notes, the eight `StepKind` values,
and `IsPublic`.

### And `IsPublic` hid nothing

The flag was stored on the aggregate, round-tripped through the JSON snapshot, carried in the
DTO — and no read path ever consulted it. `GetPublishedWorkItemHandler`, the anonymous read of a
public case study, shipped the prompt, the negative prompt and the seed of **every** step to
anybody who asked for the page.

The facet's own documentation promises the opposite in two places, and is precise about where the
hiding belongs: *"No redaction happens in this type, and none should be added to it… the
projection that builds a public view decides what a particular reader is shown."* The domain half
of that instruction was followed exactly. The projection half was never written.

This is the third instance of one pattern in this codebase — a capability declared across three
layers and implemented in none. `ShareLink.IncludesDrafts` was the first, `Unpublish`'s silence
the second.

The fix follows the documentation rather than replacing it. `FacetMapper.FromDomain` and
`WorkItemProjection.ToDto` now default to the **visitor's** view, and the owner opts in with
`ToOwnerDto`. That direction is deliberate: a read path that forgets to say who is asking
under-discloses, which is recoverable, instead of leaking, which is not. The share-link preview
gets the visitor projection too — being trusted with a draft is not being trusted with a withheld
prompt.

`Iterations` and `Model` survive on a withheld step, which is the whole point of the feature: the
reader sees "fourteen attempts on Midjourney, prompt withheld" rather than a blank. **`Notes` is
withheld as well, one field more than the architecture's sentence lists** — a note attached to a
step whose prompt is being withheld is a note about that prompt, and an author who wants it public
can put it in the facet's `Summary`, where nothing is hidden. That is a deliberate extension and
is recorded here as one.

Proved by breaking it in both directions: disabling the redaction fails two checks, and pointing
the public handler at the owner projection fails the same two. Either half alone would have been a
leak, so both are tested.

1887 → **1895 checks.**

## How much of this is actually exercised

The audit log turned out to be registered, documented as present and correct, and run by nothing.
That made the check count itself worth questioning: 1900 assertions says how much was asserted,
not how much was reached. This pass went looking for the rest.

**The same gap was still open in the other provider.** Fixing the SQLite harness left
`SqlServerHarness` without the audit interceptor, because I was looking at one file. A list kept
in step by hand across three places drifts, and the drift is invisible — the tests keep passing,
on a system that is not the one that ships. Both harnesses are aligned, and a guardrail now
compares their interceptor chains against the composition root's. Removing the interceptor from
one harness fails the run and names it.

**Eleven of thirteen outbox handlers were named in no test** — but that number overstates it.
All eleven are cache evictions inheriting one base class and declaring one line each, so it is one
untested behaviour, not eleven, and the wiring half is already covered by the every-event-is-heard
rule.

That one behaviour mattered more than the count suggested. `PublishedContentCacheEviction` had
never run under an assertion, **and its risk changed today**: until the antiforgery fix, the
output cache had never stored an entry, so every eviction was clearing nothing. It is now
load-bearing. Tested end to end — warm the cache, invoke the real handler, confirm the route
rebuilds from the database, and confirm it caches again afterwards, because an eviction that
permanently disabled caching would pass the first assertion for the wrong reason.

### The number worth writing down

The suite drives **34 of 186 endpoints end to end — 18%.**

That is not the same as 82% untested, and saying so would be its own kind of dishonesty.
Authorization is checked across the entire table statically; the use cases behind those endpoints
are covered by the application suite. What the other 152 lack is the pipeline around them:
routing, binding, serialization casing, problem-details mapping, `If-Match`, idempotency, output
caching.

That distinction is not academic. The antiforgery-versus-cache defect, the `ClientIp` enricher and
the camelCase mismatch found earlier all lived in exactly that layer and could not have been found
by a handler test.

A shallow sweep now calls every parameterless read and asserts none of them fails — sixteen
routes, and it proves one thing only. There is deliberately no coverage threshold: a percentage
target invites the cheapest possible request per route, which moves the number and proves nothing.
The figure is reported on every run so it stays visible and stays honest.

1895 → **1907 checks.**

## Driving the riskiest of the untouched endpoints

Rather than pick by intuition, the recorder was asked which endpoint names it had never seen. Two
families stood out and both were taken end to end.

**Share links, seven endpoints.** Chosen first because this family has form:
`ShareLink.IncludesDrafts` was declared on the aggregate, carried in the DTO, documented in the
spec, and settable by no command at all — the first of three "advertised in three layers,
implemented in none" defects this codebase has produced. The whole lifecycle now runs over HTTP:
create, list, read, open as the recipient, count the view, edit, revoke, confirm the token answers
**410 rather than 404** — the holder is owed the difference between withdrawn and never-existed —
then delete and confirm it is gone. Fourteen checks.

**Media, eleven endpoints.** Chosen because it is where bytes, content-type sniffing and EXIF
stripping meet, and because the culture-sensitive `StartsWith("video/")` found earlier today lived
in this path. A PNG is built byte by byte carrying a `tEXt` chunk, uploaded through a real
multipart form, and then: filed as an image from its own bytes rather than its filename, served
back through the separate file endpoint, **stripped of the camera metadata**, still a decodable
PNG afterwards — a stripper that destroyed the file would pass the absence check on its own —
served `immutable`, 404 on an unknown key, and refused with `media.alt_required` when the alt text
is missing. Thirteen checks.

**Neither family produced a defect.** That is worth writing down as plainly as a defect would be:
twenty-seven assertions across two families that no test had ever driven, and everything held. It
is mild evidence about the remaining hundred and forty-four, and it is the first time in this
session that looking somewhere new has come back empty.

Coverage 18% → **22%** (42 of 186). 1907 → **1933 checks.**

## Publishing and rolling back, over the wire

The third family, and the one that touches data rather than reading it.

**The publish path had never been made in sequence by anything.** Publishing satisfies three
invariants at once — a cover, a block, a facet — and each is set by its own endpoint. Now driven
in order: create, refuse the empty publish with `work.cover_required` (the first invariant that
is not met, named rather than generic), set the cover using the image uploaded a moment earlier
in the same run, append a block, set a facet, publish.

**Revisions.** The snapshot writer is an outbox handler and the dispatcher is deliberately off in
this harness, so the real writer is invoked directly — what the dispatcher would have done, without
racing the assertions. Then: one revision exists and carries a payload, it can be labelled, the
published item is edited, rolled back, and the title it was published with is the title that comes
back.

**The check worth having.** A revision belongs to one item, and `snapshot.wrong_target` is what
says so. Nothing had ever exercised it over HTTP. Disabling the check makes the cross-item restore
answer **204** — the write succeeds, and one item's content silently becomes another's. That is
the failure this family exists to prevent, and it now fails a test instead.

Coverage 22% → **26%** (50 of 186). 1933 → **1948 checks.**

## The site around the work — and a 500 that should never have been one

Site settings, pages and redirects: fifteen endpoints, none previously called over the wire. The
chain-flattening a slug redirect performs is already proved at the persistence level and is not
repeated. What was untested is everything in front of it, and it holds: settings round-trip, a page
is invisible until published and stops being public the moment it is unpublished, redirects resolve
for a visitor and can be listed and deleted by their owner.

**The defect was found by getting a parameter name wrong**, which is exactly how a caller finds it.
The resolve endpoint takes `from`; asking with `path` produced a **500**.

`GlobalExceptionHandler` turned every exception into a 500, and its own summary explains why that
looked right — *"anything that lands here is a genuine fault"*. That assumption does not hold for
`BadHttpRequestException`, which the framework throws **before any handler runs** for a request it
cannot read: a missing required query parameter, an unparseable route value, a body that is not
JSON, a malformed form, a payload over the size limit.

Three things were wrong with answering those 500:

- **A 500 invites a retry**, and retrying a malformed request produces the same malformed request.
- **It contradicts the API's own contract**, where everything the caller got wrong is a 4xx with a
  stable code — the one thing every other refusal in this system does.
- **It files a non-error in the error log**, which is how a real 500 goes unnoticed.

Now the status comes from the exception itself, so an oversized body still answers 413 rather than
being flattened to 400; the code is `request.malformed`; the detail is the framework's own message,
which names the parameter the caller could not have guessed; and it logs at Warning, because a
refused malformed request is the system working.

This is the first defect found by the coverage push, and it is precisely the class the push was
for: no handler test could have produced it, because the request never reaches a handler.

Coverage 26% → **32%** (61 of 186). 1948 → **1965 checks.**

## Shared vocabulary, and the second 500

The taxonomy is the only data several portfolios would share and the only data whose deletion can
silently break something pointing at it. There is no foreign key in the database — that is
ARCHITECTURE 05's stated decision — so `ReferenceGuard` in application code is the whole of the
protection.

**It holds, and now it is proved through the wire.** A tag nothing references deletes; the same
tag once a case study points at it is refused **409 `tag.in_use`**; the row is still there
afterwards, so the refusal was not a partial delete; remove the reference and the same delete
succeeds. Asserting the unreferenced delete first is what makes the refusal mean anything — without
it a delete that always failed would pass the same check.

**The defect: creating a technology at a slug already in use answered 500.**

`UNIQUE constraint failed: Technologies.Slug`, escaping as a `DbUpdateException`. Disciplines and
tags have always checked first and answered 409. Technologies and tools did not — **and could not:
`ITechnologyRepository` and `IToolRepository` had `NameExists` and no `SlugExists`, so the handler
had no way to ask.** The port shape was the bug; the missing check was its symptom.

Both ports, both repositories, both fakes, and four handlers — create and rename on each — now do
what disciplines and tags always did. The rename checks exclude the row's own current slug, or
saving a tool without moving it would collide with itself.

This is the second defect in two sessions of this push, and both are the same shape: **a request
that fails for a reason the caller could act on, reported as though the server had broken.** One
was the framework refusing to read a request; this one was the database refusing to store it.
Neither could be found by a handler test, and both were found by asking an endpoint a question
nobody had asked it.

Coverage 32% → **36%** (67 of 186). 1965 → **1977 checks.**

## Losing an account, and a weak assertion caught in the act

The reset flow cannot be completed over HTTP by design — the token leaves in an event and mail is
outside v1 — so what is asserted is the property a reset endpoint gets wrong more often than the
happy path. **Three requests, three identical answers:** a real address, an unknown one and a
malformed one all get 204. An endpoint that answered differently for an address it knows would let
anyone test a list of emails against it and learn which have accounts here. A made-up token is
refused `auth.reset_invalid`, one code for every way it can be wrong, so that answer leaks nothing
either.

Suspension: a second account is created, signs in, is suspended, and is refused. Then reactivated,
and signs in again. Worth noting what the refusal says — `auth.invalid_credentials`, not
`user.not_active`. The API declines to distinguish a suspended account from a wrong password,
which is the right call and was not obvious until the assertion had to name a code.

### The assertion that passed for the wrong reason

The first version of the suspension check read `!IsSuccessStatusCode`, and it passed — on a **429**
from the credential limiter, which the suite had exhausted several sign-ins earlier. It would have
passed just as happily if suspension did nothing at all.

Two changes came out of that, and the second is the one worth having.

**The assertion now names its status and its code.** A refusal has to be refused for the reason
under test.

**Rate limits read from configuration**, defaulting to exactly the values that were compiled in
before. The operational argument stands on its own — the right limit is discovered from real
traffic, and one that can only be changed by shipping code stays wrong until somebody has time.
But the honest reason is the test: a fixed five-per-five-minutes made "a suspended account cannot
sign in" impossible to state truthfully, and **a limit the tests cannot raise does not make the
system safer, it makes one of its guarantees untestable.** A configured value at or below zero is
ignored rather than obeyed, because a typo that silently switched a limiter off is worse than one
set too high.

The harness raises the credential limit and nothing else. The limiter is then proved at its
production value in its own section, against the CV policy — three an hour, touched by no other
test — where a flood answers `400, 400, 400, 429, 429`. It counts refused requests too, which it
must: otherwise the limit is avoided by sending rubbish.

Nothing had tested the rate limiter before this.

Coverage 36% → **39%** (73 of 186). 1977 → **1991 checks.**

## Four more families, and two of my own mistakes

**Feedback**, the one workflow a member of the public starts, and the only place where somebody who
is not the owner puts their name on somebody else's site. Driven end to end: submitted, not public
before approval, waiting in the owner's queue, a reply refused before there is anywhere for it to
appear, approved, replied to, withdrawn — with the record surviving, because withdrawal is not
erasure — an imported testimonial, and the subject-access and erasure paths over the wire.

**Themes**, where the one domain rule that protects a *reader* rather than the data lives: a
palette below WCAG AA is refused, `palette.text_contrast`, and now reached through a request rather
than only in the domain.

**Presets, threads and the assistant.** The throughline rule holds through HTTP — evidence from one
practice is `thread.single_discipline` — and an anonymous visitor's conversation cannot be reached
with a different session key, which answers 404 rather than 403, so it does not confirm the
conversation exists.

### Two expectations of mine were wrong, and the code was right both times

**Replying to unapproved feedback answers 409, not 400.** The mapping says why in its own comment:
*"the request is well formed, the resource simply is not in a state that allows it. 409 tells a
client to re-read, not to re-edit."*

**Deleting a theme that is applied succeeds, and that is deliberate.** I went looking for a missing
`ReferenceGuard` entry and found the delete handler had already thought it through —
*"Detach it first, otherwise the portfolio would point at a theme that no longer exists."* A theme
belongs to one portfolio, unlike a tag, which is shared vocabulary; deleting your own theme and
falling back to the default is right. The assertion now checks the consequence rather than the
status, because a status alone cannot tell a considered detach from a dangling reference.

I also caught myself writing two assertions that accepted failure — `Created or BadRequest` on a
preset, and `Conflict or NoContent` on a theme. Both are now specific. An assertion that accepts
either answer is not an assertion.

Coverage 44% → **52%** (98 of 186). 2006 → **2030 checks.**

## The third defect: cursor pagination had never run

`GET /api/v1/public/portfolios/{slug}/work/cursor` answered **500 on every call it had ever
received**, which was none.

```
The LINQ expression '.OrderByDescending(w => w.PublishedAt)
                     .ThenByDescending(w => w.Id.Value)' could not be translated
```

Two untranslatable pieces, and they are the same mistake twice: reaching **inside** a
value-converted property. EF maps `w.Id` to its column and knows nothing about `.Value`; and
`Guid` has no comparison operator in C#, so the boundary filter had to call `CompareTo`, which EF
cannot translate either.

The type's own documentation states the requirement correctly — *"the key is `(PublishedAt, Id)`.
The timestamp alone is not unique… and a non-unique cursor drops every row after the first of a
tie."* The requirement was right. The chosen key could not be expressed in SQL.

**The key is now `(PublishedAt, Slug)`.** A slug is unique per portfolio by database index, orders
naturally as text on both providers, and satisfies the same requirement. `Slug` gained ordering
operators — ordinal, deliberately, because the database orders the stored text and the boundary
and the sort have to agree; a culture-aware comparison on one side would put the page break
somewhere the sort does not.

Three approaches were tried and measured rather than reasoned about: `.Value` inside the
comparison (no), `EF.Property<string>` on the converted property (no), the operator on the value
object itself (yes, zero translation errors).

**And the test now proves paging rather than a status code.** A second case study is published so
there is something to page across; two pages of one row each are walked; they hold different rows;
together they cover everything published; and a cursor this system did not write starts from the
beginning instead of failing, which the type promised and nothing had asked. Asserting `200` — as
the first version did — would have passed on a single page that silently dropped the rest.

### And the ten silent mutators, driven through the API

Eight owner content writes — profile, contact, work history, education, certificates, languages,
feedback policy, showcase — over HTTP, followed by a count of `PortfolioContentChanged` rows in the
outbox. **Every write announced itself.** Before today they raised nothing at all, and no cache was
ever told anything had changed.

Coverage 52% → **62%** (116 of 186). 2030 → **2048 checks.**

## The fourth defect: a renamed case study answered 404

Renaming a work item wrote a redirect row that **nothing ever read**.

The whole chain existed. The domain raises `WorkItemSlugChanged`; `WorkItemSlugChangedHandler`
writes the row and flattens any chain into one hop; `ISlugRedirectStore.ResolveWorkItem` reads it.
And `ResolveWorkItem` was called from nowhere in the entire codebase.

The same rename on a **portfolio** has always answered 301, because `GetPublicPortfolio` does ask.
Its own comment says why, and the sentence applies to a case study with more force, not less:

> *A renamed portfolio answers 301, not 404: the link in someone's inbox still works and search
> engines carry the ranking across instead of dropping the page.*

A portfolio slug changes rarely. A case study is the thing people actually send.

`GetPublishedWorkItem` now consults the redirect history for a slug that resolves to nothing —
only when genuinely absent, since a draft was never reachable under it — and the endpoint answers
301 with a `Location`, mirroring the portfolio route exactly.

**Fourth instance of the same pattern**, after `ShareLink.IncludesDrafts`, `Unpublish`'s silence
and `GenerationStep.IsPublic`: every layer built, and the one call that joins them never written.

### Three of my own mistakes on the way to it

The first 404 was my harness — the dispatcher is off, so the handler had not run. Standing in for
it also meant standing in for its `SaveChanges`, which the handlers deliberately do not call. And
once the redirect worked, the assertion read **200**, because the default client follows redirects
and was reading the page it had been sent to rather than the 301 that was the thing under test.

Each of those would have been a false report. The rule that caught all three was the same one:
when something fails, find out why before calling it a defect.

Coverage 69% → **74%** (139 of 186). 2049 → **2056 checks.**

## The fifth and sixth defects: deleting a portfolio

Both found by the same request, and the first one hid the second.

### It answered 500 whenever the portfolio had ever been shared

`DbUpdateConcurrencyException` — *"expected to affect 1 row, actually affected 0"* — on
`ShareLink/Deleted`.

The cause is a two-part interaction that neither part looks wrong on its own. The concurrency
stamp is a **shadow property**, added centrally to every aggregate root in `OnModelCreating`. A
row loaded with `AsNoTracking()` does not carry shadow values, because there is no change-tracker
entry to hold them. So removing such a row issues `DELETE … WHERE Id = @id AND ConcurrencyStamp =
@stamp` with an empty stamp, matches nothing, and EF reports a conflict.

Every listing in the repositories is untracked, which is right for a read and wrong when the
caller deletes what it gets back. `FeedbackRepository.ListAll` already knew this — it tracks, and
the port documents it as *"unpaged, for cascade deletes only."* The same treatment was missing for
work items, share links and themes.

**The delete that must not fail is exactly this one**: it is a hard delete because a portfolio is
personal data and "delete" has to mean gone.

### And it took four of the eleven things a portfolio owns

With the 500 fixed, the rows could be counted, and **site settings and the redirect history
outlived the portfolio** — reachable by nothing, deletable by no one, still holding what the owner
asked to have removed. Pages, spec presets, threads, notification settings and conversations were
missing from the cascade too; they were empty in this run only because the test had deleted them
by hand.

Eleven aggregates carry a `PortfolioId`. The handler named four.

The cascade now lives in one class behind one port, rather than as four repositories on a
constructor — because the failure here is never a bad line of code, it is **a table nobody
remembered**, and that recurs every time an aggregate is added. It loads and removes through the
change tracker rather than deleting in bulk, deliberately: audit entries, outbox rows and the
media-reference projection all come from `SaveChanges`, and a set-based delete would skip them and
leave the projection describing rows that no longer exist.

**And the completeness is now enforced against the domain, not against itself.** A guardrail walks
the domain for aggregates declaring a `PortfolioId` and fails if one is not named in the cascade —
so a twelfth fails the run on the day it is written, not on the day somebody asks to be forgotten.

Proved by removing one line: the guardrail names `SiteSettings`, and the end-to-end delete finds
the orphaned row. Two independent checks, one from the model and one from the database.

Coverage 74% → **80%** (149 of 186). 2056 → **2067 checks.**

## The seventh defect: a block nobody could name

`DELETE /api/v1/work/{workItemId}/blocks/{blockId}` takes an id **the API never handed out**.
`ContentBlock` carries a `BlockId`; `BlockDto` did not. A client could read a case study's blocks
and never learn which was which, so the endpoint could not be called by anyone.

Finding it took writing a test that tried to call it — the delete answered `validation.empty_id`,
because the only id available to send was the default one.

### And the half that was worse

`ToDomain` never passed an id either, so a whole-list `PUT /blocks` **re-minted every block with a
fresh identity**. Nothing looked wrong: the same content came back, in the same order, and the
page rendered identically.

`ThreadEvidence.Anchor` is a `BlockId`, and its own documentation says why it exists — *"points at
the exact block inside the case study, so a reader who followed the claim lands on the proof."*
Every whole-list edit silently broke every anchor into that item.

**The domain had anticipated this exactly.** All eight block factories take `BlockId? id = null`
as their last parameter, for precisely this purpose. Nothing passed it.

`BlockDto` now carries `Guid? Id`, appended last so no positional construction moves, optional
because a caller appending a block has no id to offer. All eight kinds emit it and all eight
preserve it.

Proved by disabling the pass-through: the identity assertion fails, and — more vividly — removing
a block answers `work.block_not_found` **for a block read one line earlier**, which is what an
anchor experiences.

Coverage 87% → **93%** (173 of 186). 2075 → **2080 checks.**

## The coverage push, finished

**183 of 186 endpoints are now driven end to end.** The three that are not need a real
authenticator: WebAuthn completion is a signed attestation from hardware or a platform keystore,
and a stub that accepted an unsigned one would be worse than no test — it would assert that the
check the endpoint exists to perform can be skipped.

**It is a rule now rather than a number.** The recorder began as an honesty measure — the suite was
executing 30 of 186, and two thousand assertions said how much was asserted rather than how much
was reached. It now fails the run when an endpoint nobody calls appears, so a new one is caught on
the day it is written. The three exemptions carry reasons, and an exemption that outlives its
endpoint, or that names one the suite has started driving, fails too.

Proved by adding a route nothing calls: the rule names it. A parameterless one is caught by the
shallow sweep instead, which is the sweep working.

### What the push cost and what it found

Seven defects, and **not one of them could have been found by a handler test**:

| Defect | Where it lived |
|---|---|
| Every malformed request answered 500 | the framework, before any handler |
| A duplicate slug answered 500 | the database, after the handler |
| Cursor pagination never ran at all | the query, untranslatable to SQL |
| A renamed case study answered 404 | a call that was never written |
| Deleting a shared portfolio answered 500 | tracking, and a shadow property |
| Seven of eleven tables outlived their portfolio | a list nobody had checked |
| A block the API would not name | a DTO missing one field |

Four of the seven are the same shape this codebase keeps producing: **every layer built, and the
one call that joins them never written.** `ShareLink.IncludesDrafts`, `Unpublish`'s silence,
`GenerationStep.IsPublic`, `ResolveWorkItem`. The guardrails added along the way — every event is
heard, the cascade is complete, the harness runs what ships, every endpoint is driven — all target
that one shape from different directions.

Coverage 16% → **98%**. 1816 → **2085 checks**.

## The build plan, audited task by task — 2026-09-02

All 88 tasks checked against the tree rather than against memory. **83 had evidence, four of the
nine flagged were my own probe being wrong** (`OWNERSHIP.md` exists, `AwardEntry` is a record not a
class, and both CI gates were there under different words), and two are the frontend the owner put
out of scope.

**Three were genuinely open, and all three are now built.**

### L3 — publishing on a schedule

`ScheduledPublishAt` on the work item, plus a background service that publishes what is due.

The design decision worth recording: **the scheduler publishes through `WorkItem.Publish` like any
other caller.** A scheduled item still needs a cover, a block and a facet, and if it does not have
them the publish is refused at the moment it comes due — the schedule is then cleared rather than
retried, because the reasons a publish is refused are not the kind that fix themselves and a
minute's retry loop would log the same refusal forever. A private path that skipped the invariants
would put incomplete work on the public web at the one moment nobody is watching.

Publishing clears the schedule, and it is cleared in `Publish` rather than in the scheduler, so
publishing by hand disarms it too: two routes into one state, and only one of them would have
remembered.

### U6 — IndexNow

An outbox handler on `WorkItemPublished`, behind a port, off unless a key is configured. A sitemap
says what exists; this says what just changed, which for a portfolio is the difference between a
case study being findable the day it goes up and a fortnight later.

Every failure is swallowed and logged at Information, not Warning: the publish already happened
and is already correct, and a search engine being slow is not a fault in this system.

### H10 — the restore drill

A weekly workflow against a real SQL Server: build the schema from the migrations, **write a row**,
back up, **restore into a database that did not exist a moment ago**, and read the row back — then
check the migration history came with it and that nothing is pending against the restored copy.

Each of those is there for a reason. A restore over the original proves the file could be read and
nothing else. A restore with no marker row proves an empty database opened. A restore without the
migration history leaves something EF refuses to touch, which is the same as no backup at all.

**And the drill has a guardrail of its own**, checked by the suite that runs on every pull request, because
the failure mode of a scheduled job is not that it breaks loudly — it is that somebody edits the
trigger during an unrelated change and nothing complains, since a job that does not run cannot
fail. Removing the marker check fails the run and says which of the three properties was lost.

**BUILD-PLAN: 86 of 88 done. The two remaining are the frontend routes.**

2085 → **2098 checks.**

## Section 18's own list, item by item

ARCHITECTURE 18 names fourteen things to fix, numbered 25–38. Checked against the code rather than
the list.

**Eleven were already done**, several of them earlier in these sessions: the share-link token is
stored as a digest, the outbox retries with backoff and parks, the dispatcher has a single-flight
gate, the `X-Folio-Actor` development header is gone (only a comment recording that it used to
exist), the clock is injected everywhere (`DateTimeOffset.UtcNow` survives in exactly three
places — the interface, its one implementation, and a comment explaining the fix), `GridSpec.
SpanRules` exists, `CarouselSpec.WheelBehavior` and `Scene3DSpec` exist, snapshots are per-facet
rather than one flat record, and the TPH → facet replacement map is written and all seven of its
rows are executed.

**Item 30 is a case where the document is wrong**, and this was worked out earlier today:
`ClearDomainEvents` is called during `SavingChanges`, and moving it to `SavedChangesAsync` as
item 30 asks would produce duplicate outbox rows on a retry. The events have already become
tracked entities by then; the durable thing is the row, not the list.

**Two were genuinely open and both are now closed.**

### Item 29 — a parked message was hiding in the pending list

The reader had one flag, `pendingOnly`, and it meant *not processed* — which included the messages
that had given up. A message parked after its last attempt sat in the pending list forever,
indistinguishable from one that arrived a second ago, so the list that exists to show what is
waiting could not show what was stuck.

`OutboxView` splits them: **Pending is work still to come, Parked is work that has stopped and
needs a person.** And a counter, `folio.outbox.parked`, because a log line is where a parked
message goes to be read by nobody, while a counter is something an alert can watch — and this one
should sit at zero.

### Item 34 — the audience lens changed nothing

`LensSpec` was built onto both `PortfolioSection` and `BlockStyle`, with `IsVisibleTo` ready to
call, and **nothing called it**. A section marked for engineers was shown to everybody, so the
claim both documents lead with — *"sections appear and disappear between Engineer and Client"* —
had data behind it and no behaviour. That is the eighth instance of this codebase's one recurring
shape.

The projections now filter by the reader's lens, and a share link supplies it, since that is the
one place a reader identifies themselves.

**The default is the part worth stating**: no lens means everything, not nothing. A filter that hid
content when the reader was unknown would empty every portfolio that ever used the feature — so an
anonymous visitor and the owner both see the whole page, and only a link that names an audience
narrows it.

2098 → **2108 checks.**

## Telegram: the piece I had declared rather than built

Asked directly whether Telegram had been skipped. The honest answer was that it had been
**declared, not skipped** — `ShareLinkOpened` sat in the every-event-is-heard allowance list with
a written reason. But an allowance is a decision to leave something open, and the instruction here
has been to leave nothing open.

Everything existed but the join. `TelegramSender`, `NotificationSettings` with quiet hours and an
urgency floor, the connect and disconnect endpoints, the migrations, and `FeedbackNotificationHandler`
proving the shape all worked. The domain raised `ShareLinkOpened`; `NotificationKind.ShareLinkOpened`
was already a value in the enum; the settings could route it and the sender could deliver it.
**Nothing subscribed**, so the event was written to the outbox and dispatched to no one — the ninth
instance of this codebase's one recurring shape.

ARCHITECTURE 19's T11 asks for it by name: *who you sent it to, who opened it, how many times.*

### What was built

`ShareLinkOpenedNotificationHandler`, and — because this made two handlers — the sixty lines they
would have shared moved into a `NotificationHandler` base rather than being copied. **Extracted at
the second handler and not before**: the first had no shape to share and inventing one would have
been a guess. Copying it would have left quiet hours implemented in two places, slightly
differently.

The message carries the link's **label**, because that is the whole value of it: the owner wrote
"Studio X — Unity Gameplay Programmer" to remember who the link was for, so the notification is
not "somebody visited" but "the studio you applied to is reading it now". Low urgency,
deliberately — worth knowing, never worth waking somebody for, which is exactly what the urgency
floor exists to express.

Two cases are asserted alongside the happy one, and both are the kind that turn a notification into
a parked message: **a portfolio with no channels configured stays silent** rather than failing, and
**a link deleted before the message arrived is handled** rather than thrown on.

The allowance is gone from the guardrail. **Sixteen events, fourteen subscribed**; the two that
remain are `PasswordResetRequested` and `UserRegistered`, and both wait on mail, which is
deliberately outside v1.

2108 → **2112 checks.**

## Item 26: the three design systems, settled

The conflict `OWNERSHIP.md` was written about was still there. Its opening line quotes it:

> *Three mutually contradictory design systems appeared precisely because this did not exist.*

The rule existed and had never been applied to the thing that prompted it. All three sources were
live:

| Source | Claimed |
|---|---|
| `CLAUDE.md` | canvas `#FAF9F7`, ink `#111014`, accent `#A03A20`, border `#DFDCD6` |
| `docs/DESIGN-SYSTEM.md` | Playfair Display / Source Serif 4 |
| `folio-app/src/styles/` | canvas `#FBFAF8`, ink `#16150F`, accent `#A6402A`, border `#E4E0D6`; Instrument Serif / Public Sans |

**Four of four colours wrong in one document, both typefaces wrong in the other.** Neither had ever
been what the browser rendered.

Settled by the rule rather than by preference: code beats written, so both documents were corrected
from `tokens.css` and `typography.css`. The generated names in `DESIGN-SYSTEM.md` came from the tool
that produced the first draft and survived long enough to become a second answer to a question that
already had one — which is now said in the document itself, so the next reader knows why the two
names differ from the generator's.

Worth noting what the documents had both lost: the stylesheet loads **four** faces, not two. Noto
Serif Georgian and Noto Sans Georgian cover `U+10A0–10FF`, which for this particular portfolio is
not a detail.

**And it is enforced now.** A guardrail reads the stylesheet and fails when a document offers a
palette the CSS has never heard of, or describes the family split without naming the families that
load. Changing a colour in the CSS fails the run until the prose catches up — which is the only
direction that can be automated, and the one that matters, because nobody re-reads a palette to
check it.

Proved by changing five colours in `tokens.css`: the run fails and names the document that is now
describing a system nobody built.

2112 → **2116 checks.**

## Section 14: one of the three, and why not the other two

ARCHITECTURE 14 opens by putting the whole chapter in v3 — *"SPEC §3, §4, §16: ~40% of the document
and 0% of the code. I keep it, but in v3 and reduced."* — and then names three pieces worth having.
None of the three existed. One of them is now built and the other two are not, for a reason worth
stating rather than a schedule.

**Alt-text drafting is built.** Its argument is the one that applies here rather than a general
enthusiasm for models: the domain already refuses an image without alt text, so **every upload
stops and waits for a sentence**. A draft the owner corrects turns that stop into an edit.

Three decisions shape it.

**It suggests and never writes.** A version that filled the field in would satisfy
`media.alt_required` and defeat it in the same stroke — the invariant is not there to make a column
non-null, it is there so somebody using a screen reader is told what the picture shows. It is a
query, nothing is stored, and the test asserts that asking changed nothing.

**It shares the assistant's model configuration** rather than adding a second key and endpoint.
There is one model for a deployment or there is none; two half-configured integrations is a worse
state than one.

**Every failure answers null.** No key, an unreadable image, one over the API's five-megabyte
inline ceiling, a call that did not complete — all of them mean the owner writes their own
sentence, which is what they did before this existed. That is asserted directly: with no model
configured the endpoint answers, offers nothing, and is not an error.

The prompt is specific for a reason. A vague one produces a caption — *"a beautiful lighthouse at
sunset"* describes the photograph to somebody who can already see it and tells a screen reader
nothing it needs.

### The other two need something that is not here

**Semantic search** needs embeddings, and the configured model has no embeddings endpoint — it is a
second provider, not a wiring job. **CV/PDF import** needs a PDF parser, which is a new dependency.
Both are buildable; neither is the kind of work the rest of this pass has been, which was joining
things that already existed. Stubbing either would have produced a port with nothing behind it —
the exact shape this audit has spent two days removing.

2116 → **2119 checks.**

## ARCHITECTURE 18, defects 18–38, re-verified — 2026-10-03

BUILD-PLAN S7 task C43. Each row is a defect ARCHITECTURE 18 named, checked against the code on
this date rather than against the previous audit's word.

| # | Defect | Status | Where |
|---|---|---|---|
| 18 | A visitor's chat has no aggregate | Closed | `Conversation` aggregate, `ConversationConfiguration` |
| 19 | Share link scoped to nothing | Closed | `ShareLink.ScopedTo`, `Focus`, `IncludesDrafts` |
| 20 | Feedback author has no consent | Closed | `Feedback.ConsentedAt`, `ConsentText` |
| 21 | Media has no organisation | Closed | `MediaCollection` aggregate and routes |
| 22 | No `UpdatedAt` anywhere | Closed | Timestamp interceptor, shadow properties on every root |
| 23 | Technology and Tool have no slug | Closed | `Technology.Slug`, `Tool.Slug`, `WebsiteUrl`, `Icon` |
| 24 | Media has no checksum | Closed | `MediaAsset.Checksum`, unique index |
| 25 | README stale in six places | Closed | README rewritten; `DocumentationRules` holds the counts |
| 26 | Three design systems | Closed | OWNERSHIP.md D7; `tokens.css` is the one place |
| 27 | Share token stored in the clear | Closed | `ShareToken` is a SHA-256 digest; `HashLength` |
| 28 | Outbox retry has no backoff | Closed | `OutboxMessage.NextAttemptAt`, exponential delay in `OutboxDispatcher` |
| 29 | A parked message never alarms | Closed | `folio.outbox.parked` counter; `OutboxReader` parked view |
| 30 | `ClearDomainEvents` before commit | Closed | `OutboxSaveChangesInterceptor` clears in `SavedChanges` |
| 31 | `DateTimeOffset.UtcNow` in two places | Closed | audit, dispatcher and `LocalMediaStorage` all read `IDateTimeProvider`; closed with S7's last commit |
| 32 | Dispatcher has no concurrency protection | Closed | lease (`ClaimedBy`, `LeasedUntil`) in `OutboxDispatcher`; proved by S7 C12's two-dispatcher test |
| 33 | `X-Folio-Actor` dev header | Closed | removed; `HttpContextCurrentUser` reads the cookie only |
| 34 | Lens changes nothing on the site | Closed | `LensSpec` on sections and `BlockStyle`; filtered in `PortfolioProjection` and `WorkItemProjection` |
| 35 | `GridSpec.SpanRules` missing | Closed | `GridSpec.SpanRules`, `MaxSpanRules` |
| 36 | `CarouselSpec.WheelBehavior`, `Scene3DSpec.Lights` missing | Closed | both present with their enums |
| 37 | Block persistence pattern does not scale to facets | Closed by decision | D9: one snapshot record per facet (`FacetSnapshots.cs`) |
| 38 | TPH removal has no migration path | Closed | the facet table in ARCHITECTURE 18 and the `Facets` migrations; TPH is gone |

None of the twenty-one remains.

---

## S7 closed — 2026-10-03

BUILD-PLAN's closing stage, forty-six tasks C1–C46, run in one day on one branch by four
sessions in parallel and merged in order: contract (C1–C7), localisation (C27), leftovers
(C41–C43), the assistant and the copilot (C32–C40), the visitors (C28–C31), the notifications
(C8–C13), the hardening (C14–C26), the documents and the contract suite (C44–C45). Each merge was
taken only after all four suites were green on the merged tree; the figures in CLAUDE.md and
BACKEND-MAP were rewritten by the guardrail's own report at every step rather than by hand.

**What SPEC asked for and did not have before today.** The assistant's tools and their confirm
step, its SSE stream, the owner's transcripts, semantic search over one corpus for `/search` and
the chat (SPEC 3, 18); feedback screened by the model with the aggregate deciding, a CV read into
the profile, a repository read into a piece (SPEC 3.5); the weekly digest, anomalies and insights,
reply drafts, commands in words, interview prep, and the copilot reachable from Telegram (SPEC
16.3, 12.3); visits scored without an address, high intent raised once, rollups, retention, a
live stream (SPEC 4); Telegram buttons and the webhook that answers them, email as the fallback,
SMS and push with somewhere to go, the last three notification kinds raised and heard (SPEC 5);
a limiter per kind of cost, 503 with Retry-After when the database is gone, media that says
where the pipeline is with it, Open Graph cards drawn on publish, 410 for what was taken down,
`llms-full.txt`, a honeypot and a challenge on every public form, negative caching and purge at
the edge, Sentry, Dependabot, an SBOM, three more analysers, Stryker, fault injection (SPEC 6, 7,
9, 10, 22); every public DTO in a second language (SPEC 19); the export and the composition
schema (ARCHITECTURE 13).

**What the contract suite now holds.** Every published error code is provoked by a test, by a
rule that reads the catalogue and the test sources and fails on the first code nothing names.
Every owner-scoped operation is driven by nobody and by another owner, from the route table
rather than from a list, and must answer 401 to the one and never a success to the other. Every
figure a document restates is compared with the running system, not only its first mention.

**What the pass turned up and fixed on the way.** `CarouselSpec` dropped the wheel behaviour its
owner chose; a CV request minted a link and told the owner before checking that a mail could
leave, and reported success to a visitor when SMTP was unset; a stranger confirming a repository
draft could add to the shared taxonomy before the ownership check refused them.

**What stays open, and why it is not code.** CI has never run: every push answers
`startup_failure` under GitHub's synthetic `BuildFailed` workflow, which is Actions switched off
or a spending limit, and only the owner can change it (C46). Every integration is proved against
a scripted transport and none against the real one. A full-domain Stryker run is about thirty
hours on one core and was not attempted; the sampled run killed every mutant it made. Fault
injection skips without Docker. The frontend has not been fitted to any of this yet; that is the
next phase, in FRONTEND-DESIGN §20's order.

