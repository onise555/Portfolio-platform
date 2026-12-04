# Verification tools

How the live app is held to the v13 design sheet (`docs/design/template.html`) and checked for
anything broken. Every tool drives its own headless Chrome through `cdp.py` (a small stdlib
DevTools client) and works on a **verify** instance only - never the owner's database:

- `folio-api-verify` - the API on http://localhost:5133 over a scratch database seeded with
  `node folio/scripts/seed-dev.mjs` (seed owner `onise@example.com`, password in that script);
- `folio-app` - the Angular dev server on http://localhost:4200;
- `folio-mock` - the design sheet served on http://localhost:8768.

The launch configurations live in the repository's `.claude/launch.json`; the verify instance's
database, media and the design-sheet copy are in `data/` (git-ignored), and `folio-mail-sink` and
`folio-telegram-stub` catch what it sends in `mailbox/` and `telegram/`. Stop the API before
`folio/run-tests.ps1` (the DLLs are locked while it runs) and never edit sources while the
Guardrails run - they read the source tree. Each tool below takes its own Chrome port; an ad-hoc
script should take one of its own too (9390 and up), or a leftover Chrome blocks the next tool.

Run from this folder with `py -3` (Windows). Output goes to `shots/` and `audits/` here, both
ignored by git.

| Tool | What it answers |
|---|---|
| `frameshot.py "<caption>" out.jpg [dark]` | One sheet frame, by its caption, as a picture |
| `pair.py "<caption>" /route out.jpg [width] [--login] [--h N] [--theme dark]` | The sheet frame beside the live page at the same width |
| `elements.py [light\|dark]` | Every control state of the sheet's "every state" frame (button, secondary, chip, field, icon button, tile, link) against the live elements, with hover/pressed/focus forced through CDP - prints what differs |
| `cards.py [light\|dark]` | The sheet's "cards, every style" frame against the live cards, part by part |
| `materials.py` | Buttons, chips and fields as computed styles, sheet against live |
| `sweep-elements.py` | Every control on every public page, both themes, 1280 and 390: off-canon sizes and local overrides of the global classes |
| `sweep.py [widths]` | Layout audit of every route (overflow, overlap, off-centre, small targets) via `live-audit.js` |
| `func.py` | Does everything work: every route signed in - console errors, 4xx/5xx, buttons nothing listens to, internal links that land on the not-found page -> `audits/func.md` |
| `role-accounts.mjs` then `func-roles.py` | The admin walked as a test Owner and a test Collaborator (accounts made on the verify API; generated passwords kept in `audits/role-accounts.json`, never printed) -> `audits/roles.md` |
| `auth-states.py state:width:theme ...` | The signed-out screens in each state (code, recovery, refused, forgot, reset) |
| `element.py /route "selector" out.png [width] [--login] [--theme dark]` | One element of the live app as a picture - a panel checked without the page around it |
| `email-flow.py` | The address confirmation walked in a browser: Account & security asks, the mail sink catches the link, it is opened, the box says Verified |
| `flows.py [name ...]` | The things a person does, end to end, through `ui.py` (find by words, fill by label): sign-in, forgotten password, two-factor with real codes, a passkey on a virtual authenticator, a new device, a piece from nothing to the site and gone, a share link, a reference from a piece, the CV by email, users (suspend, reactivate, delete), a test on every channel, Ctrl K, taxonomy, a page, a photo -> `audits/flows.md`. Each makes what it needs and removes it |
| `click.py [--shard i/n] [--width w] [--only /a,/b]` | Every control on every route pressed: what happened, console errors, failed requests, CSP refusals, a press that lands on something else -> `audits/click-<w>-<i>of<n>.md` |
| `api-sweep.py [--only text]` | Every route of the OpenAPI document as anonymous, administrator, a throwaway Owner, a Collaborator and a stranger, with valid and hostile bodies: no 5xx, every refusal coded and catalogued, roles as docs/ROLES.md says -> `audits/api-sweep.md` |
| `composition.py [case ...]` | The composition engine end to end: each case gives a section a design through the owner API (every layout primitive with its options, the five card shells and their slots, a style, a motion and its reduced-motion fallback, a responsive change, a narrowed Work band, light and dark) and a visitor's browser measures what Home or About drew at 375/820/1280 - columns, controls, snap, drift, depth, frames, slots, animations, nothing sideways, nothing collapsed, a quiet console; one case drives the Layout screen's own form to "Save order" and back to "None" -> `audits/composition.md`, pictures in `audits/composition/`. The sections are put back part for part, after a case that broke too; a backup left by a run that died is put back before the next run starts (`--restore` does it on its own) |
| `demo-ilia.mjs`, `demo-site.mjs` | A second owner on the verify instance: `ilia`, a member of Legion Studio, with the studio's six pieces (texts in Georgian and English, covers and portrait fetched from legionstudio.ge at run time), its night theme (Space Grotesk over Inter, one lime accent) and a grid of outlined cards - all through the owner API, nothing in the site knows the name. The account's generated password is kept in `audits/demo-accounts.json`, never printed; a second run adds only what is missing. The `folio-app-ilia` launch configuration serves it on `http://localhost:4201` (`demo-site.mjs` sets `FOLIO_PORTFOLIO`) |
| `first-run.py` | The very first visit, on an empty instance (`folio-api-empty`, data in `data-empty/`, git-ignored; delete it to start again): sign-in offers setup, the first account is made and signed in, "Create your portfolio" pressed the moment it appears, the portfolio made, and setup gone for good -> `audits/first-run.md`. Refuses an instance that already has an account |
| `rehearsal.mjs` | The production rehearsal without Docker (DEPLOYMENT.md 7a): the site's production build and a TLS proxy with the Caddyfile's routing on `https://127.0.0.1:8444`, beside the `folio-rehearsal-api` launch configuration (Production, an empty database in `data/rehearsal/` migrated by `dotnet ef`). `FOLIO_APP=https://127.0.0.1:8444` points `ui.py`'s flows (`first-run.py` among them) at it; Chrome accepts its certificate for that address only |
| `contract.py` | Static: every typed call in folio-app against the success response its route declares in `core/api/schema.ts` (an id read as an object, a 204 read as a value, a route that does not exist) -> `audits/contract.md` |
| `csp.py [base]` | The content security policy against every page in the build it ships as (`http://localhost:4300`, the production build behind one origin): anything refused, the stylesheet stuck at print -> `audits/csp.md` |
| `shifts.py [path ...]` | What moves on a phone (perf.py's throttled phone, cold): every layout shift behind a page's CLS with the elements it moved, from where to where, and the element that was the largest paint. `FOLIO_APP` picks the build (default `http://localhost:4300`) -> printed |
| `tbt.py [path ...] [--runs N] [--maps DIR] [--top N]` | What holds a phone's main thread (perf.py's throttled phone, cold, traced): TBT as Lighthouse counts it, every long task after first paint split into script, compiling, style, layout and paint, and by source file and function. `--maps` names a build's `browser` folder with its source maps (`npx ng build --source-map --output-path <scratch>`, served by `FOLIO_DIST=<scratch> node tools/verify/live.mjs` - never the folder a tunnel shows); `TBT_LINES=1` gives file:line, `TBT_FOCUS=<file>` the frames under one file, `TBT_OUTER=n` the n outermost frames instead. `FOLIO_APP` picks the build (default `https://127.0.0.1:8446`, the live build) -> printed |
| `deep-sweep.py [--themes] [--widths] [--paths]` then `deep-groups.py [tag]` | The finer audit (`deep-audit.js`) on every route, both themes, three widths - hit areas, contrast, spills, cuts, Georgian typography, widows - grouped by the element they are on, worst first -> `audits/deep-groups.md` |
| `leftovers.py [--remove]` | What a tool that died part-way left on the verify instance, found by the names tools give things |

A dev-server rebuild reloads every page it serves: do not build or edit the app while a sweep
runs, or the sweep stops with "Inspected target navigated or closed".

The rule the tools serve: a page is done when it is measured against its frame, not when it
looks close.
