# Folio — the backend, in full

Extracted from the source, not from memory. 216 domain types, 72 enums, 318 endpoints,
297 use cases. Every one of those figures is asserted by `DocumentationRules`, so a stale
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
| **User** | — | Email, Role, Status, PasswordHash, ResetDigest, PasswordChangedAt, TwoFactorEnabledAt | First account becomes Administrator |
| **SignInSession** | UserId | DeviceDigest, Class, Device, Browser, City, Country, Stamp, StartedAt, LastSeenAt, EndedAt | One per sign-in; the cookie names it. Ends one browser; the account's stamp still ends them all. §12 |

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
enum UserStatus { Active, Suspended, Deleted }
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
| **Carousel** | CarouselSpec | Axis, Loop, SnapAlign, PerspectivePx, Depth, AutoplayMs, DragInertia, TiltDeg, Wheel, Reflection, FloorShadow, DimBack 0..0.8, FrontScale 1..1.12 |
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

297 use cases, hand-rolled CQRS, no MediatR. Every command and query has exactly one
sealed handler, every handler resolves from the container, and every use case is
reachable over HTTP. All three are verified by the guardrails suite.

| Module | Commands | Queries |
|---|---|---|
| Auth | SignIn (a recovery code is accepted in place of the TOTP code), SetPassword, RequestPasswordReset, CompletePasswordReset (lifts a lockout), EnableTwoFactor (answers ten recovery codes), DisableTwoFactor and RegenerateRecoveryCodes (both confirmed by password or code), RenamePasskey | GetSetupState |
| Portfolios | Create, UpdateProfile, UpdateContact, ChangeSlug, ReplaceSections, SetShowcase, ReplaceExperience/Education/Certificates/Languages/Skills/Awards, UpdateFeedbackPolicy, UpdateCvSettings, SetTheme, Publish, Unpublish, Delete | GetById, GetPublic, List, GetCvSettings, GetOwnerCounts (the admin sidebar's numbers) |
| Work | Create x3 kinds, UpdateBasics, ChangeSlug, UpdateSeo, SetCover, ReplaceBlocks, AppendBlock, RemoveBlock, ReplaceTags, SetLayout, Update x3 kinds, Publish, Unpublish, Archive, Delete, SetBlockTranslation, RemoveBlockTranslation, Duplicate | GetById, GetPublished, ListByPortfolio (SEO, translations, lead media), ListPublished |
| Feedback | Submit, Import, Moderate (never a private note), Reply, Withdraw, Delete, MarkHandled, Reopen, Answer (by email, through the outbox) | Get, ListByPortfolio, ListPublished, ListAuthors |
| Sharing | Create (a scope must be one of the portfolio's pieces), Open, Update, Revoke, Delete, CreateDraftPreview (24 h, one piece, unlisted) | Get, List, GetStatus (no view recorded) |
| Media | Create, Update, Delete, Upload (a video's running time and frame read from MP4, MOV or WebM), ReplaceFile, SetPoster, AddCaptions/RemoveCaptions (WebVTT, one per language); chunked uploads up to 200 MB: Begin, ReceivePart, Complete (through Upload), Abandon | Get, List (with usage counts), ListUsages (where an asset is used), GetUpload (the receipt) |
| Taxonomy | CRUD for Technology, Tool, Tag, Discipline; Merge for each (repoint every holder, then delete); Reorder for each | Get, List, ListUsages and CountUsages (every entry's number of places, for the list's rows) for each |
| Themes | Create, Update, Delete, SetPortfolioTheme | Get, List |
| Users | Register, Update, Suspend, Reactivate, Delete (an erasure: the id stays for the history, the person goes), UpdateMyAccount, ChangeMyEmail (needs the password). The last active administrator cannot be demoted, suspended or deleted | Get, List |
| Seo | — | SiteMap, LlmsTxt, Cv (three lenses), Search |
| Admin | RetryOutboxMessage | ListAudit, ListOutbox |
| Integrations | StartTelegramLink, RegisterTelegramWebhook | GetIntegrations, GetTelegramWebhook, GetPushKey |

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
- **Local media storage** validates magic bytes for PNG, JPEG, GIF, WebP, MP4, MOV, WebM and
  GLB, generates the filename server side, and reads a video's running time and frame from its
  own container (`VideoProbe`: MP4/MOV `moov/mvhd` and `tkhd`, WebM `Segment/Info` and tracks).

## 8. API

318 endpoints. Cookie auth, `SameSite=Strict`, HttpOnly, seven day sliding, and a session row per sign-in.

| Concern | Detail |
|---|---|
| Errors | 622 stable error codes mapped to status: `*.forbidden` 403, `*.not_found` 404, `sharelink.inactive` 410, `*_taken` and `*.in_use` 409, else 400 |
| Binding | A JSON member the request record does not declare is refused 400 `request.malformed`, naming the member. Silently dropping it once produced an unfiltered share link from a body that asked for a filtered one |
| Rate limits | 5 per 10 min per IP on public feedback, 5 per 5 min on credentials |
| Headers | CSP (split so Swagger renders), nosniff, DENY, Referrer-Policy, Permissions-Policy |
| Caching | ETag on public reads, output cache 10 min on SEO and CV, evicted by domain events |
| Paging | 13 paged reads, capped at 100 |

## 9. Verification

| Suite | What it proves |
|---|---|
| Domain | Invariants, state machines, value objects |
| Application | Use cases, authorisation, projections |
| Infrastructure | Round trips, TPH, outbox, concurrency, slug history |
| Guardrails | Dependency direction, aggregate shape, EF model, DI container, live HTTP |

How many each runs is `docs/VERIFICATION.md`, written by the runner; a figure typed here would go
stale the day it was typed.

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
1955 warnings across 62 distinct rules — 550 in `src/` and 1405 in the test projects; the largest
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
| Assistant | Deliberate: needs a frontend to exist at all. Visitor analytics is built; see §11 |
| Redis, OpenTelemetry | Only matter beyond one instance |
| Load and mutation testing | Never run. `dotnet stryker` is the honest measure |

## 11. Visitor intelligence (SPEC §4, §23)

The invariant is privacy, and it is held by shape rather than by policy: no IP, no fingerprint,
no cookie, no recording. The country is the two letters of `CF-IPCountry` (or null; `XX` and `T1`
read as unknown), the referrer is reduced to its host, the device and viewport are buckets, the
session id is a random string the browser keeps in `sessionStorage`. `VisitRules` in the
guardrails suite reads the EF model, the endpoint's source, the event and the request contract,
and fails on any column, header read or field that could hold an address.

| Piece | What |
|---|---|
| **VisitSession** (aggregate, `VisitSessions`) | One browser tab on one portfolio: `SessionId` (≤ 64), `StartedAt`, `LastSeenAt`, `Country` (2), `Device`, `Viewport`, `Connection`, `ReferrerHost` (≤ 253), `UtmJson`, `IsReturning`, `PathJson` (≤ 200 page visits: path, dwell, max scroll, time), `EventsJson` (≤ 500 events: kind, subject, value, time), `TotalDwellMs`, `Score`, `HighIntentRaisedAt`. Unique on `(PortfolioId, SessionId)`, which is the upsert key |
| **VisitDailyRollup** (entity, `VisitDailyRollups`) | One portfolio, one UTC day: `Visits`, `UniqueSessions`, `TopPagesJson`, `TopReferrersJson`, `CountriesJson` (ten each), `CvDownloads`, `AvgDwellMs`, `ComputedAt`. Unique on `(PortfolioId, Date)`. Built by a pure function on the domain type, so the arithmetic is tested without a database |
| **Score** | SPEC 4.2: `w1·dwell(min) + w2·caseStudiesRead + w3·cvDownload + w4·repeatVisit + w5·chatEngaged`. Weights from `Visits:Weights` (defaults 1, 3, 10, 5, 4), threshold from `Visits:HighIntentThreshold` (default 20). Recomputed on every batch by the aggregate |
| **HighIntentVisitor** (event) | Raised once per session, the first time the threshold is crossed. Outbox → `HighIntentVisitorNotificationHandler` → `NotificationKind.HighIntentVisitor`, with SPEC 4.2's sentence: *High interest — DE, from www.linkedin.com, 8 min, 3 case studies, CV downloaded, now on /work/…* |
| **VisitRollupJob** (hosted) | Every `Visits:RollupInterval` (1 h): recomputes every (portfolio, day) touched since the last pass, then deletes sessions last seen before `Visits:RetentionDays` (90) in batches. Rollups first, retention second, so a session is always counted before it is forgotten. `Visits:Enabled: false` switches the job off; ingestion stays on |
| **VisitStream** (singleton) | SPEC 4.3: an in-process channel per open dashboard. Every ingested batch publishes `(path, country, device, score, highIntent)`; nothing is stored or replayed |
| `POST /api/v1/public/portfolios/{slug}/visits` | Anonymous, rate limited (`RateLimits:Visits`, 120 per 10 min per address), exempt from antiforgery and sets no cookie (`CookielessAttribute`). Body: session id, start, device, viewport width, connection, UTM, `returning`, pages, events. A member named `ip` is refused as `request.malformed` |
| `GET /api/v1/portfolios/{id}/visits/summary?days=30` | Owner. Totals and merged top lists from the rollups, plus the per-day series |
| `GET /api/v1/portfolios/{id}/visits/sessions?take=50` | Owner. The most recent sessions, newest first: buckets, counts and paths |
| `GET /api/v1/portfolios/{id}/visits/stream` | Owner. `text/event-stream`: `: connected`, one `visit` event per batch, a `: heartbeat` comment every `Visits:HeartbeatInterval` (15 s), closed cleanly when the client goes away |

## 12. Where an account is signed in

A cookie used to be the session, so nothing could list sessions or end one; "sign out everywhere"
turned the security stamp and that was all. Now every sign-in (password or passkey) starts a
`SignInSession` and the cookie carries its id (`folio:sid`) beside the stamp. Every authenticated
request reads the session and the account in **one** query (`GetWithAccount`) and refuses the
cookie when the row is ended, issued under an older stamp, or unused for `SignInSession.Lifetime`
(7 days, the cookie's own sliding window). The write budget stays at five.

| Piece | What |
|---|---|
| **Device cookie** `folio.device` | 32 random bytes, HttpOnly, `SameSite=Strict`, `Path=/api/v1/auth`, 400 days, re-written on each sign-in. Grants nothing; it is how the next sign-in from the same browser is known. Only its SHA-256 is stored (`DeviceDigest`) |
| **What is kept** | Device and browser as coarse words from the User-Agent (`SignInDevice`: "iPhone · Safari", "Windows PC · Edge"), never the agent string; `CF-IPCity` and `CF-IPCountry` when the edge sends them, never an address |
| **New device** | `StartSignInSessionHandler`: the account has a session from the last 90 days (`Remembered`) and none from this device - the first sign-in ever is not news. Raises `SignedInFromNewDevice` |
| **Notices** | `NewDeviceSignInNotificationHandler` → `NotificationKind.NewDeviceSignIn`, **High** urgency (quiet hours do not hold it), routed by the owner's preferences, with the Telegram button "Not me - sign it out" (`ss:end:{sessionId}`), which runs `EndSignInSession` from the owner's chat only. An account that owns no portfolio is emailed directly by `NewDeviceSignInEmailHandler` |
| **One browser, one row** | Signing in again from a device closes what it held before (`EndOnDevice`); signing in to another account in the same browser closes the first account's session |
| **Last seen** | Noted in memory by the request (`ISessionActivity`), written forward-only by `SessionActivityWriter` once a minute and at shutdown, so using a session costs the request nothing |
| **Stamp** | A password change, two-factor change or passkey removal re-issues this cookie and `FollowStamp` moves this session to the new stamp; every other session is over without a write |
| **Retention** | An account's sessions unused for 90 days are deleted when it next signs in; erasing an account deletes all of them |
| `GET /api/v1/auth/sessions` | The caller's open sessions, this one first: `id, class, device, browser, city, country, startedAt, lastSeenAt, persistent, current` |
| `DELETE /api/v1/auth/sessions/{id}` | Signs one out; another account's id answers 404 `session.not_found`. Ending the current one signs this browser out at once |
| `POST /api/v1/auth/logout` | Also ends the row, so a copy of the cookie taken earlier opens nothing |

## 13. Moving the address, confirmed from the new one

The address is where a reset link goes, so it moves only when a link sent to the new address is
opened. `PUT /users/me/email` (current password; a wrong one counts as a failed sign-in) records
`PendingEmail` and raises `EmailConfirmationRequested`; `EmailConfirmationEmailHandler` mails the
link `/confirm-email?token=` (a day, single use, redacted from the outbox once handled, sent only
while it is still the link the account waits on). `POST /auth/confirm-email` (anonymous, rate
limited) moves the account: the stamp turns, a pending reset dies, `EmailConfirmedAt` is set, and
`EmailChanged` tells the old address where it went (`n·····@example.ge`). Opened in a browser
signed in to the same account, that session follows the new stamp. The address is asked about
again when the link is opened (`user.email_taken` if another account took it meanwhile).

| Route | What |
|---|---|
| `POST /api/v1/users/me/email/confirmation` | A link to the address the account already has, to confirm it reaches you (`user.email_confirmed` once it is) |
| `DELETE /api/v1/users/me/email/pending` | Takes a waiting move back; its link stops working |
| `AccountDto.emailConfirmedAt`, `pendingEmail` | "Verified" beside the address, and "waiting for … to confirm" |

Completing a password reset also confirms the address: the link reached it and was opened from it.
