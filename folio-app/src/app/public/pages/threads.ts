import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, input } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { WorkCard } from 'design';
import { catchError, map, of, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { ApiProblem, Thread, ThreadEvidence } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { facetKinds } from '../sections/labels';
import { PageState } from './page-state';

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
  imports: [RouterLink, WorkCard],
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
        @for (e of t.evidence; track e.workItemId + e.disciplineId) {
          <li class="evidence">
            <p class="evidence__lens">{{ site.discipline(e.disciplineId) ?? 'Evidence' }}</p>
            @if (e.work; as w) {
              @if (full()) {
                <folio-work-card
                  [title]="w.title"
                  [summary]="w.summary"
                  [kind]="kindOf(w.facets)"
                  [kinds]="facetKinds(w.facets)"
                  [facts]="w.facts ?? []"
                  [href]="link(e)"
                  [coverUrl]="w.coverImage?.url ?? null"
                  [coverAlt]="w.coverImage?.altText ?? ''"
                  [publishedAt]="w.publishedAt ?? null"
                  [language]="w.primaryLanguage" />
              } @else {
                <a class="evidence__piece" [href]="link(e)">{{ w.title }}</a>
              }
            } @else {
              <p class="evidence__gone">A piece that is not published yet.</p>
            }
            <p class="evidence__note">{{ e.note }}</p>
            @if (e.anchorBlockId && e.work && full()) {
              <a class="evidence__anchor" [href]="link(e)">The part that shows it</a>
            }
          </li>
        }
      </ol>
    </article>
  `,
  styles: `
    .thread { display: grid; gap: var(--folio-space-3); }
    .thread__title { font-size: var(--folio-step-2); }
    :host(.thread--full) .thread__title { font-size: var(--folio-step-4); }
    .thread__title a { text-decoration: none; }
    .thread__title a:hover { text-decoration: underline; }
    .thread__claim { margin: 0; font-size: var(--folio-step-1); color: var(--folio-text-muted); max-inline-size: 60ch; line-height: 1.45; }
    .thread__evidence { list-style: none; margin: var(--folio-space-3) 0 0; padding: 0; display: grid; gap: var(--folio-space-4); }
    :host(.thread--full) .thread__evidence { grid-template-columns: repeat(auto-fill, minmax(min(18rem, 100%), 1fr)); gap: var(--folio-space-5) var(--folio-space-4); }
    .evidence { display: grid; gap: var(--folio-space-2); align-content: start; }
    .evidence p { margin: 0; }
    .evidence__lens { font-size: var(--folio-step--1); color: var(--folio-accent); }
    .evidence__piece { font-weight: 500; min-block-size: 44px; display: inline-flex; align-items: center; }
    .evidence__note { color: var(--folio-text-muted); font-size: var(--folio-step--1); line-height: 1.5; }
    .evidence__gone { color: var(--folio-text-muted); font-size: var(--folio-step--1); }
    .evidence__anchor { font-size: var(--folio-step--1); min-block-size: 44px; display: inline-flex; align-items: center; }
  `,
  host: { '[class.thread--full]': 'full()' }
})
export class ThreadView {
  readonly site = inject(SiteStore);
  readonly thread = input.required<Thread>();
  readonly full = input(false);

  facetKinds = facetKinds;
  kindOf(facets: readonly string[]): string { return facets.join(', '); }

  /** The piece, and the block the note is about when there is one. */
  link(e: ThreadEvidence): string {
    const slug = e.work?.slug ?? '';
    return `/work/${slug}${e.anchorBlockId ? `#block-${e.anchorBlockId}` : ''}`;
  }
}

/** `/threads` - every throughline, in the owner's order. */
@Component({
  selector: 'folio-threads-page',
  imports: [ThreadView, PageState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="page__head">
      <h1 class="page__title">Throughlines</h1>
      <p class="page__lead">The same way of working, proved in more than one discipline.</p>
    </header>
    @if (threads(); as list) {
      @for (t of list; track t.id) {
        <folio-thread class="page__thread" [thread]="t" />
      } @empty {
        <p class="page__empty">No throughlines are written yet.</p>
      }
    } @else {
      <folio-page-state [problem]="problem()" loading="Loading the throughlines…" />
    }
  `,
  styles: `
    :host { display: block; max-inline-size: var(--folio-page); margin-inline: auto; padding-inline: var(--folio-space-4); padding-block-end: var(--folio-space-6); }
    .page__head { display: grid; gap: var(--folio-space-2); padding-block: var(--folio-space-5) var(--folio-space-4); }
    .page__title { font-size: var(--folio-step-4); }
    .page__lead { margin: 0; color: var(--folio-text-muted); max-inline-size: 60ch; }
    .page__thread { display: block; padding-block: var(--folio-space-5); border-block-start: 1px solid var(--folio-border); }
    .page__empty { color: var(--folio-text-muted); }
  `
})
export class ThreadsPage {
  private readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly seo = inject(SeoWriter);

  private readonly loaded = toSignal(
    toObservable(this.site.language).pipe(
      switchMap(lang =>
        this.api.threads(this.site.slug, lang).pipe(
          map(list => ({ threads: [...list].sort((a, b) => a.order - b.order) as Thread[] | null, problem: null as ApiProblem | null })),
          catchError((problem: ApiProblem) => of({ threads: null as Thread[] | null, problem }))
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
  imports: [ThreadView, PageState, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (thread(); as t) {
      <folio-thread [thread]="t" [full]="true" />
      <p class="page__back"><a routerLink="/threads" queryParamsHandling="preserve">Every throughline</a></p>
    } @else {
      <folio-page-state [problem]="problem()" loading="Loading the throughline…" />
    }
  `,
  styles: `
    :host { display: block; max-inline-size: var(--folio-page); margin-inline: auto; padding: var(--folio-space-5) var(--folio-space-4) var(--folio-space-6); }
    .page__back { margin-block-start: var(--folio-space-6); font-weight: 500; }
  `
})
export class ThreadPage {
  private readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoWriter);

  private readonly slug = toSignal(this.route.paramMap.pipe(map(p => p.get('slug') ?? '')), { initialValue: '' });

  private readonly loaded = toSignal(
    toObservable(computed(() => ({ slug: this.slug(), lang: this.site.language() }))).pipe(
      switchMap(({ slug, lang }) =>
        slug
          ? this.api.thread(this.site.slug, slug, lang).pipe(
              map(thread => ({ thread: thread as Thread | null, problem: null as ApiProblem | null })),
              catchError((problem: ApiProblem) => of({ thread: null as Thread | null, problem }))
            )
          : of({ thread: null as Thread | null, problem: null as ApiProblem | null })
      )
    ),
    { initialValue: { thread: null as Thread | null, problem: null as ApiProblem | null } }
  );
  readonly thread = computed(() => this.loaded().thread);
  readonly problem = computed(() => this.loaded().problem);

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
