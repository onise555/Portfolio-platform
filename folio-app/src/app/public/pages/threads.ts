import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, PLATFORM_ID, computed, effect, inject, input, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Icon, WorkCard } from 'design';
import { catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { ApiProblem, Thread, ThreadEvidence, WorkItemSummary } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { cardCover } from '../media/cover';
import { FACET, facetKinds, label } from '../sections/labels';
import { NotFound } from './not-found';
import { PageState } from './page-state';
import { TPipe } from '../copy-pipe';

/** The evidence a reader can open: the pieces that are published. */
function published(t: Thread): ThreadEvidence[] {
  return t.evidence.filter(e => !!e.work);
}

/** A throughline proves its claim with two published pieces or more; with fewer it is not shown. */
function followable(t: Thread): boolean {
  return new Set(published(t).map(e => e.workItemId)).size >= 2;
}

/**
 * A throughline - ARCHITECTURE 19 T10. One claim about how the owner works, proved by pieces
 * from more than one discipline: "the same pipeline, built for assets and for a film". The
 * claim, then each piece of evidence as the card it is, the discipline it was cited under, the
 * owner's note on why it proves the claim, and - when the note is about one block - a link
 * straight to that block in the case study.
 *
 * `full` is the throughline's own page; without it, the claim and the evidence as a list, for
 * the index of every throughline.
 */
@Component({
  selector: 'folio-thread',
  imports: [RouterLink, WorkCard, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let t = thread();
    <article class="thread" [attr.lang]="t.language">
      @if (full()) {
        <h1 class="thread__title">{{ t.title }}</h1>
      } @else {
        <h2 class="thread__title"><a [routerLink]="['/threads', t.slug]" queryParamsHandling="preserve">{{ t.title }}</a></h2>
      }
      <p class="thread__claim">{{ t.claim }}</p>

      <ol class="thread__evidence">
        @for (e of evidence(); track e.workItemId + e.disciplineId) {
          @let w = e.work!;
          <li class="evidence">
            <p class="evidence__lens">{{ site.discipline(e.disciplineId) ?? 'Evidence' }}</p>
            @if (full()) {
              @let c = cover(w);
              <folio-work-card
                [title]="w.title"
                [summary]="w.summary"
                [kind]="kindOf(w.facets)"
                [kinds]="facetKinds(w.facets)"
                [facts]="w.facts ?? []"
                [href]="link(e)"
                [coverUrl]="c?.url ?? null"
                [coverAlt]="c?.alt ?? ''"
                [coverWidth]="c?.width ?? null"
                [coverHeight]="c?.height ?? null"
                [coverSources]="c?.sources ?? []"
                [coverColor]="c?.color ?? null"
                [coverBlur]="c?.blur ?? null"
                [publishedAt]="w.publishedAt ?? null"
                [language]="w.primaryLanguage" />
            } @else {
              <a class="evidence__piece" [routerLink]="path(e)" [fragment]="fragment(e)" queryParamsHandling="preserve">{{ w.title }}</a>
            }
            <p class="evidence__note">{{ e.note }}</p>
            @if (e.anchorBlockId && full()) {
              <a class="folio-link evidence__anchor" [routerLink]="path(e)" [fragment]="fragment(e)" queryParamsHandling="preserve">{{ 'The part that shows it' | t }} <folio-icon name="arrow" /></a>
            }
          </li>
        }
      </ol>
    </article>
  `,
  styles: `
    .thread { display: grid; gap: var(--folio-space-3); }
    .thread__title { margin: 0; font-size: var(--folio-step-2); line-height: 1.2; letter-spacing: -0.01em; color: var(--folio-text-title); text-wrap: balance; }
    :host(.thread--full) .thread__title { font-size: var(--folio-step-4); line-height: 1.1; letter-spacing: -0.02em; }
    .thread__title a { color: inherit; text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    .thread__title a:hover { color: var(--folio-accent); }
    .thread__claim { margin: 0; font-size: var(--folio-step-1); color: var(--folio-text-muted); max-inline-size: 60ch; line-height: 1.45; text-wrap: pretty; }
    /* The index: the evidence as rows on one ruled list; the throughline's page: as cards. */
    .thread__evidence { list-style: none; margin: var(--folio-space-3) 0 0; padding: 0; display: grid; border-block-start: 1px solid var(--folio-border); }
    :host(.thread--full) .thread__evidence { border: 0; grid-template-columns: repeat(auto-fill, minmax(min(18rem, 100%), 1fr)); gap: var(--folio-space-5) var(--folio-space-4); }
    .evidence { display: grid; grid-template-columns: minmax(8rem, 3fr) minmax(0, 9fr); gap: var(--folio-space-1) var(--folio-space-3); align-items: baseline; padding-block: var(--folio-space-3); border-block-end: 1px solid var(--folio-border); }
    :host(.thread--full) .evidence { grid-template-columns: minmax(0, 1fr); gap: var(--folio-space-2); align-content: start; padding: 0; border: 0; }
    @media (max-width: 599px) { .evidence { grid-template-columns: minmax(0, 1fr); } }
    .evidence p { margin: 0; }
    .evidence__lens { font-size: var(--folio-step--1); color: var(--folio-text-faint); }
    .evidence__piece { grid-column: 2; font-weight: 600; color: var(--folio-text-title); text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    .evidence__piece:hover { color: var(--folio-accent); }
    .evidence__note { grid-column: 2; color: var(--folio-text-muted); font-size: var(--folio-step--1); line-height: 1.5; }
    :host(.thread--full) .evidence__note, :host(.thread--full) .evidence__piece { grid-column: auto; }
    @media (max-width: 599px) { .evidence__piece, .evidence__note { grid-column: auto; } }
    .evidence__gone { color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .evidence__anchor { min-block-size: 44px; font-size: var(--folio-step--1); }
  `,
  host: { '[class.thread--full]': 'full()' }
})
export class ThreadView {
  readonly site = inject(SiteStore);
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  readonly thread = input.required<Thread>();
  readonly full = input(false);

  /** Only the evidence a reader can open: a piece not published yet is not evidence to them. */
  readonly evidence = computed(() => published(this.thread()));

  facetKinds = facetKinds;
  kindOf(facets: readonly string[]): string { return facets.map(f => label(FACET, f)).join(', '); }

  cover(w: WorkItemSummary) {
    return cardCover(w.coverImage, this.inBrowser);
  }

  /** The piece's address, for a router link. */
  path(e: ThreadEvidence): string {
    return `/work/${e.work?.slug ?? ''}`;
  }

  /** The block the note is about, when there is one. */
  fragment(e: ThreadEvidence): string | undefined {
    return e.anchorBlockId ? `block-${e.anchorBlockId}` : undefined;
  }

  /** The piece, and the block the note is about when there is one. */
  link(e: ThreadEvidence): string {
    const slug = e.work?.slug ?? '';
    return `/work/${slug}${e.anchorBlockId ? `#block-${e.anchorBlockId}` : ''}`;
  }
}

/** `/threads` - every throughline, in the owner's order. */
@Component({
  selector: 'folio-threads-page',
  imports: [ThreadView, PageState, RouterLink, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="page__head">
      <h1 class="page__title">Throughlines</h1>
      <p class="page__lead">{{ 'The same way of working, proved in more than one discipline.' | t }}</p>
    </header>
    @if (threads(); as list) {
      @for (t of list; track t.id) {
        <folio-thread class="page__thread" [thread]="t" />
      } @empty {
        <div class="page__empty"><p>{{ 'No throughlines are written yet.' | t }}</p><a class="folio-link" routerLink="/work" [queryParams]="site.carried()">{{ 'See the work' | t }} <folio-icon name="arrow" /></a></div>
      }
    } @else {
      <folio-page-state [problem]="problem()" [retry]="again" loading="Loading the throughlines" shape="list" />
    }
  `,
  styles: `
    :host { display: block; max-inline-size: calc(var(--folio-page) + 2 * var(--folio-gutter)); margin-inline: auto; padding-inline: var(--folio-gutter); padding-block-end: var(--folio-section); }
    .page__head { display: grid; gap: var(--folio-space-3); padding-block: var(--folio-space-5); max-inline-size: 46rem; }
    .page__title { margin: 0; font-size: var(--folio-step-4); line-height: 1.1; letter-spacing: -0.02em; color: var(--folio-text-title); }
    .page__lead { margin: 0; font-size: var(--folio-step-1); line-height: 1.45; color: var(--folio-text-muted); max-inline-size: 60ch; }
    .page__thread { display: block; padding-block: calc(var(--folio-section) / 2); border-block-start: 1px solid var(--folio-border); }
    .page__empty { display: grid; gap: var(--folio-space-2); justify-items: start; color: var(--folio-text-muted); }
    .page__empty p { margin: 0; }
    .page__empty a { min-block-size: 44px; }
  `
})
export class ThreadsPage {
  readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly seo = inject(SeoWriter);

  private readonly attempt = signal(0);
  readonly again = () => this.attempt.update(n => n + 1);

  /** In the owner's order, and only the ones a reader can follow: two published pieces or more. */
  private readonly loaded = toSignal(
    combineLatest([toObservable(this.site.language), toObservable(this.attempt)]).pipe(
      switchMap(([lang]) =>
        this.api.threads(this.site.slug, lang).pipe(
          map(list => ({
            threads: [...list].filter(followable).sort((a, b) => a.order - b.order) as Thread[] | null,
            problem: null as ApiProblem | null
          })),
          catchError((problem: ApiProblem) => of({ threads: null as Thread[] | null, problem })),
          startWith({ threads: null as Thread[] | null, problem: null as ApiProblem | null })
        )
      )
    ),
    { initialValue: { threads: null as Thread[] | null, problem: null as ApiProblem | null } }
  );
  readonly threads = computed(() => this.loaded().threads);
  readonly problem = computed(() => this.loaded().problem);

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (p) this.seo.write(null, { title: `Throughlines – ${p.fullName}`, description: p.headline }, this.site.media());
    });
  }
}

/** `/threads/{slug}` - one throughline, its evidence as cards. */
@Component({
  selector: 'folio-thread-page',
  imports: [ThreadView, PageState, NotFound, RouterLink, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (thread(); as t) {
      <folio-thread [thread]="t" [full]="true" />
      <p class="page__back"><a class="folio-link" routerLink="/threads" [queryParams]="site.carried()">{{ 'Every throughline' | t }} <folio-icon name="arrow" /></a></p>
    } @else if (missing()) {
      <folio-not-found />
    } @else {
      <folio-page-state [problem]="problem()" [retry]="again" loading="Loading the throughline" shape="grid" />
    }
  `,
  styles: `
    :host { display: block; max-inline-size: calc(var(--folio-page) + 2 * var(--folio-gutter)); margin-inline: auto; padding: var(--folio-space-5) var(--folio-gutter) var(--folio-section); }
    .page__back { margin: var(--folio-section) 0 0; padding-block-start: var(--folio-space-4); border-block-start: 1px solid var(--folio-border); }
    .page__back a { min-block-size: 44px; }
  `
})
export class ThreadPage {
  readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoWriter);

  private readonly slug = toSignal(this.route.paramMap.pipe(map(p => p.get('slug') ?? '')), { initialValue: '' });

  private readonly attempt = signal(0);
  readonly again = () => this.attempt.update(n => n + 1);

  private readonly loaded = toSignal(
    combineLatest([toObservable(computed(() => ({ slug: this.slug(), lang: this.site.language() }))), toObservable(this.attempt)]).pipe(
      switchMap(([{ slug, lang }]) =>
        slug
          ? this.api.thread(this.site.slug, slug, lang).pipe(
              map(thread => ({ thread: thread as Thread | null, problem: null as ApiProblem | null })),
              catchError((problem: ApiProblem) => of({ thread: null as Thread | null, problem })),
              startWith({ thread: null as Thread | null, problem: null as ApiProblem | null })
            )
          : of({ thread: null as Thread | null, problem: null as ApiProblem | null })
      )
    ),
    { initialValue: { thread: null as Thread | null, problem: null as ApiProblem | null } }
  );
  /** A throughline with fewer than two published pieces proves nothing yet, and is not shown. */
  readonly thread = computed(() => {
    const t = this.loaded().thread;
    return t && followable(t) ? t : null;
  });
  readonly problem = computed(() => this.loaded().problem);

  /**
   * No throughline answers to this address - or one does but has too little published to follow:
   * the 404 page takes it, asking the owner's redirects first, with a 404 status on the server.
   */
  readonly missing = computed(() => {
    const p = this.problem();
    const t = this.loaded().thread;
    return (!!p && (p.status === 404 || p.code === 'thread.not_found')) || (!!t && !followable(t));
  });

  constructor() {
    effect(() => {
      const t = this.thread();
      const p = this.site.portfolio();
      if (!t || !p) return;
      this.seo.write(null, { title: `${t.title} – ${p.fullName}`, description: t.claim }, this.site.media());
      const own = p.defaultLocale.toLowerCase();
      this.site.pageLanguages.set({
        languages: [...new Set([own, ...(t.translations ?? []).map(l => l.toLowerCase())])],
        served: (t.language ?? own).toLowerCase()
      });
    });
    inject(DestroyRef).onDestroy(() => this.site.pageLanguages.set(null));
  }
}
