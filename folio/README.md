# Folio (v3.0.2)

A composition-driven portfolio platform: **content is data, presentation is code**, and
accessibility rules are **type invariants** rather than lint warnings. Twelve projects,
four layers, one dependency arrow.

```
Domain  <-  Application  <-  Infrastructure  <-  Api
```

`Folio.Domain` references nothing. That is what makes the arrow real: a change in the
domain forces the compiler to point at every place the outer layers must follow, and
the reverse can never happen.

## Run it

```bash
dotnet restore

./run-tests.sh                # or: .\run-tests.ps1   — all four suites, in order
dotnet test                   # the same four, through an xUnit adapter
dotnet run --project src/Folio.Api
```

Visual Studio: open `Folio.sln`, F5 (**Folio.Api** is the default startup project) →
Swagger UI opens on `https://localhost:7133/swagger`. `src/Folio.Api/Folio.Api.http`
walks the whole flow — register owner, create portfolio, publish, add a project, add
blocks, leave feedback — in the order the invariants expect.

`Folio.Domain` and `Folio.Application` are class libraries: they have no entry point and
cannot be started directly. To run a suite from Visual Studio, right-click the test
project → *Set as Startup Project*.

## Structure

```
src/
  Folio.Domain/           No dependencies. Aggregates, value objects, invariants, events.
    Common/               Result/Error, Entity, AggregateRoot, ids, Slug, DateRange, Email, WebUrl, Markdown
    Composition/          MotionSpec (keyframes, easing, springs, scroll), LayoutSpec, CardSpec, StyleSpec
    Presentation/         Color, ThemePalette (multi-surface WCAG), type/spacing/radius scales, PresentationProfile
    Work/                 WorkItem -> SoftwareProject | MediaProduction | DesignWork; 8 ContentBlock types
    Portfolios/           Portfolio, Profile, ContactInfo, experience, education, certificates, languages, skills
    Feedbacks/            Feedback aggregate + moderation state machine
    Sharing/              ShareLink: crypto tokens, expiry, audience lens
    Users/ Media/ Taxonomy/

  Folio.Application/      Use cases. Depends on Domain only.
    Abstractions/         ICommandHandler/IQueryHandler, repository ports, IUnitOfWork
    Contracts/            BlockDto -> ContentBlock mapper, public read DTOs
    <Module>/             One file per use case: command + handler together

  Folio.Infrastructure/   EF Core. Depends on Domain + Application.
    Persistence/Json/     Snapshot records + mappers; rehydration runs through domain factories
    Persistence/          Value converters, DbContext, per-aggregate configurations
    Persistence/Repositories/
    Outbox/               OutboxMessage + SaveChanges interceptor

  Folio.Api/              Minimal API. Depends on Application + Infrastructure.
    Common/               Result -> ProblemDetails mapping, current-user resolution
    Endpoints/            One file per endpoint group
    Requests/             Request bodies

tests/
  Folio.TestKit/                 Shared Check runner, FixedClock, composition fixtures
  Folio.Domain.Tests/            Invariants, mirrored to the domain module folders
  Folio.Application.Tests/       Use cases against in-memory repository fakes
  Folio.Infrastructure.Tests/    EF Core round-trips on in-memory SQLite
```

Test projects mirror the folder structure of the layer they cover, so a failing check
is one folder away from the code that broke it.

## Invariants worth knowing

- **Reduced motion is mandatory.** A `MotionSpec` animating transform-class properties
  cannot exist without a `ReducedMotionFallback` that is itself reduced-motion-safe
  (`Opacity`/`Brightness`/`Saturate`). A safe spec may not declare a redundant fallback.
- **WCAG AA in the constructor.** `ThemePalette.Create` checks text against *both*
  background and surface — a palette that passes on the page but fails on cards is
  rejected. `#767676` on white passes (4.54:1); `#777777` fails (4.48:1).
- **Images cannot exist without alt text**, and cannot lose it later.
- **Design freedom without raw CSS.** Element-level control (semantic tag, font step,
  color roles, spacing/radius/shadow steps, max width) flows through `StyleSpec`, whose
  values reference theme token *steps*. Arbitrary CSS/HTML strings are deliberately not
  storable — they would bypass CSP, sanitization and the contrast rules. That freedom
  lives at the Code layer of the Preset -> Composition -> Code stack.
- **Layout primitives and specs are matched exhaustively.** `Grid` requires a `GridSpec`;
  a `GridSpec` on `Stack` is an orphan and is rejected. Responsive overrides cannot nest.
- **Publishing is earned.** A `WorkItem` publishes only with a cover and >= 1 block; a
  `Portfolio` only with a headline and >= 1 visible section. Both raise domain events;
  changing a published slug raises `*SlugChanged` (feeds the 301 table).
- **Feedback is policy-driven**, moderation is a real state machine, private notes never
  auto-publish, and imported testimonials (Upwork) land published without a moderation ping.
- **Share tokens are 256-bit** crypto-random and URL-safe; expired or revoked links answer
  410 Gone.

## HTTP status mapping

`ApiResults` derives the status code from the error-code convention `module.reason`,
so a new use case gets correct codes for free:

| reason ends with | status |
|---|---|
| `not_found` | 404 |
| `forbidden` | 403 |
| `inactive` | 410 Gone |
| `_taken`, `in_use`, or a named state conflict | 409 |
| anything else (invariant violations) | 400 |

Matched on the *end* of the reason. Whole-string matching left `work.block_not_found`
answering 400 while this table promised 404 — and a table that is only sometimes true is
worse than no table, because a client believes it.

Every error response is a `ProblemDetails` carrying the raw `code`, so clients branch on
a stable string instead of parsing prose.

## Performance and correctness decisions

Eight things that separate a demo backend from one that survives real traffic. Each is a
deliberate choice, not a default:

| Decision | Why |
|---|---|
| **Every list is paged** (`PageRequest`, max size 100) | A caller may ask for a bigger page; it cannot ask for an unbounded one. That is the difference between a slow endpoint and an outage. |
| **List reads project in SQL** (`WorkItemListRow`) | A work list never needs content blocks. Projecting server-side keeps the `BlocksJson` column out of the result set entirely. |
| **Reads are untracked** | `AsNoTracking()` on every pure-read path. EF only needs a change tracker for entities a command will mutate. |
| **Composite indexes match the queries** | `(PortfolioId, State, PublishedAt)` covers the public work list exactly, in that order. |
| **Optimistic concurrency on every aggregate** | A shadow `ConcurrencyStamp` is added centrally in `OnModelCreating`, so a new aggregate cannot be added without one. Two admin tabs now produce a conflict instead of silent data loss. |
| **Conditional responses on public reads** | ETag from a hash of the payload plus `Cache-Control`. An unchanged portfolio answers 304 with an empty body — the cheapest response a browser or CDN understands. |
| **Migrations, not `EnsureCreated`** | `EnsureCreated` cannot evolve a schema; the first change would take the data with it. See below. |
| **Security headers and a body cap** | `nosniff`, `DENY`, restrictive referrer and permissions policies, 25 MB Kestrel body limit. The media cap is separate and lower at 20 MB: the transport refuses what it will not carry, the domain refuses what it will not store, and a 22 MB file failing at the second is the layering working rather than a bug. |

### SDK version

`global.json` records 8.0.0 as the *minimum* and rolls forward to whatever newer major SDK is
installed, so a machine with only the .NET 9 or 10 SDK builds this solution without installing
anything. The projects target `net8.0` and stay there — the pin documents the floor, it does
not demand an exact match.

### Adding a migration

A model change is two migrations, one per provider, because a migration is provider-specific SQL:

```bash
dotnet tool install --global dotnet-ef        # once
dotnet ef migrations add <Name> --project src/Folio.Migrations.Sqlite --startup-project src/Folio.Migrations.Sqlite
FOLIO_PROVIDER=SqlServer dotnet ef migrations add <Name> --project src/Folio.Migrations.SqlServer --startup-project src/Folio.Migrations.SqlServer
```

`FolioDbContextFactory` lets the tooling build the model without starting the API, and
`MigrationRules` in the guardrail suite fails when the two sets disagree or either is behind the
model. In Development the API applies pending migrations at start; production applies them first with
`dotnet ef database update` (DEPLOYMENT.md §7).

## Checking the code, beyond the test suites

The four suites prove behaviour. These tools find things no test asserts, and each one has a
different blind spot — which is the point of running more than one.

```bash
.\analyze.ps1                                  # Roslyn analyzers, grouped by rule
dotnet list package --vulnerable --include-transitive
dotnet format --verify-no-changes              # style drift, as a build gate
```

Built-in analyzers are enabled in `Directory.Build.props` at `Recommended` level, with the
severities chosen in `.editorconfig` rather than inherited: rules that have already caught a real
defect here are promoted to warnings, and the ones silenced carry the reason they were silenced.

Worth adding when there is time to work the findings down — each is one line in
`Directory.Packages.props` plus a `PackageReference`:

| Package | What it sees that the others do not |
|---|---|
| `SonarAnalyzer.CSharp` | Cognitive complexity, duplicated branches, suspicious null handling |
| `Meziantou.Analyzer` | Async correctness, `StringComparison`, culture-sensitive comparisons |
| `Roslynator.Analyzers` | Simplification and dead-code detection at scale |

And two that answer questions the suites cannot:

```bash
dotnet tool install --global dotnet-stryker
dotnet stryker --project src/Folio.Domain/Folio.Domain.csproj   # do the tests actually assert?
dotnet ef dbcontext script --project src/Folio.Infrastructure --startup-project src/Folio.Api
```

Mutation testing is the honest measure of a test suite: it changes the code and checks whether
anything fails. A suite that stays green while the domain is quietly broken is decoration.

## Cross-cutting concerns

| Concern | How it works |
|---|---|
| **Logging** | Serilog, configured entirely from `appsettings.json`. Console for humans, rolling daily file under `src/Folio.Api/logs/folio-.log` (14 days, 50 MB roll). `UseSerilogRequestLogging` emits one structured line per request instead of the framework's four. |
| **Errors** | Expected failures are `Result` values mapped by `ApiResults` to `ProblemDetails` with a stable `code`. Genuine faults hit `GlobalExceptionHandler`: the client gets an opaque 500 plus a trace id, the stack trace goes to the log only. |
| **Rate limiting** | Built-in .NET 8 limiter. Public writes (feedback) are capped per IP at 5 per 10 minutes; 429 on rejection. Admin endpoints are unlimited — they will be behind authentication. |
| **Health** | `/health` runs a real `DbContext` connectivity check, not a hard-coded `"ok"`. |
| **Outbox delivery** | `OutboxDispatcher` (a `BackgroundService`) polls unprocessed rows and fans each out to `IOutboxMessageHandler`s matching the event type. No handler yet means the message is marked processed — the outbox is a history table, not a dead-letter queue. Handlers must be idempotent: delivery is at-least-once. |
| **Swagger** | `AddEndpointsApiExplorer` collects metadata from the minimal-API endpoints, SwaggerGen builds `/swagger/v1/swagger.json`, SwaggerUI renders it. In Development an operation filter adds the `X-Folio-Actor` header field so owner endpoints are clickable. |

## Deliberately not added (and why)

- **FluentValidation** — validation already lives in the value objects (`Slug.Create`,
  `FeedbackBody.Create`, `ThemePalette.Create`). A second validation layer means two
  sources of truth for one rule, and they drift. It earns its place only when request
  *shape* rules appear that the domain cannot express (e.g. "A is required when B is absent").
- **AutoMapper** — the mappers here are explicit on purpose (ADR-4); a convention-based
  mapper would hide exactly the layer that must stay reviewable.
- **A separate service layer** — command handlers *are* the application services. An
  `IPortfolioService` delegating to a handler would be a pass-through with a name.
- **BCrypt** — there are no passwords yet: `User` carries identity, not credentials. When
  authentication lands it is ASP.NET Identity (PBKDF2-HMAC-SHA256) plus passkeys, so a
  hand-rolled hasher never enters the picture.
- **API versioning, MediatR, GraphQL, microservices** — no second consumer, no second
  team, no scaling pressure. Each would add ceremony without removing a real problem.

## Known gaps (deliberate, in build order)

Everything the specification asks of the backend is built. What remains is work that needs
something this repository does not have: a runner, a container, a DNS zone, or a front end.

1. **No CI beyond a laptop.** `.github/workflows/verify.yml` runs both entry points on push and
   fails when `docs/VERIFICATION.md` disagrees with the run, but it has never executed on a real
   runner: this repository has no remote. Until it does, "green" means green on one machine.
2. **The SQL Server suite needs a local server.** `SqlServerTests` creates a real database from
   the migrations and drops it afterwards, but skips - loudly, with a SKIPPED line - when nothing
   answers at `(localdb)\MSSQLLocalDB`.
3. **Fault injection needs a container runtime.** SPEC 21 wants Testcontainers stopping Redis and
   the database to prove the degradation matrix. The row that mattered most - Redis down, site up -
   is proved instead by `CacheTests`, which injects the failure directly; the rest waits for Docker.
4. **Mail DNS is not code.** SPF, DKIM and DMARC are records on the sending subdomain, listed as
   a deploy step in `DEPLOYMENT.md`. Without them the CV link lands in spam and `send_cv` is dead
   however correct the code is.
5. **Integrations are configured, not connected.** Telegram, SMTP, Twilio, web push, Redis, OTLP
   and the model each read a configuration section and disable themselves when it is absent. That
   is deliberate - an unconfigured deployment should be a plainer one, not a broken one - but it
   does mean none of them has been exercised against a real endpoint from here.
6. **No SSR front end.** The Angular app is at one route. Everything below the API - the
   composition system, the lenses, the span rules - is data with nothing rendering it yet. Deferred
   by the owner, deliberately and explicitly.

Authentication has landed: cookie sessions over the `User` aggregate, PBKDF2-HMAC-SHA256, and
every owner route now carries a framework authorization requirement rather than relying on each
handler to remember one. The `X-Folio-Actor` development header still exists and should go: it
produces no principal, which is why the guardrail suite could not use it once default-deny
arrived.

---

## ADR-1: root namespace is `Folio`, not `Portfolio`

The central aggregate is a class named `Portfolio`. If the root namespace were also
`Portfolio.*`, C# name lookup inside any `Portfolio.Domain.X` namespace would resolve the
identifier `Portfolio` to the **namespace** before consulting usings, turning
`Portfolio.Create(...)` into CS0234. Renaming the aggregate would hurt the ubiquitous
language; renaming the root costs nothing.

The same trap is why test namespaces stay flat (`Folio.Domain.Tests`) while folders mirror
the modules: `Folio.Domain.Tests.Portfolios` would reintroduce it.

## ADR-2: no MediatR

MediatR moved to a commercial license in 2025, and the pattern it provides is ~30 lines of
interfaces. Handlers implement the same `Handle(command, ct)` shape, so migrating to any
dispatcher later is mechanical. Validation is not duplicated in handlers — value objects
validate at construction; handlers orchestrate and enforce authorization
(`portfolio.forbidden`).

## ADR-3: file organization

One public type per file, filename = type name, folder = namespace. Domain events live
beside the aggregate that raises them (`Work/WorkItemPublished.cs`) — an event is part of
its module's contract. Three deliberate exceptions: `Ids.cs` (eleven identical one-line id
structs), `Result.cs` (`Result` + `Result<T>` are one concept), `Messaging.cs` (four
two-line interfaces forming one abstraction). Use-case files pair a command with its
handler — vertical-slice style.

## ADR-8: use-case files are named after the use case, not the type

`CreatePortfolio.cs` declares `CreatePortfolioCommand` and `CreatePortfolioHandler`; neither is
called `CreatePortfolio`. That is deliberate: the unit a reader looks for is the use case, and a
command without its handler is half a thought. Files that group several closely related use cases
of one aggregate (`WorkItemLifecycle.cs`, `TaxonomyCommands.cs`) follow the same rule — the name
describes the slice. Everything outside `Commands/`, `Queries/` and `Contracts/` keeps the strict
one-public-type-per-file rule from ADR-3.

## ADR-4: hand-written JSON snapshots instead of `ToJson()`

Complex graphs (blocks, motion/layout/style specs, sections, profile, theme scales) persist
as JSON in a single column, but through explicit snapshot records rather than EF's owned-
entity `ToJson()`. Two reasons: rehydration runs through the domain factories, so a row
violating an invariant cannot load silently; and the storage shape is decoupled from the
domain shape, so renaming a domain property doesn't rewrite every row. The cost is explicit
mapper code — which is also what makes schema evolution reviewable.

## ADR-5: outbox inside the transaction

`OutboxSaveChangesInterceptor` collects `IHasDomainEvents.DomainEvents` from tracked
aggregates and inserts `OutboxMessage` rows during the same `SaveChanges` call — the event
and the state change commit or fail together. A relay marks `ProcessedAt` after delivery,
giving at-least-once semantics with idempotent handlers.

## ADR-7: `IUnitOfWork` on top of `DbContext`

`DbContext` already is a unit of work, so the port looks redundant — it is not. It is the
single line that keeps `Folio.Application` free of an EF reference, which is what lets the
use-case suite run against in-memory fakes with no database and no provider. One method,
one purpose; if it ever grows a second responsibility it should be deleted instead.

## ADR-6: `Result` instead of exceptions for expected failures

Invariant violations are normal control flow, not exceptional conditions: "publish needs a
cover" is an answer, not a crash. `Result`/`Result<T>` carries a machine-readable code that
travels from the domain through the handler to the HTTP layer unchanged, which is what makes
the status-code table above a mapping rather than a pile of catch blocks. Exceptions remain
for genuine faults (a corrupted JSON column, a lost connection).


## ADR-9: playable builds and film are hosted elsewhere

`MediaStorageOptions` caps an upload at 20 MB and `LocalMediaStorage` writes one file to
local disk. A Unity WebGL build is 20–60 MB spread across several files that need correct
MIME types and `Content-Encoding`, and a two-minute film at 1080p is roughly 130 MB.
Neither fits, and neither should: self-hosting them means bandwidth, transcoding, HLS and a
player — three solved problems and one that is not ours.

Builds live on itch.io, reached through `GameFacet.PlayableUrl`; film lives on YouTube or
Vimeo, reached through `FilmFacet.ExternalUrl`. What stays local is what genuinely needs our
control: images, where alt text, focal point, variants and EXIF removal are invariants this
system enforces. Short clips — a gameplay loop, a clip attached to a system note — stay
local too, because at two to eight megabytes they need no player at all.

## ADR-10: no soft delete

`Archived` already covers "this is over but keep it", and `ContentSnapshot` covers "undo the
last edit". What `DeletedAt` would add is a filter on every query, and a single forgotten
`WHERE` resurfaces something the owner deleted — a failure that is silent, and worse than
the one it prevents. Deletion of shared vocabulary is already refused while anything
references it, with a count, which is where the real risk lived.

## ADR-11: a custom domain is proxy configuration, not domain model

The multi-tenant shape (`OwnerId` everywhere) stays because the field is already there and
removing it costs more than keeping it. A per-portfolio hostname does not follow from it:
routing a hostname is the reverse proxy's job, and putting it in the aggregate would mean
the domain owning a deployment concern it cannot validate.

## ADR-12: localisation is designed now and built in v2

`LocalizedText` does not exist — earlier documentation claimed it did. Building it now would
be premature, but leaving its shape undecided would not: retrofitting localisation is the
classic expensive migration, because every text column becomes a decision taken under
pressure later.

The shape is decided here. A localised value is a small map from BCP-47 tag to string with a
required default, persisted inside the same JSON column that already holds its owner, so
adding a language is not a schema change. English is the default because the audience is
international; Georgian is first-class rather than a translation layer, which is also why the
typography splits by `unicode-range` rather than picking one family.

## ADR-13: TOTP in v1, passkeys after

Passkeys are the better credential and the specification asked for them first. Fido2.NET is
an additional dependency on .NET 8, and the account it protects is a single owner account
that already has PBKDF2-HMAC-SHA256 behind a `SameSite=Strict` cookie. TOTP closes most of
the remaining gap with no new dependency, so it lands first and passkeys follow when the
admin zone makes the enrolment flow worth building.

## ADR-14: which document wins

Fourteen documents describe this system, and when two disagree the reader has no way to
tell which is right. That is not hypothetical: three of them named a different accent
colour and a different display typeface, and one asserted a primitive that has never
existed.

Precedence, highest first:

1. **The code.** It is what runs.
2. **Generated documents** — the architecture graph, the error catalogue, the enum
   inventory. They cannot drift because nobody writes them.
3. **Authored documents.** They explain intent, and intent is exactly the thing code cannot
   record. They are also the only kind that can be wrong.

Ownership, so that two documents do not both describe one decision:

| Subject | Owner |
|---|---|
| Layers, invariants, defects, delivery order | `docs/ARCHITECTURE.html` |
| Tables, columns, relationships, indexes | `docs/SCHEMA.html` |
| Every field and where it appears | `docs/FIELD-REFERENCE.html` |
| What the portfolio offers, per route | `docs/INVENTORY.html` |
| Build order and verification conditions | `docs/BUILD-PLAN.html` |
| Design tokens, type, layout | `docs/DESIGN-SYSTEM.html` |
| Backend decisions and their reasons | this file |

A document that mentions something another document owns links to it rather than restating
it. Restating is how the three accent colours happened.

## ADR-15: the documentation is asserted, not maintained

Counts in prose rot. `BACKEND-MAP` claimed 493 checks and 199 application checks; the real
numbers were 494 and 200, and nobody noticed because nothing was watching. A guardrail now
reads the numbers the documents state and compares them to the ones the system reports, so a
stale figure fails a run rather than misleading a reader.

This is the same argument as the rest of the suite: anything that has to be remembered will
eventually be forgotten, and the cheapest place to catch that is a test.

## ADR-16: one snapshot record per facet, not one flat record for all of them

`BlockSnap` persists eight block types as a single record with 23 nullable parameters,
discriminated by a `Type` string and mapped by a hand-written switch. It works, and at eight
small types it is honest about what it is.

Seven facets do not fit that shape. `GameFacet` alone carries fifteen fields, `FilmFacet`
twelve, and `SequenceFacet` and `ProvenanceFacet` each carry a nested collection whose
element has eleven of its own. Flattened, that is roughly forty-five nullable parameters on
one record, and every `basis with { ... }` becomes a place to put a value in the wrong slot.

So the discriminator stays and the payload moves:

```csharp
public sealed record FacetSnap(
    string Type,
    CodeFacetSnap? Code = null,
    GameFacetSnap? Game = null,
    FilmFacetSnap? Film = null,
    SequenceFacetSnap? Sequence = null,
    GalleryFacetSnap? Gallery = null,
    DesignFacetSnap? Design = null,
    ProvenanceFacetSnap? Provenance = null);
```

Seven nullable fields instead of forty-five, each facet's own record holding its own shape
and its own nested collections. `WhenWritingNull` means only the populated branch is written,
so a stored row reads as `{"Type":"game","Game":{ ... }}` — `JsonStore` sets no naming policy,
so the property names are the C# ones. Omission reaches inside the branch too: a game with no
genre stores no `Genre` key at all. Adding an eighth facet is one record, one field and one
switch arm.

ADR-4 is unchanged by this: each `XFacetSnap` still maps back through the domain factory, so
a row that violates an invariant still throws on load rather than entering the system quietly.

---

## ADR-17: idempotency is an opt-in header, not an automatic guarantee

A retried `POST` should not create a second thing. The obvious implementation — deduplicate
every write by hashing its body — is wrong, because two identical requests are sometimes both
meant. "Add a redirect from `/old` to `/work`" sent twice may be a retry, or may be a person
clicking twice because they genuinely want two rows. The server cannot tell.

The client can. So `Idempotency-Key` is a header the caller sends when it means "this is the
same request as before", and the absence of the header means "this is a new request". The
mechanism is deliberately not automatic: a guarantee that guessed would be wrong in both
directions.

Three details follow from the same reasoning:

- **The key is scoped to the actor.** Two owners may both send `1`. The primary key is
  `(ActorId, Key)`, and an anonymous caller gets no replay at all — a key scoped to nobody is a
  key shared by everybody.
- **The request body is hashed, and a mismatch is refused with 422.** The same key with a
  different payload is a client bug. Replaying the first answer would tell the caller that its
  second, different intent had succeeded.
- **Only 2xx responses are remembered.** A failure is worth retrying: a client that fixes its
  request and reuses the key should get the fixed result, not the original refusal.

`IdempotencyRecords` is swept on a retention window (24h by default), because a table that only
ever grows is a defect with a long fuse.

---

## ADR-18: the inbox is keyed by message *and* handler

The outbox promises at-least-once delivery, and the dispatcher keeps that promise by retrying a
message whose handlers threw. What it could not know was *which* handlers had already succeeded
before one of them failed — so on the retry, all of them ran again.

That was harmless while both subscribers were naturally idempotent (a slug redirect upsert and a
cache eviction). It stops being harmless the moment a handler sends an email, and by then the
bug is a person receiving two of them.

`ProcessedMessages` records `(MessageId, Handler)`. Per handler, not per message: each one
succeeds or fails on its own, and a single "this message is done" flag would either re-run the
handlers that worked or skip the one that did not. The record is written in the same transaction
that closes out the batch, so a later handler throwing cannot undo the fact that an earlier one
succeeded.

Two things are deliberately left as they are. The handler's *type name* is the key, so renaming
a handler replays its history once — the safe direction, and a reason handlers should stay
idempotent even with this table in place. And a concurrent write from a second replica is caught
at the primary key and its losing rows dropped, rather than being allowed to roll back the whole
batch: losing the batch would re-deliver every message in it, which is the outcome the inbox
exists to prevent.

---

## ADR-19: one migration set per provider

A migration is not a description of the model. It is provider-specific SQL, frozen at the moment
it was scaffolded — and the tooling scaffolds it for whichever provider the design-time factory
happened to select.

Both providers used to point at the same migrations assembly, and the factory defaulted to
SQLite. So every migration in the repository declared its columns as `TEXT`. SQLite is happy with
that. SQL Server accepts `TEXT` as a deprecated LOB type and then refuses to use it as an index
key, so the very first `CREATE TABLE` failed:

```
Column 'Id' in table 'ContentSnapshots' is of a type that is invalid for use as a key column in an index.
```

Nothing caught it, because no test had ever applied a migration to SQL Server — the SQLite
harness builds its schema with `EnsureCreated`, which reads the model and never runs a migration
at all. The repository's migrations were unexecuted SQL that only a production deploy would have
tried, and it would have failed on the first statement.

So each provider now owns its set — `Folio.Migrations.Sqlite` and `Folio.Migrations.SqlServer` —
and the factory, `Program.cs`, and both test harnesses name the one they mean. Scaffold with
`FOLIO_PROVIDER=SqlServer` to add to the SQL Server set, and without it for SQLite.

Two migration sets can drift, which would reintroduce the same class of bug more quietly. Two
guardrails stop that: `SqlServerTests` applies the SQL Server set to a real database and asserts
nothing is left pending, and a parity check fails when a migration exists in one set and not the
other. The history was collapsed to a single `InitialSchema` per provider when this landed —
no database had ever applied the old sequence, so there was nothing for it to be compatible with.

---

## ADR-20: Markdown is refused, not stripped — and only outside code

Markdown permits raw HTML by design, so a case study body is an injection point the moment
anything renders it. The specification calls this the main XSS vector and marks the defence
mandatory. Nothing implemented it: content was stored exactly as typed.

Two decisions shape `MarkdownSafety`.

**Refuse rather than sanitise.** The rest of this domain refuses invalid input instead of
correcting it, and silently editing somebody's writing into something they did not write is a
worse failure than telling them no. The author gets `markdown.unsafe_html` and can see why.

**Scan the prose, not the code.** This is a developer's portfolio. A case study about a web
project will legitimately contain `<script>` inside a fenced block, and a rule that refuses it
breaks the product's own subject matter. Fenced blocks, indented blocks and inline spans are
removed before the scan, so the rule reads "no live HTML in the prose", not "never mention HTML".

Both halves are asserted, and the second half is the one that matters in practice: the first
version of this check refused the sentence *"Read about JavaScript: it is a language"*, because
it looked for the scheme anywhere rather than only where a URI can actually appear — a link
destination, a reference definition, or an HTML attribute. A rule that fires on ordinary writing
gets switched off by whoever it blocks, and then it defends nothing.

The check lives inside `Markdown.Create`, not at the call sites. There is no such thing as a
Markdown that is safe in one place and unsafe in another, and a check that must be remembered is
one that will eventually be forgotten on the one path that mattered.

---

## ADR-21: a preview link is a share link that admits it

`ShareLink` already carried `IncludesDrafts` and `ScopedTo`. Both were persisted. Both were
reported in the API's own DTO. Neither was ever read: no query consulted them, and
`CreateShareLinkCommand` did not even accept them, so every link ever minted had
`IncludesDrafts = false`.

So the capability was advertised in the aggregate, the schema and the contract, and could not
happen in any of them. That is a worse failure than a missing feature — a missing feature is
visibly missing, while this one reads as done from every angle except the only one that counts.

Rather than a second token type, the fix was to make the existing flags mean something:
`/s/{token}/work` and `/s/{token}/work/{slug}` serve content through a link's own reach. A draft
is visible only when the link says `IncludesDrafts`; a scoped link reaches exactly the one item
it names and answers not-found for everything else, including work that is already public, so a
recipient cannot use it to enumerate the portfolio. Revocation and expiry close the preview too —
otherwise a review copy outlives the terms it was sent under.

Reach stays fixed at creation, matching the aggregate: a link already in somebody's inbox must
not quietly grow to show them more than it did when it was sent.


---

## ADR-22: strip metadata by deleting bytes, not by re-encoding

A phone photograph carries GPS coordinates, a device serial and a timestamp in its EXIF block.
A storyboard panel shot at home and published on a portfolio publishes a home address, and
nothing in the visible image says so.

`MetadataStripper` parses the container and drops the segments that carry identity: APP1, APP13
and comments in JPEG; `eXIf`, `tEXt`, `zTXt`, `iTXt` and `tIME` in PNG; the `EXIF` and `XMP `
chunks in WebP, with the VP8X flags that announce them cleared to match.

It does not decode the image. Running a lossy picture through a decoder and re-encoding it would
change every pixel to solve a problem that lives entirely in the headers. What is kept is as
deliberate as what is dropped: the JFIF header and the ICC colour profile stay, because they
describe how to display the image rather than who took it, and dropping the profile visibly
shifts the colours.

Anything unrecognised is returned byte for byte. A stripper that half-understands a format and
rewrites it anyway is worse than one that admits the format is not handled.

---

## ADR-23: the assistant's privacy rule is an invariant, not a policy

SPEC 16.2 says a visitor is remembered only within their session and that cross-visit
recognition is not done. That is the kind of promise a system keeps until the day somebody adds
a helpful join.

So it is enforced where it cannot be forgotten. `Conversation.Create` refuses a visitor
conversation that carries a `UserId` - not "should not", refuses - because the moment one exists
the transcript is a record of what a named person read. The session key that authorizes access
is opaque and joins to nothing. The lifetime is four hours and the sweeper deletes rather than
blanks, so "only within the session" is true of the disk and not only of the intent. And ending
a conversation drops the transcript rather than archiving it.

The second rule is the confirm step. Answering a question is autonomous; anything outward-facing
- mail, publish, unpublish, a share link - is returned as a `PendingAction` and waits. Modelling
it as state rather than as a prompt convention is what makes it survive a model that has been
talked into ignoring its instructions. Confirming hands the action back so the caller runs it
through the ordinary handler with the ordinary authorization: the assistant never gets a second
way into the domain.

---

## ADR-24: quiet hours never silence an urgent notification

SPEC 5's `NotificationPreference` carries both a quiet-hours window and a minimum urgency, and
the interesting question is what happens when they disagree.

High urgency wins. A build that broke the site at two in the morning is exactly the thing worth
being woken for, and a quiet-hours rule that swallowed it would make the whole mechanism
untrustworthy - the first time it hid something that mattered, the owner would turn it off.

Two smaller decisions follow the same reasoning. The window is stored as local wall-clock times
against the site's own `TimeZone`, because "do not wake me between 23:00 and 08:00" is a
statement about the owner's night and a UTC window would drift across it twice a year. And a
window that starts and ends at the same moment is refused rather than interpreted: it means
either nothing or everything, and guessing which would be a silent decision about whether the
owner gets woken.


---

## ADR-25: every integration disables itself when unconfigured

Telegram, SMTP, Twilio, web push, Redis, the OTLP exporter and the language model all read a
configuration section, and every one of them checks before it acts. An unset section means the
feature is off, not that the application is broken.

This is a decision rather than an accident, and it has a specific failure in mind. An integration
that throws when its key is missing turns a half-finished setup into an outage - and worse, into
an outage whose cause is three layers away from the symptom. The outbox would retry the send five
times, back off over half an hour, park the message, and log an error that reads like a broken
Telegram rather than like a bot nobody has connected yet.

So each one degrades in the way that fits it:

- **Telegram** is dropped from routing before a message is ever queued, so an unconnected bot
  produces no outbox traffic at all.
- **Email** returns a clear code, because `send_cv` genuinely cannot proceed without it.
- **Redis** falls back to the in-memory layer, which is the row SPEC 9's degradation matrix
  actually specifies.
- **OpenTelemetry** registers nothing rather than instrumenting into a dropped exporter -
  instrumentation costs allocations on every request, and paying for them to feed nowhere is
  worse than not measuring.
- **The model** falls back to the retrieval answer, which is plainer and still true.

The one thing none of them does is fail silently in a way that looks like success. A suppressed
send is logged. A dropped channel is logged once. A model that could not be reached says so in
the log and answers anyway.

---

## ADR-26: the assistant's model never sees more than retrieval found

`ModelResponder` wraps `GroundedResponder` rather than replacing it. Retrieval runs first and
decides what the answer is allowed to be about; the model is then handed those passages and told
they are the only material it may use.

Three consequences follow, and each is the point:

**When retrieval finds nothing, the model is not called.** A model asked about a portfolio it
cannot see will describe a plausible one, and a plausible fabrication about somebody's work is
the worst thing this feature could produce. "Nothing here matches that" is the correct answer and
is not improved by rephrasing.

**A failure falls back rather than erroring.** An unreachable model, a rate limit, an empty
completion - all return the retrieval answer. The visitor gets something plainer and still true.

**Proposals stay out of the model's hands.** SPEC 16.1's confirm step is a property of
`Conversation`: the aggregate refuses a proposal on a visitor's face outright, and the responder
has no way to mint one. A design where the model emitted the right JSON to trigger an
outward-facing action would put that safety back inside the prompt, which is exactly where it
cannot be relied on.
