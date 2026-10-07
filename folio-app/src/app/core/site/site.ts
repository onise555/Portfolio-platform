import { DOCUMENT } from '@angular/common';
import { Injectable, InjectionToken, computed, effect, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router } from '@angular/router';
import { ThemeApplier } from 'design';
import { catchError, distinctUntilChanged, filter, map, of, shareReplay, startWith, switchMap } from 'rxjs';
import { PortfolioApi } from '../api/portfolio-api';
import {
  ApiProblem, Architecture, AudienceLens, Feedback, MediaRef, Page, PageSummary, PortfolioAward, Profession,
  PublicPortfolio, PublicSite, Vocabulary, WorkItemSummary
} from '../api/models';
import { leadFirst } from './lens';

/**
 * Which portfolio this deployment shows. One owner, one site: the slug is configuration, not a
 * route segment, so `/work/signal-loss` reads the way a link is written.
 */
export const PORTFOLIO_SLUG = new InjectionToken<string>('PORTFOLIO_SLUG', {
  providedIn: 'root',
  factory: () => 'onise'
});

/** The query parameter that names a face: `/?as=game`. */
export const PROFESSION_PARAM = 'as';

/** The query parameter that names a language: `/work/signal-loss?lang=ka`. Absent is the owner's own. */
export const LANGUAGE_PARAM = 'lang';

/** The query parameter that names the reader's lens: `/work?lens=Engineer`. */
export const LENS_PARAM = 'lens';

/** Where a lens a link brought is remembered, so the next visit reads the same way. */
const LENS_KEY = 'folio.lens';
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
  readonly slug = inject(PORTFOLIO_SLUG);

  /** The address, after redirects - the one source the face and the language are read from. */
  private readonly url = toSignal(
    this.router.events.pipe(
      filter((e): e is NavigationEnd => e instanceof NavigationEnd),
      map(e => e.urlAfterRedirects),
      startWith(this.router.url)
    ),
    { initialValue: this.router.url }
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

  private readonly loaded$ = this.language$.pipe(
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

  readonly feedback = toSignal(
    toObservable(this.feedbackPage).pipe(
      switchMap(page => this.api.feedback(this.slug, page).pipe(catchError(() => of(null as Page<Feedback> | null))))
    ),
    { initialValue: null as Page<Feedback> | null }
  );

  readonly pages = toSignal(
    this.language$.pipe(switchMap(lang => this.api.pages(this.slug, lang).pipe(catchError(() => of([] as PageSummary[]))))),
    { initialValue: [] as PageSummary[] }
  );

  /**
   * The owner's site settings as a visitor's page honours them. Null until it arrives, and null
   * when it cannot: every reader of it falls back to what the page would do without it.
   */
  readonly settings = toSignal(this.api.site(this.slug).pipe(catchError(() => of(null))), {
    initialValue: null as PublicSite | null
  });

  /** The platform describing itself - the hero's line of proof and Home's last section. */
  readonly architecture = toSignal(this.api.architecture().pipe(catchError(() => of(null))), {
    initialValue: null as Architecture | null
  });

  // --- the professions -----------------------------------------------------------------------

  /** The faces of the portfolio, in the owner's order. Empty: one face, everything shown. */
  readonly professions = computed<readonly Profession[]>(() => this.portfolio()?.professions ?? []);

  /** `?as=` from the address, or null. Read from the router so a shared link opens on its face. */
  private readonly requested = computed(() => this.param(PROFESSION_PARAM));

  /** The face this visitor sees: the one the address names, else the owner's default. */
  readonly profession = computed<Profession | null>(() => {
    const all = this.professions();
    if (all.length === 0) return null;
    const asked = this.requested();
    return (asked ? all.find(p => p.slug === asked) : null) ?? all.find(p => p.isDefault) ?? all[0];
  });

  /**
   * A page whose data arrived already tailored - a share link - turns the face off: the API
   * narrowed the skills and the history to what the link is about, and narrowing again by the
   * default face would hide what the owner chose to send.
   */
  readonly unfaced = signal(false);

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

  /** The first six published pieces of this face - what the hero fans and the work teaser shows. */
  readonly work = toSignal(
    toObservable(this.faceReady).pipe(
      switchMap(face =>
        face === undefined
          ? of([] as WorkItemSummary[])
          : this.api.work(this.slug, { disciplineIds: face.ids }, 1, 6, face.lang).pipe(
              map(p => p.items),
              catchError(() => of([] as WorkItemSummary[]))
            )
      )
    ),
    { initialValue: [] as WorkItemSummary[] }
  );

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
    if (asLens(this.param(LENS_PARAM))) return;
    try {
      const kept = asLens(this.document.defaultView?.localStorage.getItem(LENS_KEY));
      if (kept) this.lens.set(kept);
    } catch { /* storage refused: the default stands */ }
  }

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
    effect(() => {
      const asked = asLens(this.param(LENS_PARAM));
      if (!asked) return;
      this.lens.set(asked);
      try { this.document.defaultView?.localStorage?.setItem(LENS_KEY, asked); } catch { /* not kept, still used */ }
    });
    effect(() => {
      const t = this.theme();
      if (!t) return;
      this.themes.inline({
        light: t.light, dark: t.dark ?? null,
        typeScale: t.typeScale, spacing: t.spacing, radius: t.radius,
        motion: t.motion, heading: t.heading, body: t.body
      });
    });
  }
}

/** A media list as a map, which is how every renderer wants it. */
export function index(media: readonly MediaRef[]): ReadonlyMap<string, MediaRef> {
  return new Map(media.map(m => [m.id, m]));
}
