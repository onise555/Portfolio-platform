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
