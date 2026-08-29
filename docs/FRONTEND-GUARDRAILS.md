# Guardrails

The backend has 493 checks across four suites. The front end had none, and the gap between the
two had none either. These close both.

## Four layers

```powershell
npm run check:architecture   # rules the compiler cannot enforce
npm run check:contract       # the API's shape versus the committed types
npm run test:a11y            # axe, server-rendered output, keyboard
npx @lhci/cli autorun        # LCP, CLS, accessibility and SEO budgets
```

`npm run check` runs the first three. CI runs all four.

## What the architecture rules catch

Nine rules, each one a mistake that compiles cleanly:

- the design library importing from the application, in either direction
- a library component reaching for the API — which would make it unusable in the admin preview,
  the entire reason the library exists
- deep imports past `public-api.ts`, which is how a boundary quietly stops being one
- `HttpClient` outside `core/api` and the composition root
- a component collapsing loading and error into one null — the bug that made a dead API look
  like a slow one
- literal colours in component styles, which would survive a theme change and nothing else would
- a component without `OnPush`, which under zoneless change detection is a bug waiting for a
  template that reads a plain field

The first run failed two of its own rules: one flagged the composition root, and one read a
comment *explaining* the two-state bug as the bug itself. Both were fixed in the checker, not in
the code. A rule that reads prose as code is worse than no rule.

## Why the contract check matters most

The widest gap in this system is not inside either half. The backend can rename a DTO field with
every one of its 493 checks still green, and the front end will keep compiling against a shape
that no longer exists — nothing fails until a visitor sees `undefined`.

```powershell
npm run check:contract    # fails if the API has moved
npm run api:types         # accept the new shape, then fix what stops compiling
```

Types are generated from `/swagger/v1/swagger.json`, never transcribed.

## Setup

```powershell
npm i -D @playwright/test @axe-core/playwright openapi-typescript
npx playwright install chromium
```

## What is still not covered

Honest list, so it stays a decision rather than an oversight:

- **Visual regression.** Nothing notices if the layout breaks but stays accessible.
- **Load.** Never measured, on either side.
- **Mutation testing.** 493 green checks do not prove the checks catch anything;
  `dotnet stryker` is the only honest answer and has never been run.
