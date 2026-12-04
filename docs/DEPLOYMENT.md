# Deployment

Nothing in this repository has ever been hosted. It has been run the way a host would run it -
the image in `Dockerfile`, on the volumes in `docker-compose.yml`, in the Production environment,
against an empty database - and that run is where the readiness check was found answering 200 to
a schema that did not exist. This document is the plan for the first host, and the list of what
has to be true before it can happen.

Written after the fact-finding, not before it: every claim below about what the application
already does was checked against `src/Folio.Api/Program.cs` and `appsettings.json` rather than
remembered.

## 1. The one thing that blocks everything

**Migrations exist as of this document's second revision** - `InitialSchema`, twenty-one tables,
generated against SQLite through the design-time factory that was already in the repository.

What matters more is where they are *not* applied. The whole database bootstrap in `Program.cs`
sits inside `if (app.Environment.IsDevelopment())`, so outside Development the application creates
nothing, migrates nothing, and starts happily against a database that may not exist - failing on
the first query rather than at startup.

That is the right posture and it is easy to misread as an omission. Applying migrations from
application start means every instance races to apply them, a failed migration takes the process
down in a restart loop, and a rollback has no seam to roll back to. **Migrating is a deploy step,
not a startup side effect:**

```bash
dotnet ef database update --project src/Folio.Infrastructure
```

run once, against the target database, before the new image starts serving. `FOLIO_PROVIDER` and
`FOLIO_CONNECTION` are what the design-time factory reads.

The corollary is a startup that cannot tell a missing schema from a healthy one. `/healthz/ready`
answers that - it touches the database - which is why the deploy order below waits on it before
sending traffic.

## 2. Shape

One process, one database, one disk. Not because it is simple to write down, but because it is
what the workload is: a single portfolio, read far more often than written, with an owner who is
one person. Anything that scales horizontally would be scaling the wrong axis - the expensive
part is image bytes, and those are answered by the output cache and the proxy.

**One process is a requirement, not only a preference.** Three background services guard
themselves with an in-process semaphore, which is a promise about one process and says nothing
about two:

| Service | What a second instance does |
|---|---|
| `LinkRotChecker` | Sweeps the same links, so the owner is told twice about one dead link - and both instances insert the same `LinkChecks` row, where the unique index fails one of them and takes that sweep down with it |
| `ScheduledPublisher` | Loads the same due items and both try to publish them |
| `MediaVariantWorker` | Generates the same variants twice |

Only `OutboxDispatcher` is safe against a second instance, because duplicate *delivery* is the
worst failure in this system and it earns a database-level claim to prevent it - the pattern the
other three would need before this can run anywhere that keeps two copies alive at once. That
includes a rolling deploy: the procedure below is deliberately stop-then-start for this reason,
and swapping it for an overlapping one is a change to this constraint, not to the deploy script.

```
                    ┌────────────────────────────┐
   internet ────────▶  reverse proxy (TLS, gzip) │
                    └──────────────┬─────────────┘
                                   │ X-Forwarded-*
                    ┌──────────────▼─────────────┐
                    │  Folio.Api (Kestrel)       │
                    │  + Angular SSR, later      │
                    └───────┬───────────┬────────┘
                            │           │
                    ┌───────▼───┐  ┌────▼──────────┐
                    │ database  │  │ media volume  │
                    └───────────┘  └───────────────┘
```

`app.UseForwardedHeaders()` already runs first in the pipeline, and `ForwardedHeaders:KnownProxies`
is read from configuration with the defaults cleared - so the proxy's address must be listed there
or the forwarded headers are ignored, which is the safe failure rather than the convenient one.

**What the reverse proxy routes where.** The site (Angular SSR) and the API share one origin,
which is what lets the `SameSite=Strict` cookie reach the API at all. Two prefixes and five files
go to the API, everything else to the site:

| Path | Goes to | Note |
|---|---|---|
| `/api/` | API | everything the pages and the admin read and write, the share link's data included (`/api/v1/public/share/{token}`) |
| `/media/` | API | the bytes behind every picture |
| `/robots.txt` | API | as is; the `Host` header must be passed through, because the file names the sitemap by it |
| `/sitemap.xml`, `/video-sitemap.xml` | API, **rewritten to `/api/v1/public/portfolios/{slug}/…`** | where a crawler looks for them; `robots.txt` points at the first |
| `/llms.txt`, `/llms-full.txt` | API, **rewritten the same way** | where an agent looks for them (SPEC §22) |
| `/s/{token}` | **site** | the share link as sent: a page, rendered in the browser |

`{slug}` is the portfolio this deployment shows - `onise`, the site's `PORTFOLIO_SLUG`. The API
also still answers `/s/{token}` with JSON, for links sent before the page existed; the browser
never calls it, so the proxy sends that address to the site. The share data goes through `/api/`
like every other read, and the `/share-api` rewrite the first version needed is gone. The dev
proxy (`folio-app/proxy.conf.json`) carries the same rules.

The site's server render talks to the API directly on `FOLIO_API_ORIGIN` (default
`http://127.0.0.1:5133`) rather than through the proxy. The structured data it puts in the head
names URLs by the origin it asked on, so the render swaps that internal origin for the reader's.

The site renders only for the hosts it is told about: `NG_ALLOWED_HOSTS` (comma-separated; the
local compose file sets it) and `NG_TRUST_PROXY_HEADERS` for the forwarded host and scheme. A
`Host` it does not know is not refused today - the page falls back to rendering in the browser,
with no server-rendered head (no theme inlined, no JSON-LD) and the first paint flipping - and a
later Angular refuses it with a 400. So the proxy's host, or the public one if the proxy passes
`Host` through, is in that list before the first deploy.

## 3. Database

The application supports two providers today, selected by `Database:Provider`: `Sqlite` and
`SqlServer`.

**SQLite in production**, on a persistent volume, with WAL enabled. That is not a compromise here.
One writer, a few dozen work items, a few thousand reads a day: a network round trip to a database
server would be the slowest part of every request, and the operational cost of a second service
would buy nothing. The guardrail suite already runs against SQLite, so the provider that is tested
hardest is the one that ships.

What would change that decision: a second writer, or a hosting platform without a persistent disk.
Both are visible well before they arrive, and `Database:Provider` is one line.

## 4. Media

`Media:Root` is a directory and `LocalMediaStorage` writes to it, so media is a volume rather than
a service. Per ADR-9 the large things are not here at all: playable builds live on itch.io and
film lives on YouTube or Vimeo, reached through `GameFacet.PlayableUrl` and `FilmFacet.ExternalUrl`.
What is local is images and short clips, which is what `Media:MaxBytes` is sized for.
`Media:LibraryLimitMegabytes` (unset by default) caps what one library may hold: the admin's
Media screen shows it as "2.1 GB of 10 GB", and an upload, a large upload's start, a replaced
file or a registered one past it is refused with `media.library_full`.

The media volume and the database volume are the entire persistent state. Everything else in the
container is disposable.

## 5. Configuration and secrets

Nothing secret is in `appsettings.json` today, and nothing secret may be added to it. The values
that differ per environment:

| key | why it changes |
|---|---|
| `ConnectionStrings:Folio` | path or server |
| `Cors:Origins` | the real front-end origin, not localhost:4200 |
| `ForwardedHeaders:KnownProxies` | the proxy's address; empty means forwarded headers are ignored |
| `Media:Root` | the mounted volume |
| `Media:LibraryLimitMegabytes` | what one library may hold on this host's disk; unset, the disk is the only limit |
| `DataProtection:KeysPath` | a directory on the data volume for the keys that sign the sign-in cookie; unset, they live in the container and every redeploy signs everybody out |
| `Serilog:WriteTo` | file sink path on the volume, or stdout only if the platform collects it |
| `Turnstile:SecretKey`, `Turnstile:SiteKey` | the human check on the two public forms; both or neither - a secret without the site key refuses every form, and the preflight will not start |

Supplied as environment variables (`ConnectionStrings__Folio`), not as a checked-in file. The
cookie policy is already environment-aware - `CookieSecurePolicy.Always` outside Development - so
running without TLS in production breaks authentication rather than silently downgrading it.

## 6. Health

Already built, and they mean different things on purpose:

- `/healthz/live` - the process is up. Never touches the database. A restart policy watches this.
- `/healthz/ready` - the database answers. A load balancer watches this.
- `/health` - the full report, for a human.

A liveness probe that touched the database would restart a healthy process every time the database
hiccuped, which turns a brief outage into a crash loop.

## 7. Order of the first deploy

1. Choose the host. Everything above is host-agnostic; this is the one decision the repository
   cannot make for itself.
2. Provision two volumes: database and media.
3. Set the configuration keys above, plus the optional sections each integration reads. Every
   one of these is checked before use, and an unset section disables its feature rather than
   breaking the application:

   | Section | Enables | Unset behaviour |
   |---|---|---|
   | `Telegram:BotToken` | Telegram notifications | The channel is dropped from routing |
   | `Email:Host`, `Email:From` | Email, and the CV link | `send_cv` fails with a clear code |
   | `Sms:AccountSid` | SMS fallback | The channel is skipped |
   | `WebPush:PublicKey`, `PrivateKey` | Browser push | The channel is skipped |
   | `Cache:RedisConnection` | The L2 cache | Runs on the in-memory L1 alone |
   | `OpenTelemetry:Endpoint` | Traces and metrics | No instrumentation is registered at all |
   | `Passkeys:ServerDomain`, `Origins` | WebAuthn | Defaults to localhost, which will refuse a real origin |
   | `Model:ApiKey` | The generative assistant, feedback screening, CV reading, reply drafts | Retrieval-only answers; the queue is a person's; the CV is read by headings and dates; replies come from a template |
   | `Embeddings:ApiKey` | Semantic search behind `/search` and the assistant's retrieval | The SQL scan alone |
   | `Moderation:Automatic` | Screening every submission as it lands (needs `Model:ApiKey`) | Screening only on the owner's button |
   | `GitHub:Token` | Private repositories and a higher rate limit for repository drafts | Public repositories at the anonymous limit |
   | `Copilot:DigestDay`, `DigestHourUtc` | When the weekly digest is written | Monday, 07:00 UTC |
   | `Visits:*` | Engagement weights, threshold, rollup interval and retention | The defaults in SPEC 4.2 and ninety days |
   | `Features:*` | Feature flags | Every flag is off |

   **Mail DNS is not application configuration and has to be done separately.** SPEC 20 asks for
   SPF, DKIM and DMARC on the sending subdomain, moving `p=quarantine` to `p=reject` once the
   reports are clean. Without them the CV link lands in spam, and the whole `send_cv` path is
   dead however correct the code is.
4. Apply migrations against the target database, as its own step. The image carries a migration
   bundle - a standalone executable built at image time from the SQLite set - so this needs no SDK
   on the host and runs inside the container that is about to serve:

   ```
   docker compose exec api /app/migrate --connection "Data Source=/data/folio.db"
   ```

   Readiness answers 503 until this has run and 200 once it has, which is what step 7 waits on.
   Each provider owns its migrations (ADR-19), because a migration is provider-specific SQL and a
   shared set produced columns SQL Server refuses to index; on SQL Server, run the matching set
   from a machine with the SDK:

   ```
   dotnet ef database update      --project src/Folio.Migrations.SqlServer      --startup-project src/Folio.Api      --connection "<the production connection string>"
   ```

   Set `FOLIO_PROVIDER=SqlServer` in the environment when scaffolding a new migration, and add
   the matching one to `Folio.Migrations.Sqlite` in the same change — the guardrail suite fails
   when the two sets disagree.
5. Deploy behind the proxy with TLS, and put the proxy's address in `KnownProxies`.
6. Create the first account. `POST /api/v1/users` is deliberately anonymous and closes itself after
   the first account exists.
7. Verify `/healthz/ready`, then a full page fetch through the proxy - not against the container
   directly, because that skips exactly the forwarded-header path most likely to be wrong.
8. In Cloudflare, turn on the managed transform **Add visitor location headers** (Rules →
   Transform Rules → Managed Transforms). `CF-IPCountry` arrives without it; `CF-IPCity` does not,
   and the account screen's sessions ("Tbilisi · now") and the new-device notice name only the
   country until it is on. Nothing else reads either header for the owner, and no address is kept.

## 7a. The local host

Before a server, the whole shape runs on one machine in `deploy/local/`: the API image, the site
image (`folio-app/Dockerfile`, the server render and the browser bundle as one Node process),
and Caddy in front with TLS from its own local authority - nothing is installed into the machine's
trust store, so the browser warns once. The routing is section 2's table.

```
docker compose -f deploy/local/docker-compose.yml up -d --build
docker compose -f deploy/local/docker-compose.yml exec api /app/migrate --connection "Data Source=/data/folio.db"
```

Then `https://127.0.0.1:8443/admin` offers to set the site up (section 7, step 6). The address is
`127.0.0.1` and not `localhost` because the preflight refuses a localhost origin in Production, as
it should on a server; an address is not a domain, so passkeys cannot work here and passwords do.
Telegram and email switch on when `folio/secrets.local.env` exists - the integrations script writes
it in the key format the API reads. The database starts empty: the development and verify
databases are never read.

**Without Docker.** When Docker Desktop will not run (on this machine it fails to start on a
stale socket file under `%LOCALAPPDATA%\Docker\run` or `%LOCALAPPDATA%\docker-secrets-engine`
after an unclean shutdown; moving the folder aside lets it start), the same shape runs on the
machine's own runtimes, and was run that way on 2026-10-26:

```
dotnet ef database update --no-build --project folio/src/Folio.Migrations.Sqlite --startup-project folio/src/Folio.Api --connection "Data Source=<repo>/tools/verify/data/rehearsal/folio.db"
```

then the `folio-rehearsal-api` launch configuration (Production, that database, `KnownProxies`
127.0.0.1) and `folio-rehearsal` (`tools/verify/rehearsal.mjs`: the production build of the site
and a TLS proxy on `https://127.0.0.1:8444` with section 2's routing, certificate from `openssl`
in the same git-ignored folder). The preflight passes, the migrations build the schema,
`first-run.py` with `FOLIO_APP=https://127.0.0.1:8444` sets the site up over TLS, every response
carries HSTS, the CSP with its nonce and the other headers, and the page is rendered on the server.

The data-protection keys (`DataProtection:KeysPath`) are written unencrypted - the API logs "No
XML encryptor configured" at start. On one host that is the usual posture: the volume's
permissions are what protects them, and a backup holds them with the database. Encrypting them
at rest (a certificate, `ProtectKeysWithCertificate`) is a change to make once there is a secret
store to keep that certificate in.

## 8. Backups

The database file and the media directory, together, as one snapshot - restoring one without the
other gives a portfolio whose images are all missing or whose images belong to items that no
longer exist. Nightly, retained for a month, and restored somewhere else at least once before it
is ever needed, because a backup nobody has restored is a hypothesis.

## 9. Rollback

The application image rolls back by redeploying the previous tag. The database does not: a
migration that dropped a column cannot be undone by running an older image against it.

So migrations are additive by default. Adding a column is safe to roll back through; dropping one
happens in a later release, after the code that stopped using it has been running for a while.
This is the same discipline that lets the front end and the back end deploy separately, and it
costs one release of patience.

`ContentSnapshot` is not a substitute for any of this: it restores content the owner changed, not
schema the deploy changed.

## 10. What is still missing before this is a deployment rather than a plan

- **A host.** Section 7, step 1. This is now the only thing genuinely in the way.
- **One face from Google.** Geist and Geist Mono are served from `/fonts` (2026-10-26); Noto Sans
  Georgian still loads from Google Fonts, so a Georgian page asks a third party for its letters,
  and the CSP keeps `fonts.googleapis.com` and `fonts.gstatic.com` for it until it is self-hosted.
- **Telemetry has nowhere to go.** OpenTelemetry is wired and exports only when an OTLP endpoint
  is configured. Until one is, traces and metrics are produced and dropped.

### Closed since this list was written

Both were real when this document was first written, and reading a stale runbook is worse than
reading none — somebody plans around a hole that is no longer there, or trusts a protection that
is.

- **Share tokens are hashed at rest.** `ShareToken` holds a SHA-256 digest and nothing else; the
  plaintext exists once, on the way out of `ShareLink.Create`, and is never stored or logged. A
  database leak is no longer replayable.
- **CI is written, and has never run.** `.github/workflows/verify.yml` runs all four suites through both
  `dotnet test` and the runner, fails on a vulnerable package, fails when `docs/VERIFICATION.md`
  disagrees with the run, and uploads a TRX report. Warnings are deliberately not errors — the
  repository carries analyser suggestions that predate the pipeline, and failing on them would
  make the first honest run red for reasons unrelated to the push. Instead there is a ceiling:
  the number of distinct analyser rules firing is compared against `folio/analyzer-ceiling.txt`,
  so the count may fall and may not rise.
  `.github/workflows/restore-drill.yml` restores a backup into a fresh SQL Server weekly and
  reads a marker row back out, so recovery is tested rather than assumed. Neither workflow has
  executed on a runner: every push since September answers `startup_failure` under a synthetic
  workflow GitHub names `BuildFailed`, before either file is read, which is what a private
  repository with Actions disabled or over its spending limit looks like. The owner enables
  Actions for the repository (Settings → Actions → General) or raises the limit (Settings →
  Billing); nothing in the repository can change it (BUILD-PLAN C46).
