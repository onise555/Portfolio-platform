import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { toObservable } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Orbit, OrbitItem, WorkCard, Icon } from 'design';
import { catchError, of, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { averageColor } from '../../core/media/blurhash';
import { PortfolioSection, WorkItemSummary } from '../../core/api/models';
import { leadFirst } from '../../core/site/lens';
import { SiteStore } from '../../core/site/site';
import { FACET, WORK_HEADINGS, facetKinds, label, SECTION_ICONS } from './labels';

/**
 * `SectionKind.Work` - the teaser on Home. FRONTEND-DESIGN §8.
 *
 * With five pieces or more the face's work stands on the Orbit primitive: up to nine on a
 * ring, the lead in front, turned by the reader. With fewer, a wheel would show the same
 * covers twice round, so the lead-and-two grid draws them instead - and an owner who sets the
 * section's layout to `Grid` gets the grid regardless. The section's `filter` is the query it
 * runs - an owner can make this section "Game work only" from the admin and nothing here
 * changes. The full index with its chips and paging is the Work page, not this component.
 *
 * The card reads `title`, `summary`, `slug`, `facets`, `coverImage` (its `url`, `altText`,
 * `placeholder`), `publishedAt` and `primaryLanguage` - every field the coverage map hands it.
 */
@Component({
  selector: 'folio-work-section',
  imports: [WorkCard, Orbit, RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", class: 'section--teaser', '[class.section--wide]': 'wheel()' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">
      <folio-icon class="section__icon" [name]="icon" />{{ heading() }}
    </h2>

    <div class="section__body">
      @if (page() || site.work().length > 0) {
        @if (wheel()) {
          <folio-orbit [items]="orbit()" [label]="heading()" />
        } @else {
          <div class="work__grid">
            @for (item of ordered(); track item.id; let first = $first) {
              <folio-work-card
                [title]="item.title"
                [summary]="item.summary"
                [kind]="kinds(item)"
                [kinds]="facetKinds(item.facets)"
                [facts]="item.facts ?? []"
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
        }

        @if (total() > ordered().length) {
          <a class="section__more" routerLink="/work" queryParamsHandling="preserve">All work ({{ total() }})</a>
        } @else if (ordered().length > 0) {
          <a class="section__more" routerLink="/work" queryParamsHandling="preserve">All work</a>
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
  readonly site = inject(SiteStore);
  readonly icon = SECTION_ICONS.Work;

  readonly section = input.required<PortfolioSection>();
  /** How many to show: nine on the ring, three in the grid. The index is its own page. */
  readonly limit = input<number | null>(null);

  readonly heading = computed(() => this.section().title ?? WORK_HEADINGS[this.site.lens()]);

  /** The owner asked for the grid; anything else - and the default - is the ring. */
  readonly grid = computed(() => this.section().layout?.primitive === 'Grid');

  /** The ring, when there is enough to turn: five pieces, and the owner has not asked for the grid. */
  readonly wheel = computed(() => !this.grid() && this.available().length >= 3);

  /**
   * The section's own query when the owner narrowed it (`filter`); the store's first page
   * otherwise, which the hero already loaded - one request, not two for the same six.
   */
  readonly page = toSignal(
    toObservable(this.section).pipe(
      switchMap(s => {
        const f = s.filter;
        const narrowed = !!(f?.facets?.length || f?.disciplineIds?.length || f?.tagIds?.length);
        return narrowed
          ? this.api.work(this.site.slug, {
              facets: f?.facets, disciplineIds: f?.disciplineIds, tagIds: f?.tagIds
            }, 1, 9).pipe(catchError(() => of(null)))
          : of(null);
      })
    ),
    { initialValue: null }
  );

  readonly total = computed(() => this.page()?.totalCount ?? this.site.work().length);

  /**
   * §7, the work order - the same order everywhere, from the same function: the face's leading
   * discipline first, then showcase, then the lens. A narrowed section ranks its own page the
   * same way.
   */
  private readonly available = computed(() => {
    const own = this.page()?.items;
    return own
      ? leadFirst(own, this.site.portfolio()?.showcase ?? [], this.site.lens())
      : this.site.workByLens();
  });

  readonly ordered = computed(() => this.available().slice(0, this.limit() ?? (this.wheel() ? 9 : 3)));

  /** The pieces as the ring wants them - a card's worth each, the API's shape left behind. */
  readonly orbit = computed<OrbitItem[]>(() =>
    this.ordered().map(item => ({
      id: item.id,
      title: item.title,
      summary: item.summary,
      href: '/work/' + item.slug,
      kinds: facetKinds(item.facets),
      facts: item.facts ?? [],
      coverUrl: item.coverImage ? this.api.mediaUrl(item.coverImage.url) : null,
      coverAlt: item.coverImage?.altText ?? '',
      year: item.publishedAt ? item.publishedAt.slice(0, 4) : null,
      language: item.primaryLanguage ?? null,
      color: item.coverImage?.placeholder ? averageColor(item.coverImage.placeholder) : null
    }))
  );

  kinds(item: WorkItemSummary): string {
    return item.facets.map(f => label(FACET, f)).join(', ');
  }

  facetKinds = facetKinds;
}
