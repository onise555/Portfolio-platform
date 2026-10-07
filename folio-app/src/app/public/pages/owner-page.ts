import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { ApiProblem, MediaRef, OwnerPage } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { BlockHost } from '../work/blocks';
import { NotFound } from './not-found';
import { PageState } from './page-state';

/** A line under the title that says what kind of page this is, where the kind has one to say. */
const LEADS: Record<string, string> = {
  Now: 'What I am working on now.',
  Uses: 'The tools I use, and why.'
};

/**
 * An owner page - `/{pageSlug}`: a privacy notice, an imprint, a "uses" or a "now" page, or
 * anything the owner wrote. The title and the blocks, drawn by the same block host the case
 * study uses, so a page can carry metrics, a decision or code as well as prose. The kind picks
 * the page's register: the legal pages sit in a narrower, plainer column; "now" and "uses" say
 * what they are under the title.
 *
 * This route is the last fixed one before the 404, so an address that is not a page is handed
 * to the 404 here, which asks the owner's redirects before it admits the miss - an old address
 * still finds where it went.
 */
@Component({
  selector: 'folio-page',
  imports: [BlockHost, NotFound, PageState],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (page(); as p) {
      <article class="page" [class]="'page page--' + p.kind" [attr.lang]="p.language">
        <header class="page__head">
          <h1 class="page__title">{{ p.title }}</h1>
          @if (lead(p.kind); as l) { <p class="page__lead">{{ l }}</p> }
        </header>
        <folio-block-host [blocks]="p.blocks" [media]="media()" empty="This page is empty." />
      </article>
    } @else if (missing()) {
      <folio-not-found />
    } @else {
      <folio-page-state [problem]="problem()" [retry]="again" loading="Loading the page" shape="text" />
    }
  `,
  styles: `
    :host { display: block; max-inline-size: calc(var(--folio-page) + 2 * var(--folio-gutter)); margin-inline: auto; padding: var(--folio-space-5) var(--folio-gutter) var(--folio-section); }
    .page__head { display: grid; gap: var(--folio-space-3); padding-block-end: var(--folio-space-5); margin-block-end: var(--folio-space-5); border-block-end: 1px solid var(--folio-border); max-inline-size: 46rem; }
    .page__title { margin: 0; font-size: var(--folio-step-4); line-height: 1.1; letter-spacing: -0.02em; color: var(--folio-text-title); text-wrap: balance; }
    .page__lead { margin: 0; color: var(--folio-text-muted); font-size: var(--folio-step-1); line-height: 1.45; }
    /* The legal pages: a narrower column and a smaller title, because they are read, not shown. */
    .page--Privacy, .page--Imprint { max-inline-size: var(--folio-page-narrow); }
    .page--Privacy .page__title, .page--Imprint .page__title { font-size: var(--folio-step-3); }
  `
})
export class OwnerPageView {
  private readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoWriter);

  private readonly slug = toSignal(this.route.paramMap.pipe(map(p => p.get('pageSlug') ?? '')), { initialValue: '' });

  private readonly attempt = signal(0);
  readonly again = () => this.attempt.update(n => n + 1);

  private readonly loaded = toSignal(
    combineLatest([toObservable(computed(() => ({ slug: this.slug(), lang: this.site.language() }))), toObservable(this.attempt)]).pipe(
      switchMap(([{ slug, lang }]) =>
        slug
          ? this.api.page(this.site.slug, slug, lang).pipe(
              map(page => ({ page: page as OwnerPage | null, problem: null as ApiProblem | null })),
              catchError((problem: ApiProblem) => of({ page: null as OwnerPage | null, problem })),
              startWith({ page: null as OwnerPage | null, problem: null as ApiProblem | null })
            )
          : of({ page: null as OwnerPage | null, problem: null as ApiProblem | null })
      )
    ),
    { initialValue: { page: null as OwnerPage | null, problem: null as ApiProblem | null } }
  );

  readonly page = computed(() => this.loaded().page);
  readonly problem = computed(() => this.loaded().problem);
  /** No page answers to this address: the 404 takes it, redirects first. */
  readonly missing = computed(() => this.problem()?.code === 'page.not_found' || this.problem()?.code === 'portfolio.not_found');
  readonly media = computed<ReadonlyMap<string, MediaRef>>(() => new Map((this.page()?.media ?? []).map(m => [m.id, m])));

  constructor() {
    effect(() => {
      const page = this.page();
      const p = this.site.portfolio();
      if (!page || !p) return;
      this.seo.write(page.seo, { title: `${page.title} – ${p.fullName}`, description: p.headline }, this.media());
      const own = p.defaultLocale.toLowerCase();
      this.site.pageLanguages.set({
        languages: [...new Set([own, ...(page.translations ?? []).map(l => l.toLowerCase())])],
        served: (page.language ?? own).toLowerCase()
      });
    });
    inject(DestroyRef).onDestroy(() => this.site.pageLanguages.set(null));
  }

  lead(kind: string): string | null {
    return LEADS[kind] ?? null;
  }
}
