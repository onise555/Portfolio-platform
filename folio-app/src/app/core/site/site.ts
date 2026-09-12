import { DOCUMENT } from '@angular/common';
import { Injectable, InjectionToken, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, map, of, shareReplay } from 'rxjs';
import { PortfolioApi } from '../api/portfolio-api';
import {
  ApiProblem, AudienceLens, Feedback, MediaRef, PageSummary, PortfolioAward, PublicPortfolio,
  Vocabulary, WorkItemSummary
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

/**
 * What every page needs and nothing should fetch twice.
 *
 * The portfolio (sections, profile, skills, history, contact, media), the vocabulary (the names
 * behind every id), the awards, the testimonials and the owner's pages. Each is one request,
 * shared, replayed to whoever asks next; the header, the footer and a page read the same
 * signal. Under SSR the requests run once on the server and the transfer cache hands the browser
 * the bodies, so hydration makes no request at all.
 *
 * The lens lives here too, because it is the one piece of state every page reads.
 */
@Injectable({ providedIn: 'root' })
export class SiteStore {
  private readonly api = inject(PortfolioApi);
  private readonly document = inject(DOCUMENT);
  readonly slug = inject(PORTFOLIO_SLUG);

  private readonly portfolio$ = this.api.portfolio(this.slug).pipe(shareReplay(1));
  private readonly vocabulary$ = this.api.vocabulary().pipe(shareReplay(1));

  /** `null` until it arrives; `problem` when the API said no, so a page can say why. */
  readonly portfolio = toSignal(this.portfolio$.pipe(catchError(() => of(null))), { initialValue: null });
  readonly problem = toSignal(
    this.portfolio$.pipe(
      map((): ApiProblem | null => null),
      catchError((p: ApiProblem) => of(p))
    ),
    { initialValue: null }
  );

  readonly vocabulary = toSignal(this.vocabulary$.pipe(catchError(() => of(null))), {
    initialValue: null as Vocabulary | null
  });

  readonly awards = toSignal(this.api.awards(this.slug).pipe(catchError(() => of([]))), {
    initialValue: [] as PortfolioAward[]
  });

  readonly feedback = toSignal(
    this.api.feedback(this.slug).pipe(catchError(() => of({ items: [] as Feedback[] }))),
    { initialValue: null }
  );

  readonly pages = toSignal(this.api.pages(this.slug).pipe(catchError(() => of([]))), {
    initialValue: [] as PageSummary[]
  });

  /** The first six published pieces - what the hero fans and the work teaser shows. */
  readonly work = toSignal(
    this.api.work(this.slug, {}, 1, 6).pipe(map(p => p.items), catchError(() => of([] as WorkItemSummary[]))),
    { initialValue: [] as WorkItemSummary[] }
  );

  /** The same six, the lead first for the current lens. */
  readonly workByLens = computed(() =>
    leadFirst(this.work(), this.portfolio()?.showcase ?? [], this.lens())
  );

  readonly lens = signal<AudienceLens>('Recruiter');
  readonly lenses: readonly AudienceLens[] = ['Recruiter', 'Engineer', 'Client'];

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

  /** Switching the lens is a View Transition when the browser has them; a plain swap otherwise. */
  setLens(lens: AudienceLens): void {
    if (lens === this.lens()) return;
    const doc = this.document as Document & { startViewTransition?: (cb: () => void) => unknown };
    if (typeof doc.startViewTransition === 'function') {
      doc.startViewTransition(() => this.lens.set(lens));
    } else {
      this.lens.set(lens);
    }
  }
}

/** A media list as a map, which is how every renderer wants it. */
export function index(media: readonly MediaRef[]): ReadonlyMap<string, MediaRef> {
  return new Map(media.map(m => [m.id, m]));
}
