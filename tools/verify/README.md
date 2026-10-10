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

The rule the tools serve: a page is done when it is measured against its frame, not when it
looks close.
