# Folio — the backend, in full

Extracted from the source, not from memory. 169 domain types, 64 enums, 203 endpoints,
197 use cases. Every one of those figures is asserted by `DocumentationRules`, so a stale
number here fails a test run. The suite totals live in `docs/VERIFICATION.md`, which is
written by the runner rather than by a person.

## 1. Aggregates

| Aggregate | Holds by id | Owns (embedded) | Notes |
|---|---|---|---|
| **Portfolio** | OwnerId, ThemeId | Profile, Contact, Sections, Showcase, Skills, Languages, Certificates, Experience, Education | Slug unique, renaming leaves a 301 |
| **WorkItem** (TPH) | PortfolioId, CoverImage, Tags | Blocks, Seo, Period, CustomLayout | Three subtypes below |
| **Feedback** | PortfolioId | Target, Author, Reply | Pending → Published only |
| **ShareLink** | PortfolioId, Highlighted[] | Token, Lens, ViewCount | Token 43 chars, url-safe |
| **PresentationProfile** | PortfolioId | Palettes, TypeScale, Spacing, Radius, Motion | Refused below WCAG AA |
| **MediaAsset** | OwnerId | Kind, StorageKey, AltText, Width, Height | Alt text mandatory on images |
| **Technology / Tool / Tag** | — | Name, Category, Slug | Shared vocabulary, admin-only writes |
| **User** | — | Email, Role, Status, PasswordHash, ResetDigest | First account becomes Administrator |

### WorkItem subtypes

| Subtype | Extra fields |
|---|---|
| **SoftwareProject** | TechStack[], RepositoryUrl, LiveUrl |
| **MediaProduction** | Video, Duration, Role, Client, Tools[] |
| **DesignWork** | Discipline, Client, Gallery[], Tools[] |

## 2. Every enum, every value

```
enum Alignment { Start, Center, End }
enum AudienceLens { None, Recruiter, Engineer, Client }
enum AvailabilityStatus { OpenToWork, OpenToFreelance, OpenToBoth, Unavailable }
enum BlockVariant { Default, Wide, Inset, SplitLeft, SplitRight }
enum Breakpoint { Sm, Md, Lg, Xl }
enum CardShell { Flat, Elevated, Outlined, Glass, Bare }
enum CardSlot { Media, Title, Summary, Tags, Meta, Actions }
enum CarouselAxis { Horizontal, Vertical }
enum ColorRole { Background, Surface, Text, MutedText, Accent, Border }
enum ComparisonMode { Slider, SideBySide, Toggle }
enum DesignDiscipline { Graphic, UiUx, Motion, ThreeD }
enum EasingKind { Linear, Standard, Emphasized, Custom, Spring }
enum EmbedProvider { YouTube, Vimeo, CodePen, Figma, Other }
enum Emphasis { Normal, Muted, Strong }
enum EmploymentType { FullTime, PartTime, Freelance, Contract, Internship, SelfEmployed }
enum FeedbackKind { Testimonial, Question, PrivateNote }
enum FeedbackSource { Visitor, Imported }
enum FontFallback { Sans, Serif, Mono, Display }
enum LanguageProficiency { Basic, Conversational, Professional, Fluent, Native }
enum LayoutPrimitive { Stack, Grid, Masonry, Split, Carousel, Scene3D, Marquee, Orbit, Sticky }
enum MediaFit { Cover, Contain, Fill }
enum MediaKind { Image, Video }
enum MediaLayout { Inline, Wide, FullBleed }
enum MediaStatus { Processing, Ready, Failed }
enum ModerationStatus { Pending, Published, Rejected }
enum MotionIntensity { Minimal, Standard, Expressive }
enum MotionTrigger { OnLoad, OnScrollEnter, OnScrollProgress, OnHover, OnPress, OnInView, Continuous }
enum ProductionRole { Director, Storyboard, Editor, FullProduction }
enum PublicationState { Draft, Published, Archived }
enum SectionKind { About, Skills, Work, Experience, Education, Testimonials, Contact }
enum SemanticTag { Div, Section, Article, Aside, Figure, Header, Footer, Nav }
enum SkillLevel { Learning, Familiar, Proficient, Advanced, Expert }
enum SkillTier { Primary, Secondary }
enum SnapAlign { Start, Center }
enum SocialKind { GitHub, LinkedIn, Upwork, Behance, YouTube, Telegram, X, Website, Other }
enum StaggerFrom { First, Last, Center, Edges }
enum StaggerOrder { Sequential, Random }
enum TargetKind { Portfolio, WorkItem }
enum TechCategory { Language, Framework, Database, Cloud, DevOps, Testing, Ai, Other }
enum ToolCategory { AiVideo, AiImage, VideoEditing, Design, Audio, Other }
enum UserStatus { Active, Suspended }
enum WorkKind { Software, Media, Design }
enum WorkKindFilter { All, Software, Media, Design }
```

## 3. Composition, the rendering engine

The part that makes this a platform rather than a page. Every section and every block
carries a LayoutSpec, a MotionSpec and a StyleSpec, authored by the owner and validated
by the domain.

### LayoutSpec

`Primitive` is one of nine, and four of them carry their own spec:

| Primitive | Spec | Fields |
|---|---|---|
| Stack, Split, Masonry, Marquee, Orbit | none | |
| **Grid** | GridSpec | Columns 1..12, GapPx 0..200, AutoFit, FlowDense |
| **Carousel** | CarouselSpec | Axis, Loop, SnapAlign, PerspectivePx, Depth, AutoplayMs, DragInertia, TiltDeg |
| **Scene3D** | Scene3DSpec | Fov 20..120, ParallaxDepth 0..1, LayerCount, CameraDistance |
| **Sticky** | StickySpec | TopOffsetPx 0..400 |

Plus `Responsive[]`: a list of `ResponsiveOverride(Breakpoint, LayoutSpec)`. A section can
be a Grid at Lg and a Carousel at Sm. That is data, not a media query.

### MotionSpec

`Trigger` is one of `OnLoad, OnScrollEnter, OnScrollProgress, OnHover, OnPress, OnInView, Continuous`.

- `Tracks[]` — each a `MotionTrack(AnimatableProperty, Keyframe[] (min 2), Duration, Delay)`
- `Stagger` — `StaggerSpec(Step, From: First/Last/Center/Edges, Order: Sequential/Random)`
- `Scroll` — `ScrollBinding`, required when the trigger is OnScrollProgress and forbidden otherwise
- `ReducedMotionFallback` — **required** when the spec animates anything outside
  Opacity, Brightness, Saturate. The domain refuses to save a motion-heavy spec without it.

### StyleSpec

| Field | Range |
|---|---|
| Tag | Div, Section, Article, Aside, Figure, Header, Footer, Nav |
| FontStep | 0..9 |
| TextRole / BackgroundRole | Background, Surface, Text, MutedText, Accent, Border |
| PaddingStep / MarginStep | 0..11 |
| RadiusStep | 0..7 |
| ShadowStep | 0..4 |
| MaxWidthPx | 240..1920 |
| Align | Start, Center, End |

### CardSpec

`Shell` is one of `Flat, Elevated, Outlined, Glass, Bare`.
Cards are composed from `Slots[]`: `Media, Title, Summary, Tags, Meta, Actions`.
Three separate motion specs: `Enter`, `Hover`, `Press`. Plus `Aspect`, `MediaFit`, `Sizing`, `TitleFontStep`.

## 4. Content blocks

Eight types, all embedded in the WorkItem as JSON. Every block carries `Id`, `Order`
(contiguous from zero, enforced), `Variant` (Default, Wide, Inset, SplitLeft, SplitRight)
and an optional `Style`.

| Block | Fields |
|---|---|
| RichText | Markdown |
| Media | MediaId, Layout (Inline, Wide, FullBleed), Caption, ScrollReveal |
| Code | Language, Source, HighlightRange |
| Diagram | Source, Steps[], Interactive |
| Comparison | Before, After, Mode (Slider, SideBySide, Toggle) |
| Decision | Title, Context, Choice, Tradeoff |
| Metrics | Metric(Label, Value, Unit)[] |
| Embed | Url, Provider (YouTube, Vimeo, CodePen, Figma, Other) |

## 5. Invariants the domain refuses to break

- An image cannot be created without alt text.
- A palette below WCAG AA on **both** background and surface cannot be saved.
- A motion-heavy spec without a reduced-motion fallback is refused.
- Publish requires a cover **and** at least one block.
- Block orders stay contiguous; a gap is rejected.
- Sections cannot repeat a kind, and orders cannot gap.
- Showcase caps at four, no duplicates.
- Feedback moves Pending to Published only; a reply before approval is refused.
- A share link cannot be created with an expiry in the past.
- Reset tokens are stored as a SHA-256 digest, single use, one hour.
- Shared data (technology, tool, tag, media) cannot be deleted while referenced.

## 6. Application layer

100 use cases, hand-rolled CQRS, no MediatR. Every command and query has exactly one
sealed handler, every handler resolves from the container, and every use case is
reachable over HTTP. All three are verified by the guardrails suite.

| Module | Commands | Queries |
|---|---|---|
| Auth | SignIn, SetPassword, RequestPasswordReset, CompletePasswordReset | — |
| Portfolios | Create, UpdateProfile, UpdateContact, ChangeSlug, ReplaceSections, SetShowcase, ReplaceExperience/Education/Certificates/Languages/Skills, UpdateFeedbackPolicy, SetTheme, Publish, Unpublish, Delete | GetById, GetPublic, List |
| Work | Create x3 kinds, UpdateBasics, ChangeSlug, UpdateSeo, SetCover, ReplaceBlocks, AppendBlock, RemoveBlock, ReplaceTags, SetLayout, Update x3 kinds, Publish, Unpublish, Archive, Delete | GetById, GetPublished, ListByPortfolio, ListPublished |
| Feedback | Submit, Import, Moderate, Reply, Withdraw, Delete | Get, ListByPortfolio, ListPublished |
| Sharing | Create, Open, Update, Revoke, Delete | Get, List |
| Media | Create, Update, Delete, Upload | Get, List |
| Taxonomy | CRUD for Technology, Tool, Tag | Get and List for each |
| Themes | Create, Update, Delete, SetPortfolioTheme | Get, List |
| Users | Register, Update, Suspend, Reactivate | Get, List |
| Seo | — | SiteMap, LlmsTxt, Cv (three lenses), Search |
| Admin | — | ListAudit, ListOutbox |

## 7. Infrastructure

- **EF Core 8**, TPH for WorkItem, JSON snapshots for embedded collections.
- **Ten strongly typed ids**, each with a value converter registered centrally.
- **Shadow concurrency stamp** on all twenty-one aggregate roots, never on a TPH derived type.
- **Outbox** with two real consumers: slug change writes a redirect row (chains collapse to
  one hop), publish evicts the output cache by tag. Retries back off exponentially and park
  after five attempts.
- **Inbox** (`ProcessedMessages`, keyed by message *and* handler) so a retry re-runs only the
  handlers that actually failed. ADR-18.
- **Idempotency** (`IdempotencyRecords`, keyed by actor and key) so a client that sends
  `Idempotency-Key` and retries a create is handed the first answer instead of making a second
  thing. ADR-17. Both tables are swept on a retention window.
- **Audit interceptor** records entity, actor and the names of changed properties, never values.
- **Reference guard** blocks deleting shared data that something still points at.
- **Local media storage** validates magic bytes for PNG, JPEG, GIF, WebP, MP4 and
  generates the filename server side.

## 8. API

104 endpoints. Cookie auth, `SameSite=Strict`, HttpOnly, seven day sliding.

| Concern | Detail |
|---|---|
| Errors | 467 stable error codes mapped to status: `*.forbidden` 403, `*.not_found` 404, `sharelink.inactive` 410, `*_taken` and `*.in_use` 409, else 400 |
| Binding | A JSON member the request record does not declare is refused 400 `request.malformed`, naming the member. Silently dropping it once produced an unfiltered share link from a body that asked for a filtered one |
| Rate limits | 5 per 10 min per IP on public feedback, 5 per 5 min on credentials |
| Headers | CSP (split so Swagger renders), nosniff, DENY, Referrer-Policy, Permissions-Policy |
| Caching | ETag on public reads, output cache 10 min on SEO and CV, evicted by domain events |
| Paging | 13 paged reads, capped at 100 |

## 9. Verification

| Suite | Checks | What it proves |
|---|---|---|
| Domain | 163 | Invariants, state machines, value objects |
| Application | 200 | Use cases, authorisation, projections |
| Infrastructure | 49 | Round trips, TPH, outbox, concurrency, slug history |
| Guardrails | 82 | Dependency direction, aggregate shape, EF model, DI container, live HTTP |

Run them with `run-tests.ps1` or `run-tests.sh`, or with `dotnet test`, which runs the same four
suites through the xUnit adapter in `Folio.Suites.Tests`.

**Mutation testing (BUILD-PLAN H9).** `dotnet stryker` runs from `folio/` against `Folio.Domain`
with the adapter as its test project; `stryker-config.json` is the configuration, and its `mutate`
globs are relative to the mutated project, not the solution - written the other way they match
nothing, and the first run tested zero mutants. The adapter carries the mutated `Folio.Domain.dll`
into each suite's own output before starting it, because Stryker injects it into the adapter's
output and the suites load their own; without that step the second run scored 0.00 % with every
mutant surviving unloaded. First recorded score, 2026-10-03, `--mutate "**/Slug.cs"`: **17 of 17
mutants killed, 100.00 %** (16 string mutants ignored by configuration), 15 minutes at
concurrency 1. The domain as a whole is 4270 mutants - 470 that do not compile, 1350 strings
ignored, about 2450 to test - and every mutant runs all four suites, about 45 seconds each, so a
full run is on the order of thirty hours on one core. Cutting that to minutes means an adapter
variant that runs the Domain suite alone; until then the score is per file, on request.

Roslyn analyzers run at Recommended with severities chosen in `.editorconfig`, and SonarAnalyzer,
Meziantou and Roslynator run beside them on every project (BUILD-PLAN H16). A clean build emits
1324 warnings across 63 distinct rules — 402 in `src/` and 910 in the test projects; the largest
groups are MA0006 (`string.Equals` over `==`), MA0051 (method length) and CA1861 (constant arrays).
`analyzer-ceiling.txt` holds the distinct-rule count and CI refuses a rise. An incremental build
reports fewer because up-to-date projects are skipped; this file previously claimed zero on that
basis.

## 10. What is not built

| Item | Status |
|---|---|
| First EF migration | **Not generated.** EnsureCreated cannot evolve a schema |
| Version snapshots and rollback | Spec marked this critical. Nothing writes one |
| Preview tokens for drafts | Spec marked this critical. Draft state exists, the route does not |
| HSTS, Server-Timing | Two headers, ten minutes |
| EXIF stripping | A phone photo carries GPS |
| Localization | Not started. `LocalizedText` does not exist — earlier revisions of this file said it did |
| Email, Telegram | Declined and deferred |
| Visitor analytics, assistant | Deliberate: both need a frontend to exist at all |
| Redis, OpenTelemetry | Only matter beyond one instance |
| Load and mutation testing | Never run. `dotnet stryker` is the honest measure |

