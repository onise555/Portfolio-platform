# Portfolio Platform — ტექნიკური სპეციფიკაცია

**სტეკი:** ASP.NET Core (.NET 9/10) · Angular 20 SSR · SQL Server · Redis · Cloudflare
**არქიტექტურა:** Clean Architecture + DDD + CQRS (MediatR)
**დეპლოი:** multi-tenant მოდელი, single-tenant გაშვება

---

## 0. სამი პრინციპი, რომელიც ყველა გადაწყვეტილებას განსაზღვრავს

1. **კონტენტი = მონაცემი, პრეზენტაცია = კოდი.** ანიმაციები და 3D კოდში იწერება; რა, სად და როგორ ჩანს — ბაზაშია.
2. **სამფენიანი კონტროლი.** Preset → კომპოზიცია → კოდი. ზედა ფენა ქვედაზე ვარდება, ლიმიტს არასდროს აწყდები.
3. **Degradation, არა failure.** ყოველი გარე დამოკიდებულება (Redis, AI, მედია, ფოსტა) შეიძლება ჩავარდეს — საიტი მაინც მუშაობს.

---

## 1. დომენის მოდელი

### 1.1 აგრეგატები

| Aggregate root | პასუხისმგებლობა |
|---|---|
| `Portfolio` | slug, პროფილი, კონტაქტი, სექციები, showcase-ის რიგი, publication |
| `WorkItem` | პროექტი — `SoftwareProject` \| `MediaProduction` \| `DesignWork` (TPH) |
| `Feedback` | ვიზიტორის ფიდბექი, მოდერაცია, პასუხი |
| `ShareLink` | მიზნობრივი ლინკი + ატრიბუცია |
| `PresentationProfile` | დიზაინის და მოძრაობის ტოკენები |
| `MediaAsset` | ატვირთული ფაილი + ვარიანტები |
| `Conversation` | AI აგენტის სესია + ტრანსკრიპტი |
| `User` | ავტორიზაცია (ASP.NET Identity) |

**წესი:** აგრეგატები ერთმანეთს მხოლოდ ID-ით იცნობენ. არავითარი ნავიგაციური თვისება საზღვრებს შორის.

### 1.2 WorkItem იერარქია

```csharp
public abstract class WorkItem : AggregateRoot<WorkItemId>
{
    public PortfolioId PortfolioId { get; protected set; }
    public Slug Slug { get; protected set; }
    public WorkKind Kind { get; protected set; }
    public string Title { get; protected set; }
    public string Summary { get; protected set; }
    public MediaId? CoverImage { get; protected set; }
    public DateRange Period { get; protected set; }
    public PublicationState State { get; protected set; }
    public IReadOnlyList<ContentBlock> Blocks => _blocks;
    public IReadOnlyList<TagId> Tags => _tags;
    public SeoMetadata Seo { get; protected set; }
    public LayoutSpec? CustomLayout { get; protected set; }
}

public sealed class SoftwareProject : WorkItem
{
    public Url? RepositoryUrl { get; private set; }
    public Url? LiveUrl { get; private set; }
    public IReadOnlyList<TechnologyId> TechStack => _tech;
    public RepositoryStats? Stats { get; private set; }
}

public sealed class MediaProduction : WorkItem
{
    public MediaId Video { get; private set; }
    public TimeSpan Duration { get; private set; }
    public IReadOnlyList<ToolId> Tools => _tools;
    public ProductionRole Role { get; private set; }
    public ClientRef? Client { get; private set; }
}

public sealed class DesignWork : WorkItem
{
    public DesignDiscipline Discipline { get; private set; }
    public IReadOnlyList<MediaId> Gallery => _gallery;
}
```

EF Core: `HasDiscriminator<WorkKind>()`, ერთი ცხრილი.

### 1.3 ContentBlock

```csharp
public abstract record ContentBlock(BlockId Id, int Order, BlockStyle Style);

RichTextBlock   (Markdown Body)
MediaBlock      (MediaId Media, MediaLayout Layout, string? Caption)
CodeBlock       (string Language, string Code, string? HighlightRange, bool ScrollReveal)
DiagramBlock    (DiagramSource Source, bool Interactive, string[]? Steps)
ComparisonBlock (MediaId Before, MediaId After, ComparisonMode Mode)
DecisionBlock   (string Title, string Context, string Choice, string Tradeoff)
MetricsBlock    (Metric[] Metrics)
EmbedBlock      (Url Url, EmbedProvider Provider)
```

**შენახვა:** `builder.OwnsMany(w => w.Blocks, b => b.ToJson())` — ბლოკები ცალკე არასდროს იძებნება.

### 1.4 ინვარიანტები (ტესტების სია)

- `Publish()` — მოითხოვს `Title`, `Summary`, მინიმუმ 1 ბლოკს, `CoverImage`-ს
- `Slug` — უნიკალური, immutable გამოქვეყნების შემდეგ; ცვლილება ქმნის `SlugHistory` ჩანაწერს
- `Blocks` — `Order` კონტიგუალურია, დუბლიკატის გარეშე
- `ColorPalette` — WCAG AA კონტრასტი აღსრულებული (ქვემოთ)
- `Feedback` — `Published` მხოლოდ `Pending`-იდან; `Reply` მხოლოდ `Published`-ზე
- `ShareLink` — `ExpiresAt > now` აქტიურობისთვის; `Token` კრიპტოგრაფიულად შემთხვევითი (≥128 bit)
- `Showcase` — მაქს. 4 featured; ყველა `WorkItemId` არსებობს და `Published`-ია

---

## 2. Composition Engine

დომენის ცალკე მოდული. მას იყენებს სექცია, ბლოკი და ბარათი — ერთი ენა მთელ სისტემაზე.

### 2.1 მოძრაობა

```csharp
public sealed record MotionSpec(
    MotionTrigger Trigger,        // OnLoad | OnScrollEnter | OnScrollProgress
                                  // | OnHover | OnPress | OnInView | Continuous
    IReadOnlyList<MotionTrack> Tracks,
    StaggerSpec? Stagger,
    ScrollBinding? Scroll,        // start, end, scrub, pin, snap
    MotionSpec? ReducedMotionFallback);

public sealed record MotionTrack(
    AnimatableProperty Property,  // Opacity | TranslateX/Y/Z | RotateX/Y/Z | Scale
                                  // | Skew | Blur | Brightness | Saturate
                                  // | ClipPath | Perspective | LetterSpacing | PathOffset
    IReadOnlyList<Keyframe> Keyframes,
    Duration Duration,
    Delay Delay);

public sealed record Keyframe(decimal AtProgress, decimal Value, Easing? Easing);

public sealed record Easing(
    EasingKind Kind,              // Linear | Standard | Emphasized | Custom | Spring
    decimal[]? CubicBezier,       // [x1,y1,x2,y2]
    SpringSpec? Spring);          // mass, stiffness, damping, velocity

public sealed record StaggerSpec(
    Duration Step, StaggerFrom From, StaggerOrder Order, decimal? GridAxis);
```

**ეს არის keyframe-ების ძრავა მონაცემებში.** გადადის 1:1 GSAP timeline-ზე ან Web Animations API-ზე.

**`MotionPreset` = შენახული `MotionSpec` სახელით.** Preset და სრული კონტროლი ერთი და იგივე მექანიზმია.

### 2.2 განლაგება

```csharp
public sealed record LayoutSpec(
    LayoutPrimitive Primitive,    // Stack | Grid | Masonry | Split
                                  // | Carousel | Scene3D | Marquee | Orbit | Sticky
    GridSpec? Grid,               // columns, gap, flow, autoFit, spanRules
    CarouselSpec? Carousel,       // axis, loop, snap, perspective, depth,
                                  // autoplay, dragInertia, tilt, wheelBehavior
    Scene3DSpec? Scene,           // camera, fov, lights, layers, parallaxDepth
    StickySpec? Sticky,
    ResponsiveOverrides Responsive);  // per breakpoint: primitive + spec
```

### 2.3 ბარათი

```csharp
public sealed record CardSpec(
    CardShell Shell,              // Flat | Elevated | Outlined | Glass | Bare
    AspectRatio Aspect,
    MediaFit MediaFit,
    IReadOnlyList<CardSlot> Slots,  // Media | Title | Summary | Tags | Meta | Actions
    MotionSpec? Enter,
    MotionSpec? Hover,
    MotionSpec? Press,
    Sizing Sizing);
```

ბარათი სლოტებისგან იწყობა — რიგი, ხილვადობა და თითოეული მდგომარეობის ანიმაცია დამოუკიდებელია.

### 2.4 ხელმისაწვდომობა როგორც ინვარიანტი

```csharp
public sealed record ColorPalette
{
    public static Result<ColorPalette> Create(Color bg, Color text, Color accent)
    {
        if (ContrastRatio(bg, text) < 4.5m)   return Result.Fail(ThemeErrors.TextContrast);
        if (ContrastRatio(bg, accent) < 3.0m) return Result.Fail(ThemeErrors.AccentContrast);
        return new ColorPalette(bg, text, accent);
    }
}
```

`MotionSpec`-ს **სავალდებულოდ** აქვს `ReducedMotionFallback`. `prefers-reduced-motion: reduce` → fallback, არა უბრალოდ გამორთვა.

### 2.5 რედაქტორი

**GUI-ს ნაცვლად: Monaco + JSON Schema + live preview.** ავტოკომპლიტი ყველა property-ზე, ვალიდაცია წერისას, 100% სიმძლავრე, ~3 დღე. GUI შემდეგ ემატება იმ 3–4 პარამეტრზე, რომელსაც ყველაზე ხშირად ცვლი.

---

## 3. AI ფენა

### 3.1 აგენტი — არქიტექტურა

```
ვიზიტორის კითხვა
  → topic guard (შენზე/პროექტებზეა?) → არა: თავაზიანი უარი
  → retrieval: cosine top-k შენს კორპუსზე
  → grounded prompt (მკაცრი დელიმიტერები)
  → LLM + tool calling
  → output validation (citation-ები არსებობს? PII არ გაჟონა?)
  → SSE streaming ვიზიტორთან
  → transcript log
```

**კორპუსი:** work item-ები, case study ბლოკები, ADR-ები, CV, შენ მიერ დაწერილი FAQ. ~300–500 chunk.

**ვექტორული ბაზა არ გჭირდება.** ამ ზომაზე in-memory cosine similarity (embedding-ები ქეშირებული, გადათვლა publish-ზე) სწრაფია და უფასო. pgvector/Qdrant — მხოლოდ თუ კორპუსი 10k chunk-ს გადააჭარბებს.

### 3.2 Grounding — რაც ამას ლეგიტიმურს ხდის

| წესი | იმპლემენტაცია |
|---|---|
| არასდროს გამოიგონოს | system prompt: „მხოლოდ მოწოდებული კონტექსტიდან. თუ პასუხი არ არის — თქვი" |
| ყოველი პასუხი მიკვლევადი | structured output: `{ answer, citations: [blockId] }`, UI აჩვენებს ლინკებს |
| ვალიდაცია | citation-ები რეალურ ბლოკებზე მიუთითებს? არა → fallback |
| თემის საზღვარი | ცალკე იაფი classifier ან პირველი ნაბიჯი |
| ტრანსკრიპტები | ყველა საუბარი ინახება, ადმინში გადახედვადი |
| Human handoff | „ამას Onise-ს გადავცემ" → ქმნის `Feedback` ჩანაწერს |

### 3.3 ხელსაწყოები (tool calling)

```csharp
send_cv(email)              // ვალიდაცია → CV PDF + tracked ShareLink → ფოსტა
get_share_link(context)     // ქმნის ShareLink-ს ამ ვიზიტორისთვის
show_project(workItemId)    // UI-ს ეუბნება პროექტის გახსნას
leave_message(name, email, body)  // → Feedback aggregate
book_call(slot)             // Cal.com / Google Calendar
download_cv()               // პირდაპირი ბმული, ივენთით
```

**`send_cv` — ღილაკზე ავტომატური გაგზავნა.** ბოტი კითხულობს ელფოსტას → ვალიდაცია (MX record check) → rate limit → CV + პერსონალური `ShareLink` → შენ იღებ Telegram შეტყობინებას.

### 3.4 დაცვა

- **Prompt injection:** მომხმარებლის ტექსტი მკაცრ დელიმიტერებში, არასდროს system prompt-ში; structured output; verdict-ის ვალიდაცია დომენში — LLM გვთავაზობს, აგრეგატი წყვეტს
- **Cost:** token budget/სესია, დღიური cap, იდენტური კითხვების ქეში, rate limit IP-ზე, model fallback (Haiku → Sonnet მხოლოდ საჭიროებისას)
- **Availability:** LLM ჩავარდა → FAQ-ს keyword ძებნა, არა 500
- **PII:** ვიზიტორის ელფოსტა მხოლოდ tool call-ში, არასდროს prompt-ში

### 3.5 AI სხვა ადგილებში

| გამოყენება | ღირებულება |
|---|---|
| ფიდბექის მოდერაცია | სპამი/შეურაცხყოფა → `Published` \| `Rejected` \| `Escalated` |
| Alt-text გენერაცია | a11y + SEO, ბევრ სურათზე აუცილებელი |
| CV/PDF იმპორტი | structured output → `Profile` + `Experience[]` + `Skill[]` |
| Repo → დრაფტი | README + ენები → `Summary` + `TechStack` |
| სემანტიკური ძებნა | იგივე embedding კორპუსი |
| **Interview prep** | ვაკანსიის ტექსტი → რომელი პროექტები წამოსწიო → ქმნის `ShareLink`-ს |

ყველა `IAiService`-ის უკან, timeout + fallback + ტესტებში mock.

---

## 4. ვიზიტორების ინტელექტი

### 4.1 რას აგროვებ (თანხმობის გარეშე, აგრეგირებულად)

```csharp
public sealed record VisitSession(
    SessionId Id,                    // ტრანზიენტული, cookie-ს გარეშე
    DateTimeOffset StartedAt,
    CountryCode? Country,            // CF-IPCountry header-იდან, IP არ ინახება
    DeviceClass Device, Viewport Viewport, ConnectionType? Connection,
    string? ReferrerHost, UtmParams? Utm,
    IReadOnlyList<PageVisit> Path,   // path, dwell, maxScroll
    IReadOnlyList<InteractionEvent> Events,
    Duration TotalTime,
    EngagementScore Score);
```

**Event-ები:** work item გახსნა, case study ბლოკის წაკითხვა, ვიდეოს ნახვის %, CV ჩამოტვირთვა, გარე ლინკზე კლიკი, ფორმის დაწყება/მიტოვება, ჩატის დაწყება.

**რას არ აგროვებ:** IP, fingerprint, session recording, cross-site tracking. კუკიები საერთოდ არ გჭირდება.

### 4.2 High-intent alert

```csharp
EngagementScore = w1·dwell + w2·caseStudiesRead + w3·cvDownload
                + w4·repeatVisit + w5·chatEngaged
```

ზღვარს გადააჭარბა → **მყისიერი Telegram შეტყობინება**: „მაღალი ინტერესი — Berlin, LinkedIn-იდან, 8 წთ, 3 case study, CV ჩამოტვირთა, ახლა Subtitle Translator-ზეა."

### 4.3 ცოცხალი ნაკადი

SSE endpoint → ადმინის დაშბორდი რეალურ დროში. ტექნიკურად საინტერესო, ვიზუალურად შთამბეჭდავი, PII-ს არ ეხება.

### 4.4 ატრიბუცია — სადაც ვინაობა ლეგიტიმურია

`ShareLink` → შენ იცი ვის გაუგზავნე. გახსნა, დრო, რომელი პროექტები, რამდენჯერ დაბრუნდა → Telegram.
ფორმა და ჩატი → ვიზიტორი თავად იდენტიფიცირდება.

**ანონიმური ვიზიტორის დეანონიმიზაცია არ კეთდება** — GDPR-ის ქვეშ სარისკოა და სწორედ იმ ადამიანებზე გავრცელდება, ვისაც შთაბეჭდილება უნდა მოახდინო.

---

## 5. შეტყობინებები

```csharp
public sealed record NotificationPreference(
    NotificationKind Kind,   // NewFeedback | HighIntentVisitor | ShareLinkOpened
                             // | CvRequested | ChatHandoff | BuildFailed | LinkRotted
    IReadOnlyList<Channel> Channels,   // Telegram | Email | Sms | WebPush
    QuietHours? QuietHours,
    Urgency MinimumUrgency);
```

**Telegram > SMS.** უფასო, მყისიერი, და შეტყობინებაში პირდაპირ ჩასვამ ღილაკებს **[დამტკიცება] [უარყოფა] [პასუხი]** — ფიდბექს ტელეფონიდან მოდერაციას უკეთებ. SMS (Twilio) fallback-ად რჩება იმავე ინტერფეისის უკან.

**მიწოდების გარანტია:** `Outbox` pattern — დომენის ივენთი იწერება იმავე ტრანზაქციაში, background dispatcher აგზავნის retry-ით. შეტყობინება არასდროს იკარგება.

---

## 6. ქეშირება — ხუთი ფენა

| ფენა | რა | TTL |
|---|---|---|
| **1. ბრაუზერი** | hashed assets `immutable, max-age=31536000`; HTML `no-cache` + ETag | ∞ / 0 |
| **2. Service Worker** | app shell, offline fallback, stale-while-revalidate | — |
| **3. CDN (Cloudflare)** | HTML edge cache + **cache tags**, `stale-while-revalidate=60`, `stale-if-error=86400` | 5 წთ |
| **4. Output cache** | ASP.NET Core `OutputCache` tag-ებით | 10 წთ |
| **5. HybridCache** | L1 in-memory + L2 Redis, stampede protection ჩაშენებული (.NET 9) | 1 სთ |

### 6.1 ინვალიდაცია დომენის ივენთებით

```csharp
WorkItemPublished  → evict: work:{id}, portfolio:{slug}, sitemap, feed, search-index
FeedbackPublished  → evict: work:{targetId}, testimonials
ThemeApplied       → evict: portfolio:{slug}, og:{slug}
ProfileUpdated     → evict: portfolio:*, cv, jsonld
```

ივენთი → tag evict → Cloudflare purge-by-tag API. **მთელი ქეში არასდროს იწმინდება.**

### 6.2 დამატებით

- **Negative caching:** 404-ები 60 წმ, სკანერების წინააღმდეგ
- **Vary:** ანონიმურ მარშრუტებზე კუკიები არ ფრაგმენტირებს ქეშს (admin cookie ცალკე path-ზე)
- **Cache key:** საჯარო მარშრუტზე იდენტობა არასდროს შედის გასაღებში
- **EF Core:** compiled queries, `AsNoTracking()`, `AsSplitQuery()` კოლექციებზე
- **Read model:** `PortfolioViewDto` წინასწარ დაპროექცირებული, არა join-ები მოთხოვნისას
- **ინდექსები:** `Slug` unique, `(PortfolioId, State, Kind, Order)`, covering index read projection-ზე

---

## 7. უსაფრთხოება

### 7.1 HTTP headers

```
Content-Security-Policy: default-src 'self'; script-src 'self' 'nonce-{n}' 'strict-dynamic';
  style-src 'self' 'nonce-{n}'; img-src 'self' data: https://cdn.{domain};
  media-src 'self' https://cdn.{domain}; frame-ancestors 'none'; base-uri 'self'
Strict-Transport-Security: max-age=63072000; includeSubDomains; preload
X-Content-Type-Options: nosniff
Referrer-Policy: strict-origin-when-cross-origin
Permissions-Policy: geolocation=(), microphone=(), camera=(), interest-cohort=()
Cross-Origin-Opener-Policy: same-origin
Cross-Origin-Resource-Policy: same-site
```

**CSP nonce-ებთან GSAP/Three.js რთულია — მაგრამ SSR-ით შესაძლებელია.** `unsafe-inline` არ გამოიყენო; nonce გენერირდება მოთხოვნაზე და SSR-ის დროს ინექცირდება.

### 7.2 ავტორიზაცია

- **Passkeys (WebAuthn)** ადმინისთვის — ASP.NET Core Identity-ს მხარდაჭერა .NET 10-ში; ალტერნატივა Fido2.NET
- TOTP fallback; პაროლი მხოლოდ სარეზერვო
- Admin cookie: `HttpOnly`, `Secure`, `SameSite=Strict`, ცალკე path
- Authorization handler თითო აგრეგატზე — IDOR-ის წინააღმდეგ; კლიენტის ID-ს არასდროს ენდობი

### 7.3 შეყვანა და ატვირთვები

- FluentValidation Application ფენაზე, **დომენის ინვარიანტების დუბლირების გარეშე**
- **Markdown sanitization სავალდებულოა** — მომხმარებლის Markdown → HTML არის XSS-ის მთავარი ვექტორი. Allow-list, `javascript:` სქემების ბლოკი
- ატვირთვა: magic bytes (არა გაფართოება), ზომის ლიმიტი, სურათის **ხელახალი დაკოდირება** (EXIF და payload-ების მოცილება), ცალკე origin-იდან სერვირება
- Rate limiting: ASP.NET Core rate limiter — sliding window ფიდბექზე, token bucket AI-ზე, concurrency ატვირთვაზე
- **Cloudflare Turnstile** ფორმებზე (უფასო, privacy-friendly) + honeypot ველი + timing check

### 7.4 ოპერაციული

- Secrets: user-secrets dev / env + Key Vault prod; repo-ში არასდროს
- Audit log ყველა admin მოქმედებაზე (ვინ, რა, როდის, ძველი → ახალი)
- `dotnet list package --vulnerable` + Dependabot CI-ში, build-ს ტეხს
- SBOM გენერაცია რელიზზე
- GDPR: ფიდბექის ავტორისთვის export/delete, retention policy, cookie-free ანალიტიკა

---

## 8. წარმადობა

**მიზნები:** LCP < 2.0s · INP < 200ms · CLS < 0.05 · JS < 150KB (საჯარო)

- Angular SSR + **incremental hydration** (`@defer (hydrate on viewport)`)
- Critical CSS inline, დანარჩენი გადადებული
- **ფონტი:** self-hosted, subset — ქართული გლიფები მძიმეა. `unicode-range`-ით ka/latin გაყოფა, `font-display: swap`, LCP ფონტის preload
- სურათები: AVIF + WebP fallback, `srcset`, `NgOptimizedImage`, `fetchpriority=high` hero-ზე, ცხადი `width`/`height`
- ვიდეო: HLS adaptive, poster, `preload=none`, lazy
- **Three.js მხოლოდ ერთ სექციაზე**, dynamic import + IntersectionObserver. INP-ის მთავარი რისკი JS-ია, არა LCP
- `preconnect` CDN-ზე, HTTP/3, Brotli
- Admin bundle სრულად lazy — ვიზიტორი რედაქტორის კოდს არ ტვირთავს
- `Server-Timing` header დებაგისთვის

---

## 9. საიმედოობა და დაკვირვებადობა

| მექანიზმი | დანიშნულება |
|---|---|
| Health checks | `/healthz/live`, `/healthz/ready` (DB + Redis + storage probes) |
| **Polly** | retry + jitter, circuit breaker, timeout ყველა გარე გამოძახებაზე |
| **Outbox** | დომენის ივენთები → გარანტირებული მიწოდება |
| Idempotency keys | ყველა mutating endpoint-ზე |
| Background jobs | persistent queue; მიგრაციები ცალკე job-ად, არა startup-ზე |
| **OpenTelemetry** | traces + metrics; Serilog structured logs; correlation ID ყველგან |
| Sentry | შეცდომების ტრეკინგი source map-ებით |
| Uptime monitor | გარე შემოწმება, Telegram alert |
| Feature flags | სარისკო ცვლილებების თანდათანობითი გაშვება |
| **Backup + restore drill** | ყოველდღიური; აღდგენა **ტესტირებული**, არა მხოლოდ დაგეგმილი |

**Degradation მატრიცა:**

| ჩავარდა | ქცევა |
|---|---|
| Redis | L1 in-memory ქეში, საიტი მუშაობს |
| AI | მოდერაცია → `Pending`; ჩატი → FAQ ძებნა |
| მედია-პაიპლაინი | ატვირთვა რიგში რჩება, `Processing` სტატუსი |
| Telegram | ფოსტაზე გადართვა |
| DB | 503 + retry-after, სტატიკური fallback CDN-იდან |

---

## 10. SEO

### 10.1 რენდერინგი

საჯარო მარშრუტები **სავალდებულოდ** SSR. Admin — CSR. ეს ერთი გადაწყვეტილება ყველა დანარჩენ SEO პუნქტზე მნიშვნელოვანია.

### 10.2 Structured data (schema.org)

| ტიპი | Schema |
|---|---|
| პროფილი | `Person` + `ProfilePage` |
| `SoftwareProject` | `SoftwareSourceCode` + `SoftwareApplication` |
| `MediaProduction` | **`VideoObject`** (thumbnailUrl, duration, uploadDate, contentUrl) |
| `DesignWork` | `CreativeWork` / `ImageObject` |
| ნავიგაცია | `BreadcrumbList`, `WebSite` |

**ვიდეო SEO ცალკე არხია** — `VideoObject` + **ცალკე video sitemap** იძლევა Google Video-ს ინდექსაციას და rich result-ს. AI-პროდაქშენის სექციისთვის ეს ყველაზე დიდი ერთჯერადი მოგებაა.

### 10.3 მარშრუტები და კანონიკალიზაცია

| მარშრუტი | ინდექსი |
|---|---|
| `/`, `/p/{slug}`, `/p/{slug}/work/{workSlug}` | ✓ self-canonical |
| `/p/{slug}/media`, `/all` | ✓ უნიკალური title/description |
| `/architecture`, `/themes` | ✓ |
| `/s/{token}` | `noindex`, canonical → `/p/{slug}` |
| `/admin/**`, `/preview/**` | `noindex`, robots disallow |

- **301** ძველი slug-იდან (`SlugHistory` + middleware) — ამის გარეშე slug-ის ცვლილება SEO-ს კლავს
- **410 Gone** წაშლილზე, **404** გამოუქვეყნებელზე
- `hreflang` ka/en, თუ ორენოვანი იქნება

### 10.4 შიდა ბმულების გრაფი

ყოველი work item ბოლოში აჩვენებს მონათესავეს საერთო `Technology`/`Tool`-ის მიხედვით. ავტომატური შიდა ლინკების ქსელი — ერთ-ერთი ყველაზე დაუფასებელი SEO ფაქტორი, და უფასოდ გამოდის, რადგან ტექნოლოგიები ლუკაპია.

### 10.5 ავტომატიზაცია

`WorkItemPublished` → sitemap regen → **IndexNow ping** → OG image გენერაცია → cache purge by tag.

---

## 11. ადმინი

| ფუნქცია | პრიორიტეტი |
|---|---|
| Split-screen live preview | კრიტიკული |
| Draft + `/preview/{token}` | კრიტიკული |
| ვერსიები + rollback (snapshot ყოველ publish-ზე) | კრიტიკული |
| Monaco + JSON Schema კომპოზიციისთვის | მაღალი |
| Cmd+K palette | მაღალი |
| Preset-ად შენახვა | მაღალი |
| Device preview (mobile/tablet/desktop) | საშუალო |
| Drag & drop ბლოკების და სექციების | საშუალო |
| ფიდბექის inbox | კრიტიკული |
| ვიზიტორების ცოცხალი დაშბორდი | საშუალო |
| ჩატის ტრანსკრიპტები | მაღალი |

---

## 12. ინოვაციური ელემენტები

1. **`/architecture`** — Roslyn-ით build-time გენერირებული solution-ის დამოკიდებულების გრაფი, ინტერაქტიულად რენდერილი. კოდიდან გენერირებული, ანუ ვერასდროს მოძველდება.
2. **High-intent alert** — CRM-ის აზროვნება პორტფოლიოზე.
3. **Interview prep აგენტი** — ვაკანსია → რომელი პროექტები → `ShareLink`.
4. **ShareLink + ვიდეო-შესავალი** — 30 წამი, შენ საუბრობ კონკრეტულ ვაკანსიაზე. AI-პროდაქშენის უნარი პირდაპირ სამსახურის ძებნაზე.
5. **ინტერაქტიული case study** — `DiagramBlock` ნაბიჯებით: v1 → v2 → საბოლოო არქიტექტურა.
6. **Grounded აგენტი citation-ებით** — ინჟინერია არის შთამბეჭდავი, არა ჩატი.

**რაც არ ღირს:** კურსორის სითხის სიმულაცია, WebGL ფონები, preloader პროგრეს-ბარით, მძიმე გვერდის ტრანზიციები. ეს ნელ საიტს ნიშნავს, არა ინოვაციას.

---

## 13. ტესტების პირამიდა

| დონე | რა | ინსტრუმენტი |
|---|---|---|
| Unit | დომენის ინვარიანტები, `MotionSpec` ვალიდაცია, კონტრასტი | xUnit + FluentAssertions |
| Unit | Application handler-ები, mock-ებით | xUnit + NSubstitute |
| Architecture | Domain არ იცნობს Infrastructure-ს | NetArchTest |
| Integration | რეალური SQL Server + Redis | **Testcontainers** |
| Contract | OpenAPI schema არ გატყდა | Verify snapshots |
| E2E | publish, add work, feedback, chat, share link | Playwright |
| Visual | ბლოკებისა და ბარათების snapshot-ები | Playwright screenshots |
| Perf | ბიუჯეტები PR-ზე | Lighthouse CI |
| Security | ცნობილი მოწყვლადობები | `dotnet list package --vulnerable` |

---

## 14. აწყობის რიგი

| ეტაპი | შიგთავსი | ვადა |
|---|---|---|
| **1** | Domain + WorkItem + Blocks + API + Angular SSR + Docker + CI/CD + **deploy** | 3 კვ. |
| **2** | Composition engine + Monaco + preview + draft/versions + preset-ები | 2 კვ. |
| **3** | Feedback + Telegram + outbox + SEO სრულად + `/architecture` | 2 კვ. |
| **4** | ShareLink + ვიზიტორების ინტელექტი + high-intent + მედია-პაიპლაინი | 2 კვ. |
| **5** | AI აგენტი (grounding + tools) + მოდერაცია + alt-text + CV იმპორტი | 2 კვ. |
| **6** | 3D სცენა + ქეშის სრული ფენები + უსაფრთხოების გამკაცრება + Lighthouse | 1–2 კვ. |

**ჯამში ~12–14 კვირა** ერთი ადამიანისთვის, სრული სახით.

**ეტაპი 1 უკვე გამოსაქვეყნებელია და განაცხადებში ჩასასმელია.** ყოველი შემდეგი ეტაპი ცოცხალ საიტზე ემატება — არსად არ არის მომენტი, როცა საიტი „ჯერ არ მუშაობს".

---

## 15. საზღვრები, რომლებიც არ იცვლება

მოგვიანებით რაც არ უნდა დაამატო, ეს გადაწყვეტილებები არ გადაკეთდება:

1. `Portfolio` და `WorkItem` ცალკე აგრეგატებია
2. `Feedback`, `ShareLink`, `Conversation` — დამოუკიდებელი ლაიფსაიკლი, ID-რეფერენსები
3. `Composition` — ცალკე დომენური მოდული, არავის ეკუთვნის
4. Multi-tenant მოდელი (`OwnerId` ყველგან), single-tenant გაშვება
5. კონტენტი მონაცემია, პრეზენტაცია კოდი
6. ყველა გარე დამოკიდებულება ინტერფეისის უკან, fallback-ით
7. ასისტენტი გვთავაზობს — გარეთ მიმართულ მოქმედებას მფლობელი ადასტურებს

---

## 16. ასისტენტი — „ერთი ტვინი, ორი სახე"

ჯარვისის განცდის მიღწევადი ვერსია: **ორკესტრაცია + კონტექსტი**, არა ცნობიერება. ერთი ბირთვი, ორი ინტერფეისი.

### 16.1 Assistant Core

```csharp
public interface IAssistantCore
{
    // Context providers — რას ხედავს ტვინი
    // ContentCorpus | AnalyticsAggregates | FeedbackInbox
    // | ShareLinkActivity | DeployStatus | SearchIndex

    // Tool registry — რა შეუძლია
    // visitor tools (§3.3) + owner tools (§16.3)

    // Policy layer — რა შეუძლია დამოუკიდებლად და რა მოითხოვს დადასტურებას
}
```

**პოლიტიკის წესი:** კითხვაზე პასუხი — ავტონომიური. გარეთ მიმართული მოქმედება (ფოსტა, publish, unpublish, ShareLink) — **ყოველთვის confirm step**. ყველაფერი audit log-ში.

### 16.2 ვიზიტორის სახე (აზუსტებს §3-ს)

- Grounded RAG + tools — უცვლელი
- **პროაქტიული შეთავაზებები:** ორი case study წაიკითხა → დისკრეტული ბარათი „გინდა 2-წუთიანი ვერსია backend როლებისთვის?" — dismissable, frequency-capped (მაქს. 1/სესია), არასდროს modal
- **ხმა opt-in რეჟიმია** ჩატში (TTS/Web Speech), არა ავტომატური მისალმება — მოსაუბრე ავატარი, რომელიც თავად ამოდის, Clippy-ს პრობლემაა და ვიზიტორს აფრთხობს
- ვიზიტორის მეხსიერება მხოლოდ სესიის ფარგლებში (privacy); ჯვარედინი ვიზიტების ამოცნობა არ კეთდება

### 16.3 მფლობელის სახე — admin copilot (ახალი)

| შესაძლებლობა | მაგალითი |
|---|---|
| ყოველკვირეული digest | „340 ვიზიტი, +40% წინა კვირასთან; ტოპ წყარო LinkedIn; ტოპ გვერდი Subtitle Translator" |
| ანომალიების შემჩნევა | „სამშაბათს ტრაფიკის ნახტომი Hacker News-იდან — გინდა ვნახო რომელი გვერდიდან?" |
| Insight შეთავაზებები | „X-ს მაღალი ჩასქროლვა აქვს, მაგრამ CV-ს არავინ ტვირთავს — CTA დაამატე?" |
| ფიდბექის დრაფტები | ყოველ ახალ ფიდბექზე პასუხის მონახაზი, შენ არედაქტირებ და აქვეყნებ |
| ბუნებრივი ენით ბრძანებები | „შექმენი ShareLink TBC-სთვის, Subtitle Translator წინ" → preview → confirm |
| Interview prep (§12.3) | ვაკანსიის ტექსტი → რელევანტური პროექტები → მზა ShareLink |

Digest მიდის Telegram-ში — იმავე არხში, სადაც შეტყობინებები. ასისტენტთან საუბარიც შესაძლებელია პირდაპირ Telegram-იდან (bot webhook → Assistant Core), ანუ ადმინში შესვლა არ გჭირდება.

---

## 17. Audience lens — ვიზიტორის პერსონალიზაცია

ერთი გადამრთველი საიტის თავში: **Recruiter | Engineer | Client**.

| Lens | აქცენტი | Case study | CTA |
|---|---|---|---|
| Recruiter | შედეგები, ვადები, სტეკი | შეჯამება + მეტრიკები | CV, ზარის დაჯავშნა |
| Engineer | არქიტექტურა, ADR-ები, კოდი | სრული სიღრმე | GitHub, /architecture |
| Client | ვიზუალი, ვიდეო, ბრენდები | გალერეა წინ | კონტაქტი |

- **იმპლემენტაცია:** `LensSpec` — section/block ხილვადობისა და აქცენტის overrides. არსებულ Composition სისტემაზე ჯდება, ახალი ძრავა არ სჭირდება
- **ShareLink ატარებს ნაგულისხმევ lens-ს** — რეკრუტერს პირდაპირ რეკრუტერის ხედს უგზავნი
- ინახება localStorage-ში; პირველი ვიზიტისას დისკრეტული შეკითხვა, არა modal
- **SEO:** lens კლიენტის მხარეს მუშაობს, ერთი canonical URL — duplicate content არ იქმნება

---

## 18. საჯარო ძებნა + Cmd+K ვიზიტორისთვის

- იგივე embedding კორპუსი, რომელიც ჩატს კვებავს → `/search` + inline შედეგები
- **Cmd+K palette ვიზიტორსაც:** ნავიგაცია, ძებნა, მოქმედებები (CV ჩამოტვირთვა, ჩატის გახსნა, lens-ის ცვლა)
- Fallback: SQL full-text ინდექსი, თუ AI ფენა მიუწვდომელია

---

## 19. i18n სტრატეგია

- **პირველადი ენა ინგლისურია** — აუდიტორია რეკრუტერებია, მათ შორის საერთაშორისო
- ქართული ვერსია per work item, არჩევითი — v1-ს არ აჩერებს
- `hreflang` ka/en; CV ორივე ენაზე ცალკე გენერირდება
- UI სტრიქონები Angular i18n-ით თავიდანვე — მოგვიანებით გადაკეთება ძვირია

---

## 20. ელფოსტის ინფრასტრუქტურა

`send_cv` მკვდარია, თუ წერილი სპამში ვარდება.

- **SPF + DKIM + DMARC** (p=quarantine → p=reject), გაგზავნა ცალკე სუბდომენიდან (`mail.{domain}`)
- Bounce/complaint webhooks → suppression list — დაბლოკილ მისამართზე მეორედ არ იგზავნება
- **CV იგზავნება არა attachment-ად, არამედ ხელმოწერილი, ვადიანი ShareLink-ით** — მიწოდებაც უკეთესია, ატრიბუციაც უფასოდ მოდის (ნახე ვინ და როდის გახსნა), და საჭიროებისას გაუქმებადია
- `send_cv` დაცვა: MX check, rate limit ელფოსტაზე და IP-ზე, დღიური cap

---

## 21. QA — გაღრმავება

| ტექნიკა | რას იჭერს |
|---|---|
| **axe-core Playwright-ში** | a11y დარღვევები როგორც CI gate, არა რეკომენდაცია |
| დეტერმინისტული ანიმაციის რეჟიმი | visual snapshot-ები არ ციმციმებს — დრო გაყინული, random seed ფიქსირებული |
| **Fault-injection ტესტები** | Testcontainers აჩერებს Redis-ს/DB-ს → degradation მატრიცა (§9) მტკიცდება ტესტით, არა იმედით |
| k6 smoke load | საჯარო მარშრუტები p95 < 300ms დატვირთვაზე |
| Stryker.NET mutation testing | დომენის ტესტები რეალურად ამოწმებენ თუ მხოლოდ გადიან |
| Test data builders | ObjectMother pattern — ტესტები იკითხება როგორც სცენარები |

---

## 22. AI-კრაულერები და llms.txt

რეკრუტერები სულ უფრო ხშირად იყენებენ AI აგენტებს კანდიდატების კვლევისას — საიტი მათთვისაც წაკითხვადი უნდა იყოს.

- **`llms.txt` + `llms-full.txt`** გენერირდება კორპუსიდან publish-ზე — სტრუქტურირებული, ციტირებადი შეჯამება
- robots.txt-ში ცხადი პოლიტიკა AI კრაულერებზე (GPTBot, ClaudeBot, PerplexityBot): საჯარო კონტენტზე **დაშვებული** — პორტფოლიოს მიზანი მოძიებადობაა
- Structured data (§10.2) ორმაგ როლს ასრულებს: Google rich results + AI-წაკითხვადობა

---

## 23. მდგომარეობები, სადაც დახვეწილობა ცხოვრობს

Hero-ს ყველა აკეთებს კარგად. განსხვავება ჩანს აქ:

- **404** — მინი-ინტერაქცია + ძებნა + ბოლო პროექტები, არა ცარიელი გვერდი
- **ცარიელი მდგომარეობები** — სექცია ფიდბექის გარეშე, ძებნა შედეგის გარეშე: ყოველს აქვს დიზაინი
- **სკელეტონები საბოლოო განლაგების ზუსტი ფორმით** — CLS = 0 ჩატვირთვისას
- შეცდომის ტოსტები retry ღილაკით; ფორმის მიკროკოპი (რა მოხდა, რა გავაკეთო)
- **Print stylesheet** case study-ებზე და CV გვერდზე — ბეჭდვა/PDF სუფთა გამოდის
- Reading progress + TOC გრძელ case study-ებზე
- ხილული **motion pause** კონტროლი 3D სექციაზე — reduced-motion-ის გარდა, ხელითაც გამორთვადი
- Custom `:focus-visible` — კლავიატურით ნავიგაცია ლამაზია, არა მხოლოდ შესაძლებელი

**მონაცემთა შენახვის ფანჯარა:** ნედლი ივენთები 90 დღე → შემდეგ მხოლოდ აგრეგატები. ღიად წერია privacy გვერდზე — გამჭვირვალობა დიზაინის ნაწილია.

---

## 24. აწყობის რიგი — საბოლოო

| ეტაპი | შიგთავსი | ვადა |
|---|---|---|
| **1** | Domain + WorkItem + Blocks + API + SSR + Docker + CI/CD + **deploy** | 3 კვ. |
| **2** | Composition engine + Monaco + preview + versions + preset-ები | 2 კვ. |
| **3** | Feedback + Telegram + outbox + ელფოსტის ინფრა + SEO სრულად + `/architecture` | 2 კვ. |
| **4** | ShareLink + ვიზიტორების ინტელექტი + high-intent + მედია-პაიპლაინი | 2 კვ. |
| **5** | **Assistant Core + ორივე სახე** + მოდერაცია + alt-text + ძებნა/Cmd+K | 2–3 კვ. |
| **6** | Audience lens + 3D სცენა + llms.txt + ქეშის სრული ფენები + QA გაღრმავება | 2 კვ. |

**ჯამში ~14–16 კვირა.** ეტაპი 1 უცვლელია და გამოქვეყნებადი — ყველაფერი დანარჩენი ცოცხალ საიტზე ემატება.
