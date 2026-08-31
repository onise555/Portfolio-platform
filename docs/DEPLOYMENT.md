# Deployment

Nothing in this repository has ever been deployed. This document is the plan for the first time,
and the list of what has to be true before it can happen.

Written after the fact-finding, not before it: every claim below about what the application
already does was checked against `src/Folio.Api/Program.cs` and `appsettings.json` rather than
remembered.

## 1. The one thing that blocks everything

**There are no EF migrations.** The schema is built by `EnsureCreated()`, which can create a
database and cannot evolve one. `Program.cs` is already honest about this: outside Development it
refuses to start against an existing database rather than pretending it can update it.

That is the correct behaviour and it is also a hard stop. The first deploy cannot happen until
migrations exist, because the second deploy would have no way to add a column.

This is the first task, before hosting is chosen, because the migration baseline depends on the
provider and the provider is a decision made here.

## 2. Shape

One process, one database, one disk. Not because it is simple to write down, but because it is
what the workload is: a single portfolio, read far more often than written, with an owner who is
one person. Anything that scales horizontally would be scaling the wrong axis - the expensive
part is image bytes, and those are answered by the output cache and the proxy.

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
| `Serilog:WriteTo` | file sink path on the volume, or stdout only if the platform collects it |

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

1. Add EF migrations and delete the `EnsureCreated` path outside Development.
2. Choose the host. Everything above is host-agnostic; this is the one decision the repository
   cannot make for itself.
3. Provision two volumes: database and media.
4. Set the five configuration keys above.
5. Deploy behind the proxy with TLS, and put the proxy's address in `KnownProxies`.
6. Create the first account. `POST /api/users` is deliberately anonymous and closes itself after
   the first account exists.
7. Verify `/healthz/ready`, then a full page fetch through the proxy - not against the container
   directly, because that skips exactly the forwarded-header path most likely to be wrong.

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

- **Migrations.** Section 1.
- **A host.** Section 7, step 2.
- **Share tokens are stored in plaintext.** 256-bit random bearer credentials, so guessing is
  infeasible, but a database leak would be replayable. Storing a hash and showing the plaintext
  once, at creation, is the fix.
- **No CI.** `run-tests.ps1` and `run-tests.sh` are the whole verification story and they run on
  a laptop. They should run on push, and they already write `docs/VERIFICATION.md` from a green
  run, so the artefact is ready before the pipeline is.
- **No SSR front end.** The Angular app is at one route, so what deploys today is the API and the
  OpenAPI page.
