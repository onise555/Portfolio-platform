# Quality tooling

The three techniques from SPEC 21 that are this repository's own to run. Each is a command, not a
description: a documented practice nobody can execute is a practice that does not exist.

---

## Mutation testing — do the domain tests actually check anything?

`dotnet test` answers "did the code do what the test said". It cannot answer "would the test have
noticed if the code were wrong", and that is the question worth asking of a suite this size. A
test that asserts nothing passes exactly as loudly as one that asserts everything.

Stryker changes the domain a mutation at a time — flipping a comparison, removing a call,
swapping a boundary — and re-runs the suite. A mutation the tests still pass is a mutation nobody
was watching.

```bash
dotnet stryker --config-file stryker-config.json
```

Install it first with `dotnet tool install -g dotnet-stryker`.

`stryker-config.json` scopes the run to `Folio.Domain` deliberately. The domain is where the
invariants live, it has no I/O to make a run slow or flaky, and it is the layer where a surviving
mutation means a rule is genuinely unguarded rather than merely covered by an integration test
somewhere else.

The break threshold is 60 percent. Not 100: some mutations are equivalent — a changed constant
that no behaviour depends on — and chasing those produces tests that assert implementation rather
than meaning.

`Ids.cs` is excluded. Mutating `Guid.NewGuid()` produces a different guid, which no test can or
should detect.

---

## Load — do the public routes hold up?

SPEC 8 sets the target: p95 under 300ms on the public routes. `k6/smoke.js` is a smoke load, not
a stress test — enough concurrent readers to catch an N+1 query or a missing index, finishing in
under a minute so it can sit in a pipeline.

```bash
k6 run k6/smoke.js
```

Start the API first, and point it somewhere else with `FOLIO_BASE` and `FOLIO_SLUG` if the
defaults do not match.

The thresholds are assertions, not output: k6 exits non-zero when p95 goes over budget or any
request fails, so this is a gate rather than a number to read and forget. It also checks that
every response carries `Server-Timing`, because a load test that cannot attribute a regression to
a layer only tells you that something got worse.

---

## Test data builders

`tests/Folio.TestKit/Builders.cs` holds the ObjectMother SPEC 21 asks for. The point is that a
test should read as a scenario:

```csharp
var work = Some.WorkItem().Published(clock).WithFilm(TimeSpan.FromMinutes(4)).Build();
```

rather than as a paragraph of construction that buries the one field the test is actually about.

Every builder produces a valid aggregate by default, so a test states only what it changes — and
a new required field breaks one builder rather than sixty tests.

---

## What is not here

**axe-core in Playwright** and the **deterministic animation mode** are frontend gates and land
with the frontend. **Fault injection with Testcontainers** needs a container runtime, which this
machine does not have; the one degradation path that mattered most — Redis failing while the site
keeps serving — is covered instead by `CacheTests`, which injects the failure directly rather
than by stopping a container.
