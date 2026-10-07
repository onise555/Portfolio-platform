# Round 3 — nothing the backend can do that the front cannot reach, nothing the front needs that the backend lacks

The owner's rule after round 2: no endpoint (GET, POST, PUT or DELETE), no method and no
feature may exist on one side and be missing on the other. Round 2 took the admin to every
owner route; this round closes what an audit of the whole contract still found, on both sides.

## How it was audited (2026-10-05)

- **Routes.** Every operation in `docs/api-surface.txt` against every URL the frontend builds.
  Not reached by the site: `/cv`, `/search`, `/threads`, `/threads/{slug}`, `/pages/{slug}` -
  the pages are not built. The admin reaches every owner route.
- **Parameters.** Every query parameter in the generated contract (`schema.ts` `operations`)
  against what the frontend sends. `?lang=` is never sent by the public site: a Georgian
  translation can be written in the admin and no reader can ever see it.
- **Fields.** Every field of every public read (`FIELD-COVERAGE.md`) and of every owner read
  against the code that reads it. The admin reads nearly all of its fields; the public site
  leaves out the film facet's video, the storyboard panel's shot details, the provenance steps,
  the system notes' snippets and clips, and 41 of the 77 composition-spec fields.
- **Head and mechanics rows.** `FIELD-COVERAGE.md` says the theme is loaded by `themeId` and
  hreflang alternates are written per translation. Neither is: the owner's theme reaches the
  admin's preview and never the site.
- **Backend gaps.** `docs/UI-PLAN.md` §8 (round 1's list), the round 2 list at the end of
  `ROUND2.md`, and what the audit above needed.

## Backend

1. **Public URLs in the site's shape.** The sitemap, JSON-LD, llms files, search hits, the
   assistant's citations and IndexNow name `/p/{portfolio}/{piece}`; the site serves
   `/work/{piece}`, `/threads/{slug}`, `/{pageSlug}`. One place decides the shape.
2. **Owner reads that do not exist.** List and read pages and threads with drafts (a page read
   with an ETag, so `If-Match` stops being `*`); read the translations of the portfolio, a piece,
   a page and a thread.
3. **Enums nobody lists.** One read of every enum the contract uses, so the admin stops copying
   them by hand.
4. **Fields the DTOs drop.** `WorkItemSummaryDto.scheduledPublishAt`; `FeedbackAdminDto`
   publication and moderation times, the piece's title, withdrawn told apart from rejected;
   `ShareLinkDto` its filter, update carrying the private note, views naming the piece;
   `TechnologyDto` slug; `ToolDto` slug, icon and site; `UserDto` lock state; `CurrentUserDto`
   role and two-factor state.
5. **Behaviour.**
   - Enrolling two-factor checks a code against the secret. Without it, one mistyped secret
     locks the owner out.
   - A section's layout, motion and style can be cleared.
   - A preset can be applied to a section.
   - Old slugs redirect for pages and threads, as they do for pieces.
   - The public site reads the site settings it should honour: favicon, robots policy and
     canonical host.
   - Quiet hours hold a notice instead of dropping it.
   - A conversation keeps its citations per turn.
   - The public portfolio says whether the visitor assistant is on.
6. **Filters.**
   - The owner's work list by state and by words.
   - The media library by words.
   - Feedback by kind.
   - Visit sessions paged past the first fifty.

## Public site

7. **The owner's theme**, fetched by `themeId` and inlined by the server render so the first
   paint is already in it.
8. **Languages.** Read with `?lang=`, switched by a control, carried in the address, with
   `<html lang>` and hreflang alternates written by the server.
9. **The pages not built.** Throughlines (`/threads`, `/threads/{slug}`), the owner's pages
   (`/{pageSlug}`), the CV (`/cv`, lens and focus, a print stylesheet, "Print CV" from About),
   search as a ⌘K overlay on every page, and the colophon (`/architecture`).
10. **The case study, whole.** The film itself (video and poster), storyboard panels with shot
    number, slugline, dialogue, camera note, lens and the delivered shot, provenance steps (the
    prompt, negative prompt, seed, references, output, notes - where the owner made them
    public), system notes with their snippet, source and clip, the game's render pipeline,
    inputs and systems, credits' attribution, the repository's last commit, related pieces
    marked when they cross a discipline.
11. **The composition engine, whole.** The style steps and roles, grid gap and flow, carousel
    options, motion tracks with keyframes, easing, stagger and the reduced-motion fallback,
    sticky offset, responsive overrides, a block's full bleed and overrides, a piece's custom
    layout.

## Admin

12. **Every new read, field, filter and behaviour above** reaches its screen: pages and threads
    from the owner reads (with the ETag), the enums from the API, the filters, the new DTO
    fields, applying a preset, the two-factor code step, existing translations shown.

## Done when

The audit scripts above find nothing missing on either side, `tsc` and `ngc` are clean,
`run-tests.sh` is green, every admin and public route opens on a seeded verification database,
and this file says what landed.

## What landed

**Backend** (commit `da2be28`, then this round's last commit):

- Public URLs in the site's shape from one place, `PublicPaths`: sitemap, JSON-LD, llms files,
  search hits, the assistant's citations and IndexNow name `/work/{piece}`, `/threads/{slug}`
  and `/{pageSlug}`.
- Owner reads: pages and throughlines with drafts, a page with its ETag, the translations of the
  profile, a piece, a page and a throughline, `/users/me`, `/public/enums`, `/public/.../site`.
- Fields: scheduled publication on the owner's list; feedback's publication and moderation
  times, moderator, piece title and withdrawal; a share link's filter and private note and each
  view's piece; taxonomy slugs, icons and sites; a user's lock; a case study's, page's and
  throughline's served language and translations.
- Behaviour: enrolling two-factor checks a code; a section part can be cleared and a preset
  applied (both under the portfolio's If-Match); old page and throughline addresses redirect, and
  a move back undoes the first rather than looping; quiet hours hold a notice through the outbox;
  a conversation keeps its citations per turn; the visitor assistant has an owner's switch.
- Filters: work by state and words, media by words, feedback by kind, sessions paged with
  `before`; the public list, its cursor and related pieces read their cards in `?lang=`.
- Composition: card specs, grid span rules, the carousel's wheel behaviour and scene lights
  reach the API.

**Public site:**

- The owner's theme is inlined into the head of the server render (`ThemeApplier.inline`).
- Languages: `?lang=` on every translated read, kept across in-site links by a route guard,
  switched by `folio-language-switch`; `<html lang>`, the canonical link and an hreflang
  alternate per language the page really exists in, written by the server.
- The head honours the site settings: favicon, og:site_name, default title, description and
  image, robots policy and the indexing switch, canonical host. The assistant launcher honours
  its switch and keeps each answer's citations.
- New pages: `/threads`, `/threads/{slug}`, `/{pageSlug}` (handing a miss to the redirect-aware
  404), `/cv` with lens, focus and a print stylesheet, `/architecture`; search as a ⌘K overlay.
- The case study split into the components the coverage map names: `folio-block-host` and the
  eight block components, `folio-facet-panel` and one component per facet, `folio-storyboard`
  (paged panels, shot details, the delivered shot), `folio-systems` (snippet, source, clip),
  `folio-play-panel`, `folio-facet-gallery`, `folio-facet-provenance` (steps, prompts where
  public, references, output), the film itself as the opening stage, `folio-related`, `folio-pager`.
- The composition engine whole: `CompositionStyles` turns a section's or block's layout, style
  and card spec into a scoped stylesheet (all nine primitives, span rules, responsive overrides,
  style steps and colour roles, the card's shell, frame, slots and sizing), and `folioMotion`
  plays a motion spec (merged tracks, keyframe easing including springs, all seven triggers,
  scroll binding with pin and snap, stagger, the reduced-motion fallback). Blocks carry their
  variant, full bleed, emphasis, overrides, motion and lens; a piece's custom layout lays them out.

**Admin:** pages and throughlines from their owner reads, a page saved with its ETag; the
translations screen reads what is written from each item's translations route; every select
offers the domain's enum values from `/public/enums`; work filters by state, words and kind with
paging and the scheduled date; media by words and kind; feedback by kind on the server, with its
new fields; share links edit the private note and show the filter and each view's piece;
taxonomy shows slugs, marks and sites; users show a sign-in lock; the account panels read
`/users/me` (two-factor state, stored preferences) and enrolment sends the code; the sections
editor carries the card spec, removes a saved part and applies a preset; site settings switch
the assistant; visit sessions page back past the first fifty; the owner's transcript keeps
citations per answer.

**Verified:** all four suites green; `tsc` and `ng build` clean; every operation in
`docs/api-surface.txt` has a caller (the machine files are reached through the proxy, and the
legacy `/s/{token}` JSON has none by design). The audit's second pass, resolving URL helpers,
found one the first had passed over - connecting Telegram by chat id - and the notifications
screen now offers it beside the deep link; the coverage map's
51 components are all built and read every field they are given; every admin route and every
public route opened on a seeded verification database, with Georgian translations and a theme
added to exercise them.

## The third pass (2026-10-07)

The first two passes asked whether every operation has a caller and every public field a home.
This one asked the two questions they did not: whether every field of every request body is
written by something a person can operate, and whether every field an owner read returns is shown.
A script followed each operation from its URL to the method that sends it and to every file that
calls that method; what it flagged was then read by hand, because a spec edited as JSON in a box
names none of its fields in code. The running site was driven through each answer.

What it found, and what changed:

- **A block's design had no editor.** `BlockStyleDto` - width, emphasis, full bleed, motion,
  overrides, lens - reached the contract and the case study renders all of it, but neither block
  editor could set any of it. `folio-block-design` is now under every block in both, the case
  study's and a page's (its translation included): the width, the emphasis and full bleed as
  controls, the lens as who it is shown to, motion and overrides as JSON in the composition
  schema's shapes.
- **The case study's block editor lagged the page's:** a diagram's source, "the reader can step
  through it" and a code block's line-by-line reveal were editable on a page and not on a piece.
- **The two public forms never sent the form guard's fields.** No honeypot, no opening time, no
  Turnstile token: switching the human check on would have refused every message and CV request.
  Both forms now carry all three, and `PublicSiteDto.turnstileSiteKey` gives the page the public
  key to render the widget with (`Turnstile:SiteKey`; the preflight refuses a secret without it).
  The timing check no longer reads a visitor's fast clock as a bot.
- **A note the reader did not let me quote was refused.** The form sent the kind `Note`, which the
  API does not know; it sends `PrivateNote`.
- **An account with no password could not set one.** The API sets a first password without the
  current one; the form asked for it regardless. It now asks only when `hasPassword` says so.
- **The audience lens was read from nowhere but a share link.** `?lens=` now sets it and the
  browser remembers it, as CLAUDE.md always said; still no visible switch (FRONTEND-DESIGN §7).
  Without it a block shown to engineers alone reached nobody.
- **A plain link reloaded the site and dropped `?lang=`.** The design library's cards and the
  Orbit wheel render `<a href>`; the shell now follows those through the router, so the language
  guard carries the language and nothing reloads.
- **Search did not know disciplines:** "unity" found nothing, though a jam game is filed under it.
  It does now, and the empty-result line names what is searched.
- **Four owner fields were never shown:** an outbox message's id, a visit's tab id, and when a
  day of visits was counted. (A page's `pageSize`, a portfolio's `ownerId` and the export file's
  fields are mechanics or travel in the file, and are not on screen.)

**Verified:** all four suites green (3761 checks); both format gates clean; 62 analyser rules
against a ceiling of 62; `tsc` and the production `ng build` clean; every admin and public route
opened on a seeded database; each fix driven in the browser - a block saved as Wide for recruiters
and hidden under `?lens=Engineer`, a Georgian reader's card click landing on `?lang=ka` without a
reload, a note sent unticked, "unity" finding Lantern Run, and the Turnstile widget drawn (and
the send held back until it answers) when the API was started with Cloudflare's test keys.
