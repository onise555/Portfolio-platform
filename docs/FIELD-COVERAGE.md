# Field coverage — where every public field is shown

Every property the contract exposes on a public `GET` route, and the component that renders it.
Generated once from the OpenAPI document; kept by hand; held to the contract by the guardrail
`OpenApiSnapshotRules.EveryPublicFieldHasAHome`, which fails when a field appears in the contract
and not here, or here and not in the contract.

This is FRONTEND-DESIGN §18 control 1 made concrete. The mock-up that preceded it showed about
twenty-five of these fields; the number below is what a visitor can actually be shown.

Four destinations:

- **a page › a component** — the field is rendered as content, there.
- **spec** — a rendering instruction (layout, motion, style, lens). Honoured by the host that
  applies it; never displayed as text.
- **head** — written into `<head>` by `folio-seo`, not into the page.
- **mechanics** — identity, routing or paging. Consumed by code, shown to nobody.

**635 fields** on **98 schemas** from **33 public GET routes**: 438 shown, 109 spec, 25 head, 63 mechanics.

| Schema | Fields | Where |
|---|---|---|
| `PortfolioPublicDto` | `fullName`, `headline`, `location`, `availability`, `availabilityNote`, `avatarId` | Home › `folio-hero` |
| `PortfolioPublicDto` | `language`, `translations` | head — `folio-seo` writes `<html lang>` from the language served and an hreflang alternate per translation |
| `PortfolioPublicDto` | `feedbackPolicy` | Contact › `folio-contact-forms` — the policy that shapes the note form |
| `PortfolioPublicDto` | `responseTime` | Contact › `folio-contact` — "Answers in" among the facts, in the language served; absent when the owner promises nothing |
| `FeedbackPolicyDto` | `acceptsFeedback`, `requiresApproval`, `allowsAnonymous`, `requiresRating` | Contact › `folio-contact-forms` — the form is removed, the name made optional, a rating asked for, and "after approval" said, as the policy says |
| `PortfolioPublicDto` | `bio` | About › `folio-about-section` (Home shows the first paragraph) |
| `PortfolioPublicDto` | `sections` | Home, About › `folio-section-host` — the order and visibility of every section |
| `PortfolioPublicDto` | `showcase` | Home › `folio-work-section` — which items the teaser shows |
| `PortfolioPublicDto` | `skills` | About › `folio-skills-section` (Home teases the top tier) |
| `PortfolioPublicDto` | `languages` | About › `folio-languages-section` |
| `PortfolioPublicDto` | `certificates` | About › `folio-certificates-section` |
| `PortfolioPublicDto` | `experience` | About › `folio-experience-section` |
| `PortfolioPublicDto` | `education` | About › `folio-education-section` |
| `PortfolioPublicDto` | `contact` | Contact › `folio-contact-section`; footer |
| `PortfolioPublicDto` | `professions` | `folio-site` — the faces of the portfolio; the default is what Home shows; `folio-profession-switch` lists them |
| `ProfessionDto` | `title`, `headline` | Home › `folio-profession-switch`, `folio-hero` — the faces as the switch under the name, and the chosen face's line under it |
| `ProfessionDto` | `slug` | `folio-profession-switch` — the address of a face, `?as=fullstack`; share links name it |
| `ProfessionDto` | `disciplineIds` | `folio-site` — which disciplines this face shows, the leading one first; every section filters by it |
| `ProfessionDto` | `isDefault` | `folio-site` — the face Home shows to a visitor who chose nothing |
| `ProfessionDto` | `shortLabel` | the header's face switch, once it reads it — what it says when the title does not fit |
| `ProfessionDto` | `lens` | spec — the audience the face speaks to, which the site applies as its lens instead of guessing from the title |
| `ProfessionDto` | `bio` | About › `folio-about-section`, `folio-site` — the face's own About, in the language served; where a face has none, the profile's bio stands |
| `PortfolioPublicDto` | `seo` | head — `<title>`, description, og:image on every page |
| `PortfolioPublicDto` | `defaultLocale` | head — `<html lang>` |
| `PortfolioPublicDto` | `media` | `folio-media` — the resolved assets behind `avatarId`, the certificates' `imageId` and `seo.ogImageId`; a renderer builds a map by id |
| `PortfolioPublicDto` | `themeId` | mechanics — the theme loader fetches the palette by id |
| `PortfolioPublicDto` | `id`, `slug` | mechanics — routing key and identity |
| `SectionDto` | `kind`, `order`, `isVisible`, `key`, `faces` | `folio-section-host` — dispatch, order, visibility (the face being read), anchor |
| `SectionDto` | `title` | every section component — the heading |
| `SectionDto` | `filter` | `folio-work-section` — the query the section runs |
| `SectionDto` | `layout`, `motion`, `style`, `lens`, `card` | spec — applied by `folio-section-host` |
| `WorkFilterDto` | `facets`, `disciplineIds`, `tagIds` | `folio-work-section` — the facets, disciplines and tags the section asks `/work` for |
| `SkillDto` | `technologyName`, `tier`, `level`, `note` | About › `folio-skills-section` — name, tier, level, note |
| `SkillDto` | `evidence` | mechanics — the work ids the skill cites; `evidenceWork` is their resolved form |
| `SkillDto` | `evidenceWork` | About › `folio-skills-section` — "Proved in Signal Loss, Folio", as links |
| `WorkRefDto` | `title`, `slug` | `folio-skills-section` — one evidence link |
| `WorkRefDto` | `id` | mechanics — identity |
| `SkillDto` | `disciplineIds` | About › `folio-skills-section` — the lens decides order and emphasis |
| `SkillDto` | `technologyId` | mechanics — identity |
| `LanguageDto` | `name`, `proficiency` | About › `folio-languages-section`; CV |
| `CertificateDto` | `title`, `issuer`, `issuedOn`, `credentialUrl`, `imageId` | About › `folio-certificates-section` — title, issuer, date, the credential link, the thumbnail |
| `CertificateDto` | `disciplineIds` | About › `folio-certificates-section` — the lens decides order |
| `CertificateDto` | `credentialId` | About › `folio-certificates-section` — the issuer's number beside the issuer |
| `ExperienceDto` | `role`, `company`, `start`, `end`, `type`, `summary`, `highlights`, `companyUrl` | About › `folio-experience-section` — timeline rows |
| `ExperienceDto` | `disciplineIds` | About › `folio-experience-section` — the lens decides order |
| `ExperienceDto` | `logoId` | About › `folio-experience-section` — the company's mark on the tile, else its initial |
| `ExperienceDto` | `location`, `technologyIds` | About › `folio-experience-section` — the place after the kind of job; the tools as tags under the row |
| `EducationDto` | `institution`, `program`, `start`, `end`, `description` | About › `folio-education-section` |
| `EducationDto` | `disciplineIds` | About › `folio-education-section` — the lens decides order |
| `EducationDto` | `logoId` | About › `folio-education-section` — the school's mark on the tile, else its initial |
| `ContactDto` | `email`, `phone`, `bookingUrl`, `socials` | Contact › `folio-contact-section`; `folio-footer` |
| `SocialLinkDto` | `kind`, `label`, `url` | `folio-contact-section`, `folio-footer`, CV — kind picks the icon |
| `SeoDto` | `metaTitle`, `metaDescription`, `ogImageId` | head — `folio-seo` writes title, description, og:image |
| `WorkItemSummaryDto` | `title`, `summary`, `slug`, `facets`, `coverImage`, `publishedAt`, `start`, `end`, `primaryLanguage` | Work, Home › `folio-work-index`, `folio-work-section` — each hands the card its title, summary, link, kind, cover, date and `lang` |
| `WorkItemSummaryDto` | `disciplineIds` | Work › `folio-work-index` — filter chips and the lens |
| `WorkItemSummaryDto` | `tagIds` | Work › `folio-work-index` — the tag chips, and the tag a card is filed under |
| `WorkItemSummaryDto` | `facts` | Work, Home › `folio-work-index`, `folio-work-section` — the card's meta line: up to three facts the server chose from the facets ("Unity 6 · Web, Windows · 15 minutes") |
| `WorkItemSummaryDto` | `id`, `coverImageId`, `state`, `deletedAt`, `scheduledPublishAt` | mechanics — identity; state is always Published on a public route; deletedAt and scheduledPublishAt are never set there |
| `WorkItemSummaryDtoPage` | `items`, `totalCount`, `pageNumber`, `pageSize`, `totalPages`, `hasNext`, `hasPrevious` | Work › `folio-pager` |
| `WorkItemSummaryDtoCursorPage` | `items`, `nextCursor` | mechanics — the cursor continuation; the index pages by number and does not use this route yet |
| `CoverImageDto` | `url`, `altText`, `width`, `height`, `placeholder` | `folio-cover` — src, alt, aspect, blur-up placeholder |
| `CoverImageDto` | `id`, `storageKey` | mechanics — identity; url is derived from storageKey |
| `WorkItemSummaryDto` | `leadMedia` | Home › the hero and the work rows, once they read it — a film's clip with its poster, else the image |
| `LeadMediaDto` | `kind`, `media`, `poster` | Home › the hero, once it reads it — Video plays `media` over `poster`; Image shows `media` |
| `CoverImageDto` | `variants` | the cover's `srcset`, once the card reads it — the renditions in the shape `MediaVariantRefDto` already has, so a phone stops loading the original |
| `WorkItemDto` | `title`, `summary`, `start`, `end`, `publishedAt`, `primaryLanguage`, `tagIds`, `awards` | Case study › `folio-case-study` — title, summary, period, published date, language, tags, awards |
| `WorkItemDto` | `coverImageId` | Case study › `folio-case-study` — the cover as the opening image |
| `WorkItemDto` | `facets` | Case study › `folio-facet-panel` |
| `WorkItemDto` | `blocks` | Case study › `folio-block-host` |
| `WorkItemDto` | `disciplineIds` | Case study — the lens decides which facet leads |
| `WorkItemDto` | `media` | `folio-media` — the resolved assets behind every media id the item mentions: cover, og:image, blocks, facets |
| `WorkItemDto` | `seo` | head — `folio-seo` |
| `WorkItemDto` | `language`, `translations` | head — `folio-seo` writes `<html lang>` from the language the title is in and an hreflang alternate per translation the piece has |
| `WorkItemDto` | `customLayout` | spec — applied by `folio-block-host` |
| `WorkItemDto` | `id`, `portfolioId`, `slug`, `state`, `scheduledPublishAt` | mechanics — identity, routing; state is Published on a public route; scheduledPublishAt is null there |
| `WorkItemDto` | `readyAt`, `readyById` | mechanics — a draft handed over to the owner (docs/ROLES.md); the owner's read only, null on every public route |
| `AwardDto` | `title`, `issuer`, `receivedOn`, `note`, `url` | Case study › `folio-case-study` — the awards this work received |
| `PortfolioAwardDto` | `title`, `issuer`, `receivedOn`, `note`, `url`, `workTitle`, `workSlug` | About › `folio-awards-section` — every award, newest first, "for {workTitle} →" when it names a piece; the owner's own awards name none |
| `PortfolioAwardDto` | `workItemId` | mechanics — identity of the work it links to; null for the owner's own |
| `FacetDto` | `type`, `code`, `game`, `film`, `sequence`, `gallery`, `design`, `provenance` | Case study › `folio-facet-panel` — type picks the panel |
| `FacetDto` | `boards` | Case study › `folio-facet-boards` — the piece's folders of pictures, each a tab |
| `CodeFacetDto` | `technologyIds`, `repositoryUrl`, `liveUrl`, `packageUrl`, `myRole`, `teamSize`, `stats` | Case study › `folio-facet-code` |
| `RepoStatsDto` | `stars`, `forks`, `primaryLanguage`, `lastCommit`, `testCount`, `guardrailCount` | Case study › `folio-facet-code` — the stats row |
| `GameFacetDto` | `engine`, `engineVersion`, `renderPipeline`, `platforms`, `inputs`, `status`, `genre`, `playableUrl`, `stores`, `teamSize`, `myRole`, `jamName`, `jamPlacement`, `buildSizeMb`, `playtime`, `systemNames` | Case study › `folio-facet-game` |
| `GameFacetDto` | `trailerId` | Case study › `folio-facet-game` — the trailer plays above the facts, resolved through `media`; absent on a prototype |
| `GameFacetDto` | `systems` | Case study › `folio-systems` — the full list comes from `/systems` |
| `SystemNoteDto` | `order`, `name`, `problem`, `approach`, `language`, `snippet`, `sourceUrl`, `clipId` | Case study › `folio-systems` |
| `SystemNoteDto` | `clip` | Case study › `folio-systems` — the clip resolved, on the systems route |
| `StorePageDto` | `store`, `url` | `folio-facet-game`, `folio-play-panel` |
| `PlayableDto` | `status`, `playableUrl`, `stores`, `platforms`, `inputs`, `buildSizeMb`, `playtime` | Case study › `folio-play-panel` |
| `FilmFacetDto` | `format`, `role`, `videoId`, `posterId`, `durationSeconds`, `client`, `toolIds`, `aspect`, `spokenLanguage`, `subtitles`, `externalUrl`, `credits` | Case study › `folio-facet-film` — player, poster, duration, format, role, client, tools, language, subtitles, credits |
| `CreditDto` | `role`, `name`, `attribution`, `url` | Case study › `folio-facet-film` — the credits list |
| `AspectDto` | `width`, `height` | `folio-facet-film`, `folio-storyboard` — the frame ratio |
| `SequenceFacetDto` | `panels`, `aspect`, `frameRate`, `boardNote`, `panelCount` | Case study › `folio-storyboard` — panels come from `/panels` |
| `PanelDto` | `order`, `imageId`, `shotNumber`, `slugline`, `action`, `dialogue`, `cameraNote`, `lensMm`, `durationMs`, `out`, `deliveredShotId` | Case study › `folio-storyboard` — one panel |
| `PanelDto` | `image`, `deliveredShot` | Case study › `folio-storyboard` — the panel's picture and the shot it became, resolved on the board page |
| `PanelDtoPage` | `items`, `totalCount`, `pageNumber`, `pageSize`, `totalPages`, `hasNext`, `hasPrevious` | Case study › `folio-pager` |
| `GalleryFacetDto` | `items`, `layout` | Case study › `folio-facet-gallery` |
| `GalleryItemDto` | `order`, `mediaId`, `caption` | Case study › `folio-facet-gallery` |
| `BoardsFacetDto` | `boards` | Case study › `folio-facet-boards` — the piece's folders of pictures, each a tab |
| `BoardDto` | `id`, `title`, `order`, `isPublic`, `items` | Case study › `folio-facet-boards` — `id` and `order` are mechanics, `isPublic` is always true on the public read |
| `BoardItemDto` | `order`, `mediaId`, `caption` | Case study › `folio-facet-boards` |
| `DesignFacetDto` | `disciplineId`, `client`, `toolIds`, `deliverables` | Case study › `folio-facet-design` |
| `ProvenanceFacetDto` | `summary`, `steps` | Case study › `folio-facet-provenance` |
| `GenerationStepDto` | `order`, `kind`, `model`, `modelVersion`, `prompt`, `negativePrompt`, `seed`, `referenceIds`, `outputId`, `iterations`, `isPublic`, `notes` | Case study › `folio-facet-provenance` — one step; isPublic gates the prompt |
| `BlockDto` | `type`, `id` | `folio-block-host` — type picks the block; id is the anchor |
| `BlockDto` | `markdown` | `folio-block-text` |
| `BlockDto` | `mediaId`, `mediaLayout`, `caption` | `folio-block-media` |
| `BlockDto` | `language`, `code`, `highlightRange`, `scrollReveal` | `folio-block-code` |
| `BlockDto` | `diagramSource`, `interactive`, `steps` | `folio-block-diagram` |
| `BlockDto` | `beforeMediaId`, `afterMediaId`, `comparisonMode` | `folio-block-compare` |
| `BlockDto` | `title`, `context`, `choice`, `tradeoff` | `folio-block-decision` |
| `BlockDto` | `metrics` | `folio-block-metrics` |
| `BlockDto` | `url`, `embedProvider` | `folio-block-embed` |
| `BlockDto` | `style` | spec — applied by `folio-block-host` |
| `MetricDto` | `label`, `value`, `unit` | `folio-block-metrics` |
| `RelatedWorkDto` | `title`, `slug`, `summary`, `isCrossDiscipline`, `reason`, `coverImage` | Case study › `folio-related` — a card: cover, title, summary, the reason, a cross-discipline mark |
| `RelatedWorkDto` | `id`, `score` | mechanics — identity; score is the server's sort order |
| `FeedbackPublicDto` | `kind`, `authorName`, `authorContext`, `rating`, `body`, `submittedAt`, `reply` | About › `folio-testimonials-section`; Case study — those with a workItemId |
| `FeedbackPublicDto` | `workItemId` | `folio-testimonials-section` — links the quote to its case study |
| `FeedbackPublicDto` | `id` | mechanics — identity |
| `FeedbackPublicDtoPage` | `items`, `totalCount`, `pageNumber`, `pageSize`, `totalPages`, `hasNext`, `hasPrevious` | About › `folio-pager` |
| `OwnerReplyDto` | `text`, `at` | `folio-testimonials-section` — the reply, indented |
| `ThreadDto` | `title`, `claim`, `evidence`, `order` | Throughline › `folio-thread` — title, claim, evidence; the list is ordered by order |
| `ThreadDto` | `language`, `translations` | head — `folio-seo` sets `<html lang>` from it and writes an hreflang alternate per translation |
| `ThreadDto` | `id`, `slug` | mechanics — routing, identity |
| `ThreadEvidenceDto` | `workItemId`, `disciplineId`, `note`, `anchorBlockId` | Throughline › `folio-thread` — the card, its lens label, the note, the deep link |
| `ThreadEvidenceDto` | `work` | Throughline › `folio-thread` — the card itself, a `folio-work-card` from the summary; null when the work is not published |
| `ShareLinkOpenedDto` | `headline`, `introMessage`, `highlighted`, `expiresAt` | Share › `folio-share` — the banner ("Sent by …", how many pieces are highlighted, the days left), the head's title, the letter, the pieces shown first, and until when the page stays open. The owner's label for the link is not sent: the admin promises the reader never sees it |
| `ShareLinkOpenedDto` | `lens` | spec — `folio-share` sets the site's lens from it; the lens is never shown as text |
| `ShareLinkOpenedDto` | `portfolioSlug`, `viewCount` | mechanics — which portfolio the page is, and the count the owner sees elsewhere |
| `ShareLinkOpenedDto` | `isPreview` | Share › `folio-share` — a draft preview the owner opened from the editor says "Draft preview" in the banner, the kicker and the foot, rather than "Sent by" |
| `PageDto` | `title`, `kind`, `blocks` | Page › `folio-page` — title, blocks; kind picks the template |
| `PageDto` | `seo` | head — `folio-seo` |
| `PageDto` | `language`, `translations` | head — `folio-seo` sets `<html lang>` from it and writes an hreflang alternate per translation |
| `PageSummaryDto` | `language` | head — the `lang` attribute on the link, written by `folio-seo`'s page head |
| `PageDto` | `media` | `folio-media` — the resolved assets behind the blocks and the og:image |
| `PageDto` | `showInFooter`, `showInHeader`, `order` | `folio-site` decides whether and where it is linked; `folio-footer` links it, `folio-header` when the owner put it there |
| `PageDto` | `id`, `slug`, `state` | mechanics — routing, identity; state is Published on a public route |
| `PageSummaryDto` | `title`, `slug` | `folio-footer` — the owner's pages, as links |
| `PageSummaryDto` | `showInFooter`, `showInHeader`, `order` | `folio-site` — which pages are linked, where, and in what order |
| `PageSummaryDto` | `id`, `kind`, `state` | mechanics — identity; kind and state are not shown on a link |
| `CvDto` | `lens`, `fullName`, `headline`, `location`, `availability`, `email`, `phone`, `links`, `summary`, `skills`, `projects`, `experience`, `education`, `certificates`, `languages` | CV › `folio-cv` |
| `CvDto` | `language` | head — the print view's `<html lang>`, written by `folio-seo` |
| `CvDto` | `sections`, `awards` | CV › `folio-cv` — the parts in the owner's print order for this lens; the awards the pieces on it received, newest first |
| `CvAwardDto` | `title`, `issuer`, `receivedOn`, `workTitle` | CV › `folio-cv` — one award line under the piece it names |
| `CvProjectDto` | `title`, `summary`, `link`, `technologies`, `period`, `client`, `disciplines` | CV › `folio-cv` — one project line |
| `SearchHitDto` | `kind`, `title`, `snippet`, `path` | ⌘K › `folio-search` — grouped by kind; path is the link |
| `SearchHitDto` | `id` | mechanics — identity |
| `SearchHitDtoPage` | `items`, `totalCount`, `pageNumber`, `pageSize`, `totalPages`, `hasNext`, `hasPrevious` | ⌘K › `folio-search` |
| `RedirectDto` | `id`, `fromPath`, `toPath`, `statusCode`, `createdAt`, `hitCount` | mechanics — the 404 route resolves it and issues the redirect |
| `VocabularyDto` | `disciplines`, `technologies`, `tools`, `tags` | `folio-vocabulary` — loaded once, resolves every id below to its name |
| `DisciplineDto` | `name` | `folio-site` — every `disciplineIds` becomes this label; `folio-work-index` — the filter chips |
| `DisciplineDto` | `slug` | `folio-work-index` — the chip's address, `?discipline=game` |
| `DisciplineDto` | `order` | mechanics — the server sorts the list by it |
| `DisciplineDto` | `id` | mechanics — the key every `disciplineIds` points at |
| `TechnologyDto` | `name`, `category` | `folio-facet-code` — the stack chips behind `technologyIds`; CV |
| `TechnologyDto` | `id` | mechanics — the key `technologyIds` points at |
| `TechnologyDto` | `order` | mechanics — the server sorts the list by it, then by name |
| `TechnologyDto` | `slug` | mechanics — the stable key an import (a CV, a repository) matches a technology by; the site shows the name |
| `TechnologyDto` | `icon`, `websiteUrl` | About › `folio-skills-section` — the brand mark on each skill, linked to the technology's site |
| `TechnologyDto` | `markUrl` | About › `folio-skills-section` — the owner's own mark, drawn ahead of the icon key |
| `TechnologyDto` | `markId` | mechanics — the library image the editor picked; the page reads the address |
| `ToolDto` | `name`, `category` | `folio-facet-film`, `folio-facet-design` — the tools behind `toolIds` |
| `ToolDto` | `id` | mechanics — the key `toolIds` points at |
| `ToolDto` | `order` | mechanics — the server sorts the list by it, then by name |
| `ToolDto` | `slug` | mechanics — the stable key an import matches a tool by; the site shows the name |
| `ToolDto` | `icon`, `websiteUrl` | Case study › `folio-facet-film`, `folio-facet-design` — the tool's mark beside its name, the name linked to the tool's site |
| `ToolDto` | `markUrl` | Case study › `folio-facet-film`, `folio-facet-design` — the owner's own mark on the chip, ahead of the icon key |
| `ToolDto` | `markId` | mechanics — the library image the editor picked; the page reads the address |
| `TagDto` | `name`, `slug` | Case study › `folio-case-study` — the tags row behind `tagIds`; Work filter |
| `TagDto` | `id` | mechanics — the key `tagIds` points at |
| `TagDto` | `order` | mechanics — the server sorts the list by it, then by name |
| `MediaRefDto` | `url`, `kind`, `altText`, `width`, `height`, `placeholder`, `focalX`, `focalY`, `durationMs`, `variants` | `folio-media` — src, `<img>` vs `<video>`, alt, aspect, blur-up, object-position, srcset |
| `MediaRefDto` | `id` | mechanics — the key every media id resolves through |
| `MediaRefDto` | `posterUrl`, `captions` | `folio-media` — the still a video shows before play; its subtitle tracks as `<track>` elements |
| `CaptionRefDto` | `language`, `label`, `url` | `folio-media` — one `<track>`: srclang, the menu label, src |
| `MediaVariantRefDto` | `format`, `width`, `url` | `folio-media` — one `srcset` candidate |
| `ArchitectureDto` | `summary`, `layers`, `enforcedRules`, `verification`, `totalChecks`, `lastVerifiedAt` | Colophon › `folio-colophon` — the platform's own architecture, linked from the footer |
| `ArchitectureDto` | `endpoints`, `errorCodes` | Home › `folio-platform-section` — the sheet's numbers under the layers: tests, guardrail checks, endpoints, error codes |
| `LayerDto` | `name`, `responsibility`, `dependsOn` | Colophon › `folio-colophon` |
| `EnforcedRuleDto` | `rule`, `enforcedBy` | Colophon › `folio-colophon` |
| `SuiteResultDto` | `suite`, `checks` | Colophon › `folio-colophon` |
| `BlockStyleDto` | `variant`, `emphasis`, `fullBleed`, `motion`, `overrides`, `lens` | spec — applied by `folio-section-host` / `folio-block-host` |
| `MotionSpecDto` | `trigger`, `tracks`, `stagger`, `scroll`, `reducedMotionFallback` | spec — applied by `folio-section-host` / `folio-block-host` |
| `MotionTrackDto` | `property`, `keyframes`, `durationMs`, `delayMs` | spec — applied by `folio-section-host` / `folio-block-host` |
| `KeyframeDto` | `at`, `value`, `easing` | spec — applied by `folio-section-host` / `folio-block-host` |
| `EasingDto` | `kind`, `bezier`, `spring` | spec — applied by `folio-section-host` / `folio-block-host` |
| `SpringDto` | `mass`, `stiffness`, `damping`, `initialVelocity` | spec — applied by `folio-section-host` / `folio-block-host` |
| `StaggerDto` | `stepMs`, `from`, `order` | spec — applied by `folio-section-host` / `folio-block-host` |
| `ScrollBindingDto` | `start`, `end`, `scrub`, `pin`, `snap` | spec — applied by `folio-section-host` / `folio-block-host` |
| `StyleSpecDto` | `tag`, `fontStep`, `textRole`, `backgroundRole`, `paddingStep`, `marginStep`, `radiusStep`, `shadowStep`, `maxWidthPx`, `align` | spec — applied by `folio-section-host` / `folio-block-host` |
| `LensSpecDto` | `visibleTo`, `emphasis` | spec — applied by `folio-section-host` / `folio-block-host` |
| `LayoutSpecDto` | `primitive`, `grid`, `carousel`, `scene`, `sticky`, `responsive` | spec — applied by `folio-section-host` / `folio-block-host` |
| `GridSpecDto` | `columns`, `gapPx`, `autoFit`, `flowDense`, `spanRules` | spec — applied by `folio-section-host` / `folio-block-host` |
| `CarouselSpecDto` | `axis`, `loop`, `snapAlign`, `perspectivePx`, `depth`, `autoplayMs`, `dragInertia`, `tiltDeg`, `wheel` | spec — applied by `folio-section-host` / `folio-block-host` |
| `CarouselSpecDto` | `reflection`, `floorShadow`, `dimBack`, `frontScale` | spec — applied by `folio-ring`: the mirror under the front cover, the floor shadow, how far the back covers fade, the front cover's scale |
| `Scene3DSpecDto` | `fov`, `parallaxDepth`, `layerCount`, `cameraDistance`, `lights` | spec — applied by `folio-section-host` / `folio-block-host` |
| `StickySpecDto` | `topOffsetPx` | spec — applied by `folio-section-host` / `folio-block-host` |
| `ResponsiveOverrideDto` | `breakpoint`, `layout` | spec — applied by `folio-section-host` / `folio-block-host` |
| `SpanRuleDto` | `index`, `columnSpan`, `rowSpan`, `aspect` | spec — applied by `folio-section-host`: the nth item of a grid spans these tracks at this ratio |
| `AspectRatioDto` | `width`, `height` | spec — applied by `folio-section-host`: a span rule's or a card's frame ratio |
| `SceneLightDto` | `kind`, `colour`, `intensity`, `x`, `y`, `z` | spec — applied by `folio-section-host`: a scene's light, as the tint and direction of the layers' shading |
| `CardSpecDto` | `shell`, `slots`, `aspect`, `sizing`, `mediaFit`, `titleFontStep`, `hover`, `press`, `enter` | spec — applied by `folio-section-host`: the card every item of the section is drawn on |
| `SizingDto` | `minPx`, `maxPx` | spec — applied by `folio-section-host`: the card's narrowest and widest |
| `PublicSiteDto` | `siteName`, `defaultMetaTitle`, `defaultMetaDescription`, `defaultOgImage`, `favicon`, `robots`, `indexingEnabled`, `canonicalHost` | head — `folio-seo` writes the fallback title and description, og:site_name, the favicon, the robots policy and the canonical link on every page |
| `AssistantSuggestionsDto` | `questions` | `folio-assistant-launcher` — the chips under the launcher and inside the panel, before anything is typed |
| `PublicSiteDto` | `assistantEnabled` | `folio-assistant-launcher` — the launcher is not drawn while the owner has the assistant off |
| `ShareLinkStatusDto` | `active` | mechanics — the server rendering /s/{token} asks first, and answers a real 404 or 410 instead of drawing a page around nothing |
| `PublicSiteDto` | `timeZone` | the header, once it reads it — the owner's local time beside the name |
| `PublicSiteDto` | `cvByEmail` | Contact › the CV request form, once it reads the flag — it hides itself while this server cannot send email, instead of failing after the visitor typed an address |
| `PublicSiteDto` | `turnstileSiteKey` | Contact › `folio-contact-forms` — the human check: `folio-turnstile` renders Cloudflare's widget with it and each form sends its token; absent while the check is off, and so is the widget |
| `EnumsDto` | `enums`, `languages`, `defaultLanguage` | mechanics — the admin's forms read every enum's names and the supported languages from it; the site shows none of it |
| `PushKeyDto` | `publicKey` | mechanics — the VAPID key the admin's notifications screen (`folio-admin-notifications`) hands to `PushManager.subscribe`; read by code, shown to nobody |
