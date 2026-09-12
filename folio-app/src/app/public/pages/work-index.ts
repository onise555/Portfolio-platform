import { ChangeDetectionStrategy, Component, computed, effect, inject } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { catchError, map, of, switchMap } from 'rxjs';
import { Icon, WorkCard } from 'design';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { WorkItemSummary } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { SeoWriter } from '../../core/site/seo';
import { FACET, FACET_ICON, facetKinds, label } from '../sections/labels';
import { PageState } from './page-state';

/**
 * The index - FRONTEND-DESIGN §2, §10. Every published piece, as cards, with chips to narrow
 * by facet and by discipline and a pager underneath. The chips are the vocabulary's names; the
 * query is the route's own, so a filtered index has an address that can be sent.
 */
@Component({
  selector: 'folio-work-index',
  imports: [WorkCard, RouterLink, PageState, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="index__head">
      <h1 class="index__title">Work</h1>
      @if (page(); as p) {
        <p class="index__count">{{ p.totalCount }} {{ p.totalCount === 1 ? 'piece' : 'pieces' }}</p>
      }
    </header>

    <!-- Two rows, because "Game" is both a kind of piece and a practice: a game's case study
         and the discipline it was filed under. Labelled so the two chips never read as one. -->
    <nav class="index__chips" aria-label="Narrow by">
      <p class="index__row">
        <span class="index__label">Kind</span>
        <a class="chip" [class.chip--on]="!facet()" routerLink="/work" [queryParams]="{ facet: null }" queryParamsHandling="merge">All</a>
        @for (f of facets; track f) {
          <a class="chip" [class.chip--on]="facet() === f" routerLink="/work" [queryParams]="{ facet: f }" queryParamsHandling="merge"><folio-icon [name]="facetIcon(f)" />{{ facetLabel(f) }}</a>
        }
      </p>
      @if (!site.profession() && site.vocabulary()?.disciplines?.length) {
        <p class="index__row">
          <span class="index__label">Practice</span>
          <a class="chip" [class.chip--on]="!discipline()" routerLink="/work" [queryParams]="{ facet: facet() || null }">All</a>
          @for (d of site.vocabulary()!.disciplines; track d.id) {
            <a class="chip" [class.chip--on]="discipline() === d.slug" routerLink="/work" [queryParams]="{ discipline: d.slug, facet: facet() || null }">{{ d.name }}</a>
          }
        </p>
      }
    </nav>

    @if (page(); as p) {
      <div class="index__grid">
        @for (item of p.items; track item.id) {
          <folio-work-card
            [title]="item.title"
            [summary]="item.summary"
            [kind]="meta(item)"
            [kinds]="facetKinds(item.facets)"
            [href]="'/work/' + item.slug"
            [coverUrl]="item.coverImage?.url ?? null"
            [coverAlt]="item.coverImage?.altText ?? ''"
            [publishedAt]="item.publishedAt ?? null"
            [language]="item.primaryLanguage"
            [style.view-transition-name]="'work-' + item.id" />
        } @empty {
          <p class="index__empty">Nothing published under that yet.</p>
        }
      </div>

      @if (p.totalPages > 1) {
        <nav class="index__pager" aria-label="Pages">
          @if (p.hasPrevious) {
            <a routerLink="/work" [queryParams]="{ page: p.pageNumber - 1 }" queryParamsHandling="merge">Newer</a>
          }
          <span>{{ p.pageNumber }} of {{ p.totalPages }}</span>
          @if (p.hasNext) {
            <a routerLink="/work" [queryParams]="{ page: p.pageNumber + 1 }" queryParamsHandling="merge">Older</a>
          }
        </nav>
      }
    } @else {
      <folio-page-state [problem]="site.problem()" loading="Loading the work…" />
    }
  `,
  styles: `
    :host { display: block; max-inline-size: var(--folio-page); margin-inline: auto; padding-inline: var(--folio-space-4); }
    .index__head { display: flex; align-items: baseline; gap: var(--folio-space-4); padding-block: var(--folio-space-6) var(--folio-space-4); }
    .index__title { font-size: var(--folio-step-4); }
    .index__count { color: var(--folio-text-muted); margin: 0; }
    .index__chips { display: grid; gap: var(--folio-space-2); margin-block-end: var(--folio-space-5); }
    .index__row { display: flex; flex-wrap: wrap; align-items: center; gap: var(--folio-space-2); margin: 0; max-inline-size: none; }
    .index__label { font-size: var(--folio-step--1); letter-spacing: 0.12em; text-transform: uppercase; color: var(--folio-text-muted); min-inline-size: 5.5rem; }
    .chip {
      display: inline-flex; align-items: center; gap: 0.4em;
      font-size: var(--folio-step--1);
      letter-spacing: 0.04em;
      padding: var(--folio-space-1) var(--folio-space-3);
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-2);
      color: var(--folio-text-muted);
      text-decoration: none;
    }
    .chip:hover { color: var(--folio-text); }
    .chip--on { color: var(--folio-bg); background: var(--folio-text); border-color: var(--folio-text); }
    .index__grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(min(20rem, 100%), 1fr)); gap: var(--folio-space-5) var(--folio-space-4); }
    .index__empty { color: var(--folio-text-muted); }
    .index__pager { display: flex; justify-content: center; gap: var(--folio-space-4); margin-block-start: var(--folio-space-6); color: var(--folio-text-muted); }
  `
})
export class WorkIndex {
  readonly site = inject(SiteStore);
  private readonly api = inject(PortfolioApi);
  private readonly route = inject(ActivatedRoute);
  private readonly seo = inject(SeoWriter);

  readonly facets = ['Code', 'Game', 'Film', 'Sequence', 'Gallery', 'Design', 'Provenance'];

  private readonly query = toSignal(this.route.queryParamMap.pipe(map(q => ({
    facet: q.get('facet'),
    discipline: q.get('discipline'),
    page: Math.max(1, Number(q.get('page') ?? '1') || 1)
  }))), { initialValue: { facet: null, discipline: null, page: 1 } });

  readonly facet = computed(() => this.query().facet);
  readonly discipline = computed(() => this.query().discipline);

  /** The discipline chip is by slug in the URL - readable - and by id on the wire. */
  private readonly disciplineId = computed(() => {
    const slug = this.discipline();
    return slug ? this.site.vocabulary()?.disciplines.find(d => d.slug === slug)?.id ?? null : null;
  });

  /**
   * Re-queried when the route's query changes and when the vocabulary arrives - a discipline
   * chip is a slug in the address and an id on the wire, and the id is not known until the
   * vocabulary is.
   */
  private readonly request = computed(() => ({ ...this.query(), disciplineId: this.disciplineId(), face: this.site.disciplineIds() }));

  readonly page = toSignal(
    toObservable(this.request).pipe(
      switchMap(r =>
        r.discipline && !r.disciplineId
          ? of(null) // the slug is known, the id is not yet: wait rather than show everything
          : this.api.work(this.site.slug, {
              facets: r.facet ? [r.facet] : null,
              // A chip narrows to one discipline; otherwise the face decides.
              disciplineIds: r.disciplineId ? [r.disciplineId] : r.face
            }, r.page, 12).pipe(catchError(() => of(null)))
      )
    ),
    { initialValue: null }
  );

  constructor() {
    effect(() => {
      const p = this.site.portfolio();
      if (p) this.seo.write(null, { title: `Work – ${p.fullName}`, description: p.headline }, this.site.media());
    });
  }

  facetLabel(f: string): string {
    return label(FACET, f);
  }

  facetIcon(f: string) {
    return FACET_ICON[f] ?? 'link';
  }

  facetKinds = facetKinds;

  /** §7, the row metadata: "Year · kind" for a recruiter, "Stack · year" for an engineer. */
  meta(item: WorkItemSummary): string {
    const kinds = item.facets.map(f => label(FACET, f)).join(' · ');
    const disciplines = this.site.disciplineNames(item.disciplineIds).join(' · ');
    return this.site.lens() === 'Engineer' && disciplines ? `${disciplines} · ${kinds}` : kinds;
  }
}
