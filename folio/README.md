# Folio (v3.0.2)

A composition-driven portfolio platform: **content is data, presentation is code**, and
accessibility rules are **type invariants** rather than lint warnings. Nine projects,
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

### Creating the first migration

```bash
dotnet tool install --global dotnet-ef        # once
dotnet ef migrations add Initial --project src/Folio.Infrastructure --startup-project src/Folio.Api
dotnet ef database update --project src/Folio.Infrastructure --startup-project src/Folio.Api
```

`FolioDbContextFactory` lets the tooling build the model without starting the API. Set
`FOLIO_PROVIDER=SqlServer` to generate SQL Server migrations instead of SQLite. Once a
migration exists, replace the development `EnsureCreated()` call in `Program.cs` with
`Database.Migrate()`.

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

1. **No CI beyond a laptop.** `.github/workflows/verify.yml` runs the four suites on push and
   fails when `docs/VERIFICATION.md` disagrees with the run, but it has never executed on a real
   runner. Until it does, "green" means green on one machine.

   The `X-Folio-Actor` development header also still exists, though this file said it would go
   once authentication landed. It produces no principal, so it cannot be used against a route
   that requires one - which is why the guardrail suite stopped using it - but it is a
   development-only path that outlived its reason.
2. **Portfolio revisions are not written.** Work items are snapshotted on publish and can be
   restored; portfolios are not. The aggregate supports both, and `PortfolioPublished` already
   fires - what is missing is the equivalent of `WorkItemContent`, which is harder because a
   portfolio's design lives partly outside the content a rollback should touch.
3. **No notification handlers yet.** The dispatcher runs and handlers subscribe for slug
   redirects and output-cache eviction. Email and Telegram are v2 — and the retry has no
   backoff until then, so it tolerates roughly fifty seconds of a downstream being away.
4. **No SSR front end yet.** The Angular app is at one route.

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
