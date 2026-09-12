import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { toObservable } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { catchError, of, switchMap } from 'rxjs';
import { WorkCard } from 'design';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { AudienceLens, PortfolioSection, WorkItemSummary } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { FACET, WORK_HEADINGS, facetKinds, label } from './labels';

/**
 * `SectionKind.Work` - the teaser on Home. FRONTEND-DESIGN §8.
 *
 * Three cards: a lead and two, chosen by the owner's showcase first and the lens second, and
 * a link to the index. The section's `filter` is the query it runs - an owner can make this
 * section "Game work only" from the admin and nothing here changes. The full index with its
 * chips and paging is the Work page, not this component.
 */
@Component({
  selector: 'folio-work-section',
  imports: [WorkCard, RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'section--teaser' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">
      {{ heading() }}
    </h2>

    <div class="section__body">
      @if (page(); as p) {
        <div class="work__grid">
          @for (item of ordered(); track item.id; let first = $first) {
            <folio-work-card
              [title]="item.title"
              [summary]="item.summary"
              [kind]="kinds(item)"
              [kinds]="facetKinds(item.facets)"
              [href]="'/work/' + item.slug"
              [coverUrl]="item.coverImage?.url ?? null"
              [coverAlt]="item.coverImage?.altText ?? ''"
              [publishedAt]="item.publishedAt ?? null"
              [language]="item.primaryLanguage"
              [lead]="first"
              [style.view-transition-name]="'work-' + item.id" />
          } @empty {
            <p class="section__empty">Nothing published yet.</p>
          }
        </div>
        @if (p.totalCount > ordered().length) {
          <a class="section__more" routerLink="/work">All work ({{ p.totalCount }}) <folio-icon name="arrow" /></a>
        } @else if (ordered().length > 0) {
          <a class="section__more" routerLink="/work">All work <folio-icon name="arrow" /></a>
        }
      } @else {
        <p class="section__empty" aria-busy="true">Loading work…</p>
      }
    </div>
  `,
  styles: `
    /* The lead takes two of three tracks and both rows; the other two stack beside it. One big
       picture and two small - the asymmetry FRONTEND-DESIGN §10 asks for, never a row of equal
       cards. With two pieces the lead is two-thirds and the other one-third. */
    .work__grid {
      display: grid;
      grid-template-columns: minmax(0, 1fr);
      gap: var(--folio-space-5) var(--folio-space-4);
    }
    @media (min-width: 768px) {
      .work__grid { grid-template-columns: repeat(3, minmax(0, 1fr)); grid-auto-rows: auto; align-items: start; }
      .work__grid > .lead { grid-row: span 2; }
    }
  `
})
export class WorkSection {
  private readonly api = inject(PortfolioApi);
  private readonly site = inject(SiteStore);

  readonly section = input.required<PortfolioSection>();
  /** How many to show. Three is the teaser; the index is its own page. */
  readonly limit = input(3);

  readonly heading = computed(() => this.section().title ?? WORK_HEADINGS[this.site.lens()]);

  /** The section's own query. Six fetched so the lens has something to reorder. */
  readonly page = toSignal(
    toObservable(this.section).pipe(
      switchMap(s =>
        this.api.work(this.site.slug, {
          facets: s.filter?.facets,
          disciplineIds: s.filter?.disciplineIds,
          tagIds: s.filter?.tagIds
        }, 1, 6).pipe(catchError(() => of(null)))
      )
    ),
    { initialValue: null }
  );

  /**
   * §7, the work order. Showcase first - that is what the owner picked it for. Then by lens:
   * a recruiter sees the most recent with a cover; an engineer the Code facets first; a client
   * the film and the playable first. Keyed by id so a card that moves is seen moving.
   */
  readonly ordered = computed(() => {
    const items = this.page()?.items ?? [];
    const showcase = this.site.portfolio()?.showcase ?? [];
    const lens = this.site.lens();
    return [...items]
      .sort((a, b) => rank(b, showcase, lens) - rank(a, showcase, lens))
      .slice(0, this.limit());
  });

  kinds(item: WorkItemSummary): string {
    return item.facets.map(f => label(FACET, f)).join(' · ');
  }

  facetKinds = facetKinds;
}

function rank(item: WorkItemSummary, showcase: readonly string[], lens: AudienceLens): number {
  let score = 0;
  const pinned = showcase.indexOf(item.id);
  if (pinned >= 0) score += 100 - pinned;
  if (item.coverImage) score += 5;
  switch (lens) {
    case 'Engineer':
      if (item.facets.includes('Code')) score += 20;
      break;
    case 'Client':
      if (item.facets.includes('Film') || item.facets.includes('Game')) score += 20;
      break;
    default:
      score += item.publishedAt ? Date.parse(item.publishedAt) / 1e13 : 0;
  }
  return score;
}
