import { DOCUMENT, Location } from '@angular/common';
import { Injectable, InjectionToken, TransferState, computed, effect, inject, makeStateKey, signal, untracked } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router } from '@angular/router';
import { ThemeApplier } from 'design';
import { catchError, combineLatest, distinctUntilChanged, filter, map, of, shareReplay, startWith, switchMap, tap } from 'rxjs';
import { PortfolioApi } from '../api/portfolio-api';
import {
  ApiProblem, Architecture, AudienceLens, Feedback, MediaRef, Page, PageSummary, PortfolioAward, Profession,
  PublicPortfolio, PublicSite, Vocabulary, WorkItemSummary
} from '../api/models';
import { leadFirst } from './lens';
import { ThemeModeStore } from './theme-mode';
import { copyLanguage } from '../../public/copy';

/** The portfolio a deployment shows when nothing names another. */
export const DEFAULT_PORTFOLIO = 'onise';

/** The slug the server render used, handed to the browser so both read the same portfolio. */
export const PORTFOLIO_SLUG_KEY = makeStateKey<string>('folio.portfolio');

/** A slug as the API writes one: lower-case letters, digits and hyphens. */
export function portfolioSlug(value: string | null | undefined): string {
  const slug = (value ?? '').trim().toLowerCase();
  return /^[a-z0-9](?:[a-z0-9-]{0,58}[a-z0-9])?$/.test(slug) ? slug : DEFAULT_PORTFOLIO;
}

/**
 * Which portfolio this deployment shows. One owner, one site: the slug is configuration, not a
 * route segment, so `/work/signal-loss` reads the way a link is written. The server reads it
 * from `FOLIO_PORTFOLIO` (app.config.server.ts) and writes it into the transfer state; the
 * browser reads it back from there, so a second site process for a second owner needs no build
 * of its own. Without either it is the default.
 */
export const PORTFOLIO_SLUG = new InjectionToken<string>('PORTFOLIO_SLUG', {
  providedIn: 'root',
  factory: () => portfolioSlug(inject(TransferState).get(PORTFOLIO_SLUG_KEY, DEFAULT_PORTFOLIO))
});

/** The query parameter that names a face: `/?as=game`. */
export const PROFESSION_PARAM = 'as';

/** `?as=all`: every face at once, nothing narrowed. */
export const ALL_FACES = 'all';

/** The query parameter that names a language: `/work/signal-loss?lang=ka`. Absent is the owner's own. */
export const LANGUAGE_PARAM = 'lang';

/** The query parameter that names the reader's lens: `/work?lens=Engineer`. */
export const LENS_PARAM = 'lens';

/** Where a lens a link brought is remembered, so the next visit reads the same way. */
const LENS_KEY = 'folio.lens';
/** The owner's name from the last visit that reached the API, for a visit that cannot. */
const NAME_KEY = 'folio.owner';
const LENSES: readonly AudienceLens[] = ['Recruiter', 'Engineer', 'Client'];

function asLens(value: string | null | undefined): AudienceLens | null {
  return LENSES.find(l => l.toLowerCase() === value?.trim().toLowerCase()) ?? null;
}

/**
 * What every page needs and nothing should fetch twice.
 *
 * The portfolio (sections, profile, skills, history, contact, media, professions), the
 * vocabulary (the names behind every id), the awards, the testimonials and the owner's pages.
 * Each is one request, shared, replayed to whoever asks next; the header, the footer and a
 * page read the same signal. Under SSR the requests run once on the server and the transfer
 * cache hands the browser the bodies, so hydration makes no request at all.
 *
 * The **profession** lives here because it is the one piece of state every page reads: which
 * face of the portfolio this visitor sees. It comes from `?as=` on the address - so a link
 * carries it - and falls back to the owner's default. Everything with `disciplineIds` asks
 * `shows()` before it renders; the work is fetched already narrowed.
 */
@Injectable({ providedIn: 'root' })
export class SiteStore {
  private readonly api = inject(PortfolioApi);
  private readonly document = inject(DOCUMENT);
  private readonly router = inject(Router);
  private readonly themes = inject(ThemeApplier);
  private readonly themeMode = inject(ThemeModeStore);
  readonly slug = inject(PORTFOLIO_SLUG);

  /**
   * The address, after redirects - the one source the face and the language are read from. Until
   * the first navigation ends the router's own answer is "/", so the address the page was opened
   * at stands in: in the browser that wait is the page's code downloading, and a Georgian page
   * read "/" there, spoke English while it hydrated and Georgian again a second later (the Georgian
   * Home on a phone: CLS 0.147), and asked the API for the English profile on the way.
   */
  private readonly opened = this.router.navigated ? this.router.url : (inject(Location).path() || '/');
  private readonly url = toSignal(
    this.router.events.pipe(
      filter((e): e is NavigationEnd => e instanceof NavigationEnd),
      map(e => e.urlAfterRedirects),
      startWith(this.opened)
    ),
    { initialValue: this.opened }
  );

  private param(name: string): string | null {
    return new URL(this.url(), 'http://folio.local').searchParams.get(name);
  }

  // --- the language ----------------------------------------------------------------------------

  /**
   * The language the visitor asked for, `?lang=ka`, or null for the owner's own. In the address so
   * a link carries it and the server renders it; every read that has a translation asks in it.
   */
  readonly language = computed<string | null>(() => this.param(LANGUAGE_PARAM)?.trim().toLowerCase() || null);

  private readonly language$ = toObservable(this.language).pipe(distinctUntilChanged());

  /** Bumped by "Try again" on a page whose portfolio did not arrive: the read is asked again. */
  private readonly attempt = signal(0);

  private readonly loaded$ = combineLatest([this.language$, toObservable(this.attempt)]).pipe(
    map(([lang]) => lang),
    switchMap(lang =>
      this.api.portfolio(this.slug, lang).pipe(
        map(portfolio => ({ portfolio: portfolio as PublicPortfolio | null, problem: null as ApiProblem | null })),
        catchError((problem: ApiProblem) => of({ portfolio: null as PublicPortfolio | null, problem }))
      )
    ),
    shareReplay(1)
  );
  private readonly vocabulary$ = this.api.vocabulary().pipe(shareReplay(1));

  /** `null` until it arrives; `problem` when the API said no, so a page can say why. */
  readonly portfolio = toSignal(this.loaded$.pipe(map(l => l.portfolio)), { initialValue: null as PublicPortfolio | null });
  readonly problem = toSignal(this.loaded$.pipe(map(l => l.problem)), { initialValue: null as ApiProblem | null });

  /** Ask again for everything that failed: the portfolio, its work and the platform's description. */
  retry(): void {
    this.attempt.update(n => n + 1);
  }

  /** Set by the browser after the first paint from what the last good visit left. */
  private readonly rememberedName = signal<string | null>(null);

  /** The owner's language and every one the profile is translated into, the owner's first. */
  readonly languages = computed<readonly string[]>(() => {
    const p = this.portfolio();
    if (!p) return [];
    return [...new Set([p.defaultLocale, ...(p.translations ?? [])].filter(Boolean).map(l => l.toLowerCase()))];
  });

  /**
   * The languages the page on screen exists in and the one it was served in, when the page knows
   * better than the portfolio - a case study with no Georgian version has no Georgian alternate.
   * Set by such a page, cleared when it goes; the shell writes the head from it.
   */
  readonly pageLanguages = signal<{ languages: readonly string[]; served: string | null } | null>(null);

  /** The language the profile was served in: the translation asked for, else the owner's. */
  readonly served = computed(() => this.portfolio()?.language || this.portfolio()?.defaultLocale || null);

  /**
   * The language the site's own words are in (public/copy.ts): the one in the address, else the
   * owner's own, else English. The address without `?lang=` is the owner's language
   * (`chooseLanguage`), so a portfolio written in Georgian speaks Georgian there too - reading only
   * the address gave it English buttons and headings around Georgian content.
   */
  readonly words = computed(() => this.language() ?? this.portfolio()?.defaultLocale?.toLowerCase() ?? 'en');

  /**
   * Switch language. The address changes, so the choice is a link, the back button undoes it and
   * the server renders it; the owner's own language is the address without the parameter.
   */
  chooseLanguage(code: string): void {
    const own = this.portfolio()?.defaultLocale?.toLowerCase();
    void this.router.navigate([], {
      queryParams: { [LANGUAGE_PARAM]: code.toLowerCase() === own ? null : code.toLowerCase() },
      queryParamsHandling: 'merge',
      state: { language: true }
    });
  }

  // --- the theme -------------------------------------------------------------------------------

  /**
   * The owner's theme, by the id the portfolio names, inlined into the head as a stylesheet. On the
   * server this is part of the render, so the first paint is already in it; without a theme the
   * built-in tokens stand.
   */
  readonly theme = toSignal(
    toObservable(computed(() => this.portfolio()?.themeId ?? null)).pipe(
      distinctUntilChanged(),
      switchMap(id => (id ? this.api.theme(id).pipe(catchError(() => of(null))) : of(null)))
    ),
    { initialValue: null }
  );

  readonly vocabulary = toSignal(this.vocabulary$.pipe(catchError(() => of(null))), {
    initialValue: null as Vocabulary | null
  });

  readonly awards = toSignal(this.api.awards(this.slug).pipe(catchError(() => of([]))), {
    initialValue: [] as PortfolioAward[]
  });

  /** Which page of the references is shown; About pages past the first twenty. */
  readonly feedbackPage = signal(1);

  private readonly feedbackRead = toSignal(
    toObservable(this.feedbackPage).pipe(
      switchMap(page => this.api.feedback(this.slug, page).pipe(
        map(p => ({ state: 'ready' as LoadState, page: p as Page<Feedback> | null })),
        catchError(() => of({ state: 'failed' as LoadState, page: null as Page<Feedback> | null })),
        startWith({ state: 'loading' as LoadState, page: null as Page<Feedback> | null })
      ))
    ),
    { initialValue: { state: 'loading' as LoadState, page: null as Page<Feedback> | null } }
  );
  readonly feedback = computed(() => this.feedbackRead().page);
  /** Whether the references are still on their way, arrived, or could not be read. */
  readonly feedbackState = computed(() => this.feedbackRead().state);

  readonly pages = toSignal(
    this.language$.pipe(switchMap(lang => this.api.pages(this.slug, lang).pipe(catchError(() => of([] as PageSummary[]))))),
    { initialValue: [] as PageSummary[] }
  );

  /**
   * The owner's site settings as a visitor's page honours them. Null until it arrives, and null
   * when it cannot: every reader of it falls back to what the page would do without it.
   */
  private readonly settings$ = this.api.site(this.slug).pipe(
    map(s => s as PublicSite | null),
    catchError(() => of(null as PublicSite | null)),
    shareReplay(1)
  );
  readonly settings = toSignal(this.settings$, { initialValue: null as PublicSite | null });
  /** True once the settings have answered or failed: what waits on them waits no longer. */
  readonly settingsKnown = toSignal(this.settings$.pipe(map(() => true)), { initialValue: false });

  /**
   * The owner's name wherever the shell needs it: the portfolio's, else the site settings', else
   * the one this browser remembers from a visit that reached the API. Null when none is known; the
   * shell then says nothing rather than "Folio", or a copyright line with no one in it.
   */
  readonly ownerName = computed(() =>
    this.portfolio()?.fullName || this.settings()?.siteName || this.rememberedName() || null
  );

  /**
   * Whether a visitor may ask for the CV by email: the site's own flag when the API sends one, and
   * yes until it does. A site with no way to send mail says so here, and the form is not drawn.
   */
  readonly cvByEmail = computed(() => {
    const flag = (this.settings() as (PublicSite & { cvByEmail?: boolean | null }) | null)?.cvByEmail;
    return flag !== false;
  });

  /** The platform describing itself - the hero's line of proof, Home's last section, the colophon. */
  private readonly architectureRead = toSignal(
    toObservable(this.attempt).pipe(
      switchMap(() => this.api.architecture().pipe(
        map(a => ({ state: 'ready' as LoadState, value: a as Architecture | null, problem: null as ApiProblem | null })),
        catchError((problem: ApiProblem) => of({ state: 'failed' as LoadState, value: null as Architecture | null, problem })),
        startWith({ state: 'loading' as LoadState, value: null as Architecture | null, problem: null as ApiProblem | null })
      ))
    ),
    { initialValue: { state: 'loading' as LoadState, value: null as Architecture | null, problem: null as ApiProblem | null } }
  );
  readonly architecture = computed(() => this.architectureRead().value);
  readonly architectureState = computed(() => this.architectureRead().state);
  readonly architectureProblem = computed(() => this.architectureRead().problem);

  // --- the professions -----------------------------------------------------------------------

  /** The faces of the portfolio, in the owner's order. Empty: one face, everything shown. */
  readonly professions = computed<readonly Profession[]>(() => this.portfolio()?.professions ?? []);

  /** `?as=` from the address, or null. Read from the router so a shared link opens on its face. */
  private readonly requested = computed(() => this.param(PROFESSION_PARAM));

  /**
   * A face's name where a whole title does not fit: its own short label when the owner gave one,
   * the title itself when it is short, else its first words up to one that says something - so
   * "AI filmmaker and storyboard artist" reads "AI filmmaker", never "AI".
   */
  faceLabel(face: Profession | null | undefined): string {
    if (!face) return '';
    const own = (face as Profession & { shortLabel?: string | null }).shortLabel?.trim();
    if (own) return own;
    const title = face.title.trim();
    if (title.length <= 18) return title;
    const clause = title.split(/\s*[,;:–—]\s*|\s+-\s+/)[0];
    if (clause.length <= 18) return clause;
    const words: string[] = [];
    for (const w of clause.split(/\s+/)) {
      words.push(w);
      if (words.join(' ').length >= 8) break;
    }
    return words.join(' ');
  }

  /**
   * The face this visitor sees: the one the address names, else the owner's default. `?as=all`
   * is no face at all - every practice - which is where "See everything" goes from a face with
   * nothing published.
   */
  readonly profession = computed<Profession | null>(() => {
    const all = this.professions();
    if (all.length === 0) return null;
    const asked = this.requested();
    if (asked === ALL_FACES) return null;
    return (asked ? all.find(p => p.slug === asked) : null) ?? all.find(p => p.isDefault) ?? all[0];
  });

  /**
   * A page whose data arrived already tailored - a share link - turns the face off: the API
   * narrowed the skills and the history to what the link is about, and narrowing again by the
   * default face would hide what the owner chose to send.
   */
  readonly unfaced = signal(false);

  /**
   * What About says for the face being shown: the face's own bio, in the language served (the API
   * resolves the translation), or null when the face has none of its own or no face is chosen -
   * a share link's page, `?as=all` - and the profile's bio stands.
   */
  readonly faceBio = computed<string | null>(() => (this.unfaced() ? null : this.profession()?.bio?.trim() || null));

  /** The bio this reader sees: the face's when it has one, else the profile's. */
  readonly bio = computed<string | null>(() => this.faceBio() ?? this.portfolio()?.bio ?? null);

  /** The disciplines the face shows, the leading one first. Null means no filter. */
  readonly disciplineIds = computed<readonly string[] | null>(() =>
    this.unfaced() ? null : this.profession()?.disciplineIds ?? null
  );

  /**
   * Whether something filed under these disciplines belongs to the current face. Anything filed
   * under none - a language, a testimonial - belongs to every face.
   */
  shows(ids: readonly string[] | null | undefined): boolean {
    const face = this.disciplineIds();
    if (!face || !ids || ids.length === 0) return true;
    return ids.some(id => face.includes(id));
  }

  /**
   * Whether a band of the page belongs to the face being read (the admin's "Home · Fullstack"): a
   * band names the faces it is on, none named is every face, and no face chosen - `?as=all`, a
   * share link's page - shows every band.
   */
  onFace(faces: readonly string[] | null | undefined): boolean {
    if (!faces?.length || this.unfaced()) return true;
    const face = this.profession();
    return !face || faces.includes(face.slug);
  }

  /**
   * Switch face: the address changes, so the choice is a link and the back button undoes it.
   * The router runs the navigation inside a View Transition (`withViewTransitions`), and the
   * elements that carry a `view-transition-name` - the faces, the headline, the cards - move
   * from where they were to where they are. Starting a second transition here, as the first
   * version did, only aborted the router's.
   */
  chooseProfession(slug: string): void {
    void this.router.navigate([], {
      queryParams: { [PROFESSION_PARAM]: slug },
      queryParamsHandling: 'merge'
    });
  }

  // --- the work, narrowed to the face ---------------------------------------------------------

  /** Undefined until the portfolio is known, so the work is fetched once, already narrowed. */
  private readonly faceReady = computed<{ ids: readonly string[] | null; lang: string | null } | undefined>(() =>
    this.portfolio() ? { ids: this.disciplineIds(), lang: this.language() } : undefined,
    { equal: (a, b) => a?.lang === b?.lang && (a?.ids ?? null)?.join() === (b?.ids ?? null)?.join() && !!a === !!b }
  );

  /**
   * The first nine published pieces of this face - what the work teaser shows, on the ring or in
   * the grid - with how many there are in all and whether the read is still on its way. Loading
   * until the portfolio is known; failed when the API could not answer, so a section can say so
   * rather than wait for ever.
   */
  /** The last read of the work, so a change of face can keep it on screen while the next arrives. */
  private lastWork: { state: LoadState; items: WorkItemSummary[]; total: number } | null = null;
  private readonly workRead = toSignal(
    combineLatest([toObservable(this.faceReady), toObservable(this.attempt)]).pipe(
      switchMap(([face]) =>
        face === undefined
          ? of({ state: 'loading' as LoadState, items: [] as WorkItemSummary[], total: 0 })
          : this.api.work(this.slug, { disciplineIds: face.ids }, 1, 9, face.lang).pipe(
              map(p => ({ state: 'ready' as LoadState, items: p.items, total: p.totalCount })),
              catchError(() => of({ state: 'failed' as LoadState, items: [] as WorkItemSummary[], total: 0 })),
              // Another face or language: the pieces on screen stay until the new ones are read,
              // so the ring holds its place instead of dropping to a skeleton and coming back.
              startWith(this.lastWork?.state === 'ready' ? this.lastWork : { state: 'loading' as LoadState, items: [] as WorkItemSummary[], total: 0 })
            )
      ),
      tap(read => (this.lastWork = read))
    ),
    { initialValue: { state: 'loading' as LoadState, items: [] as WorkItemSummary[], total: 0 } }
  );
  readonly work = computed(() => this.workRead().items);

  /**
   * The awards this face shows: one given for a piece shows where the piece does; the owner's own
   * (no piece) show on every face. Until the face's pieces are read, all of them.
   */
  readonly facedAwards = computed(() => {
    const all = this.awards();
    if (this.workState() !== 'ready' || !this.disciplineIds()) return all;
    const shown = new Set(this.work().map(w => w.id));
    return all.filter(a => !a.workItemId || shown.has(a.workItemId));
  });
  /** Every published piece of this face, not only the ones fetched. */
  readonly workTotal = computed(() => this.workRead().total);
  readonly workState = computed(() => this.workRead().state);

  /**
   * Every published piece's title and address, in the visitor's language, for a page that has to
   * name a piece it did not fetch - a reference "about" one, a citation the assistant gave. Read
   * once, and only when a page asks (`wantAllWork`), so a visit that never needs it never pays.
   */
  private readonly allWorkWanted = signal(false);
  private readonly allWork = toSignal(
    toObservable(computed(() => (this.allWorkWanted() ? this.language() ?? '' : null))).pipe(
      distinctUntilChanged(),
      switchMap(lang =>
        lang === null
          ? of([] as WorkItemSummary[])
          : this.api.work(this.slug, {}, 1, 100, lang || null).pipe(map(p => p.items), catchError(() => of([] as WorkItemSummary[])))
      )
    ),
    { initialValue: [] as WorkItemSummary[] }
  );

  /** Called by a page that will name pieces by id or address: reads every title once. */
  wantAllWork(): void {
    this.allWorkWanted.set(true);
  }

  /** A published piece by id, from what is loaded: the face's first page, else every title. */
  pieceById(id: string | null | undefined): WorkItemSummary | null {
    if (!id) return null;
    return this.work().find(w => w.id === id) ?? this.allWork().find(w => w.id === id) ?? null;
  }

  /** A published piece by the last segment of its address. */
  pieceBySlug(slug: string | null | undefined): WorkItemSummary | null {
    if (!slug) return null;
    return this.work().find(w => w.slug === slug) ?? this.allWork().find(w => w.slug === slug) ?? null;
  }

  /**
   * The audience emphasis (FRONTEND-DESIGN §7). Kept as state; the profession is the visible
   * switch. A link carries it - `?lens=Engineer` - and the browser remembers the last one a link
   * brought, as CLAUDE.md has it; a share link sets its own. Until this read the address, only a
   * share link ever changed it, so a block the owner showed to engineers alone reached nobody.
   */
  readonly lens = signal<AudienceLens>('Recruiter');

  /**
   * The remembered lens, for a visit whose address names none. Called after the first paint:
   * the server rendered the default, and reading storage before hydration would make the page
   * the browser builds disagree with the one it was sent.
   */
  restoreLens(): void {
    // The owner's name from the last good visit comes back at the same moment and for the same
    // reason: the server's HTML is the reference, and storage is read once it has been claimed.
    try {
      const name = this.document.defaultView?.localStorage.getItem(NAME_KEY);
      if (name) this.rememberedName.set(name);
    } catch { /* not kept */ }
    if (asLens(this.param(LENS_PARAM)) && !this.onCv()) return;
    try {
      const kept = asLens(this.document.defaultView?.localStorage.getItem(LENS_KEY));
      if (kept) this.lens.set(kept);
    } catch { /* storage refused: the default stands */ }
  }

  /**
   * The CV page's own `?lens=` chooses how that one sheet is ordered. It is not the visitor
   * telling the site who they are, so there it is neither adopted nor remembered.
   */
  private readonly onCv = computed(() => /^\/cv(\/|$)/.test(new URL(this.url(), 'http://folio.local').pathname));

  /**
   * What a link in the site's own chrome carries from the address: the face and the language, so
   * a reader on the game face stays on it from the header, the tab bar and the footer. Not the
   * lens: the browser remembers that, and carried in the address it took the CV's choice to every
   * page after it.
   */
  readonly carried = computed<Record<string, string | null>>(() => ({
    [PROFESSION_PARAM]: this.param(PROFESSION_PARAM),
    [LANGUAGE_PARAM]: this.param(LANGUAGE_PARAM)
  }));

  /** The face's six, the lead first: the leading discipline's work before the rest. */
  readonly workByLens = computed(() => {
    const face = this.disciplineIds();
    const ordered = leadFirst(this.work(), this.portfolio()?.showcase ?? [], this.lens());
    if (!face || face.length < 2) return ordered;
    // The first discipline of the face leads: a "game developer with a backend background"
    // opens on the game, not the backend.
    const lead = face[0];
    return [...ordered].sort((a, b) => Number(b.disciplineIds.includes(lead)) - Number(a.disciplineIds.includes(lead)));
  });

  // --- the rest ------------------------------------------------------------------------------

  /** Every section, in the owner's order. The host decides visibility; this decides order. */
  readonly sections = computed(() =>
    [...(this.portfolio()?.sections ?? [])].sort((a, b) => a.order - b.order)
  );

  /** Every resolved asset the portfolio mentions, by id. */
  readonly media = computed(() => index(this.portfolio()?.media ?? []));

  /** The owner's published pages that asked to be linked, in the owner's order. */
  readonly linkedPages = computed(() =>
    [...this.pages()].filter(p => p.showInFooter).sort((a, b) => a.order - b.order)
  );

  /** The pages the owner put in the header, in the owner's order, beside Work and About. */
  readonly headerPages = computed(() =>
    [...this.pages()].filter(p => p.showInHeader).sort((a, b) => a.order - b.order)
  );

  readonly testimonials = computed(() => this.feedback()?.items ?? []);

  /**
   * Name lookups. An id nothing names is shown as nothing rather than as a GUID: a chip reading
   * "3f9a…" is worse than no chip.
   */
  discipline(id: string): string | null {
    return this.vocabulary()?.disciplines.find(d => d.id === id)?.name ?? null;
  }

  technology(id: string): string | null {
    return this.vocabulary()?.technologies.find(t => t.id === id)?.name ?? null;
  }

  tool(id: string): string | null {
    return this.vocabulary()?.tools.find(t => t.id === id)?.name ?? null;
  }

  tag(id: string): string | null {
    return this.vocabulary()?.tags.find(t => t.id === id)?.name ?? null;
  }

  disciplineNames(ids: readonly string[] | null | undefined): string[] {
    return (ids ?? []).map(id => this.discipline(id)).filter((n): n is string => n !== null);
  }

  constructor() {
    // The chrome's words follow the language in the address, else the owner's (public/copy.ts).
    effect(() => { copyLanguage.current = this.words(); });
    effect(() => {
      const asked = asLens(this.param(LENS_PARAM));
      if (!asked || this.onCv()) return;
      this.lens.set(asked);
      try { this.document.defaultView?.localStorage?.setItem(LENS_KEY, asked); } catch { /* not kept, still used */ }
    });
    effect(() => {
      const name = this.portfolio()?.fullName;
      if (!name) return;
      try { this.document.defaultView?.localStorage?.setItem(NAME_KEY, name); } catch { /* not kept */ }
    });
    effect(() => {
      const t = this.theme();
      if (!t) return;
      this.themes.inline({
        light: t.light, dark: t.dark ?? null,
        typeScale: t.typeScale, spacing: t.spacing, radius: t.radius,
        motion: t.motion, heading: t.heading, body: t.body, primaryFill: t.primaryFill
      });
      // The palette the site opens in, until the reader picks one in the header.
      untracked(() => this.themeMode.followOwner(t.defaultScheme));
    });
  }
}

/** Where a read stands: still on its way, arrived, or refused. */
export type LoadState = 'loading' | 'ready' | 'failed';

/** A media list as a map, which is how every renderer wants it. */
export function index(media: readonly MediaRef[]): ReadonlyMap<string, MediaRef> {
  return new Map(media.map(m => [m.id, m]));
}
