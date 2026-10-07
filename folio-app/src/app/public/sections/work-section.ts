import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, computed, inject, input, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Orbit, OrbitItem, WorkCard, Icon } from 'design';
import { catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { PortfolioSection, WorkItemSummary } from '../../core/api/models';
import { leadFirst } from '../../core/site/lens';
import { ALL_FACES, LoadState, SiteStore } from '../../core/site/site';
import { FolioMotion } from '../composition/motion';
import { cardCover } from '../media/cover';
import { FACET, WORK_HEADINGS, facetKinds, label, SECTION_ICONS } from './labels';

/** A narrowed section's own read, and where it stands. */
interface OwnRead { state: LoadState; items: WorkItemSummary[]; total: number }

/**
 * `SectionKind.Work` - the teaser on Home. FRONTEND-DESIGN §8.
 *
 * With three pieces or more the face's work stands on the Orbit primitive: up to nine on a
 * ring, the lead in front, turned by the reader - and by itself, every so often, when the
 * owner's carousel spec says so (`layout.carousel.autoplayMs`). With fewer, the lead-and-two grid
 * draws them instead. An owner who composes the section - a grid with span rules, a carousel, a
 * masonry, a scene - gets exactly that, with every piece the section fetched: the cards are the
 * section's items, laid out by the host's stylesheet, drawn on the section's card spec, and played
 * with its enter, hover and press motions. The section's `filter` is the query it runs - an owner
 * can make this section "Game work only" from the admin and nothing here changes.
 *
 * Three states, never a fourth: the cards' outline while the read is on its way, the cards, or a
 * sentence that the work could not be read with a way to try again. A face with nothing published
 * says so and offers everything instead.
 */
@Component({
  selector: 'folio-work-section',
  imports: [WorkCard, Orbit, RouterLink, Icon, FolioMotion],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", class: 'section--teaser', '[class.section--wide]': 'wheel()' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">
      <folio-icon class="section__icon" [name]="icon" />{{ heading() }}
    </h2>

    <div class="section__body">
      @switch (state()) {
        @case ('loading') {
          <div class="work__grid work__grid--default" aria-busy="true">
            <p class="work__sr" role="status">Loading the work…</p>
            @for (n of [0, 1, 2]; track n) { <div class="work__ghost" [class.lead]="n === 0"></div> }
          </div>
        }
        @case ('failed') {
          <p class="section__empty" role="alert">The work could not be read just now.</p>
          <button type="button" class="folio-button work__retry" (click)="retry()">Try again</button>
        }
        @default {
          @if (wheel()) {
            <folio-orbit [items]="orbit()" [label]="heading()" [every]="every()" />
          } @else if (ordered().length) {
            <div class="work__grid spec-items" [class.work__grid--default]="!composed()">
              @for (item of ordered(); track item.id; let first = $first) {
                @let c = cover(item);
                <folio-work-card
                  [title]="item.title"
                  [summary]="item.summary"
                  [kind]="kinds(item)"
                  [kinds]="facetKinds(item.facets)"
                  [practices]="practices(item)"
                  [facts]="item.facts ?? []"
                  [href]="'/work/' + item.slug"
                  [coverUrl]="c?.url ?? null"
                  [coverAlt]="c?.alt ?? ''"
                  [coverWidth]="c?.width ?? null"
                  [coverHeight]="c?.height ?? null"
                  [coverSources]="c?.sources ?? []"
                  [coverColor]="c?.color ?? null"
                  [coverBlur]="c?.blur ?? null"
                  [eager]="first"
                  [publishedAt]="item.publishedAt ?? null"
                  [language]="item.primaryLanguage"
                  [lead]="first && !composed()"
                  [folioMotion]="cardMotion()"
                  [style.view-transition-name]="'work-' + item.id" />
              }
            </div>
          } @else {
            @if (site.profession() && !narrowed()) {
              <p class="section__empty">Nothing is published as {{ site.profession()!.title }} yet.</p>
              <a class="section__more" routerLink="/work" [queryParams]="everything()">See everything</a>
            } @else {
              <p class="section__empty">Nothing is published here yet.</p>
            }
          }

          @if (total() > ordered().length) {
            <a class="section__more" routerLink="/work" [queryParams]="site.carried()">All work ({{ total() }})</a>
          } @else if (ordered().length > 0) {
            <a class="section__more" routerLink="/work" [queryParams]="site.carried()">All work</a>
          }
        }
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
      .work__grid--default { grid-template-columns: repeat(3, minmax(0, 1fr)); grid-auto-rows: auto; align-items: start; }
      .work__grid--default > .lead { grid-row: span 2; }
      .work__grid--default > .work__ghost.lead { grid-column: span 2; }
    }
    /* The cards' outline while they are on their way: the same grid, quiet blocks. */
    .work__ghost {
      aspect-ratio: 3 / 2;
      border-radius: var(--folio-radius-2);
      background: color-mix(in oklab, var(--folio-text) 8%, transparent);
      animation: work-ghost 1.6s ease-in-out infinite;
    }
    @keyframes work-ghost { 50% { opacity: 0.55; } }
    @media (prefers-reduced-motion: reduce) { .work__ghost { animation: none; } }
    .work__sr { position: absolute; inline-size: 1px; block-size: 1px; overflow: hidden; clip-path: inset(50%); white-space: nowrap; margin: 0; }
    .work__retry { margin-block-start: var(--folio-space-3); }
  `
})
export class WorkSection {
  private readonly api = inject(PortfolioApi);
  readonly site = inject(SiteStore);
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  readonly icon = SECTION_ICONS.Work;

  readonly section = input.required<PortfolioSection>();
  /** How many to show; by default nine on the ring, three in the grid, every one fetched when composed. */
  readonly limit = input<number | null>(null);

  readonly heading = computed(() => this.section().title ?? WORK_HEADINGS[this.site.lens()]);

  /** The owner laid the section out with a primitive other than the ring. */
  readonly composed = computed(() => {
    const p = this.section().layout?.primitive;
    return !!p && p !== 'Orbit';
  });

  /** The ring, when there is enough to turn and the owner has not composed something else. */
  readonly wheel = computed(() => !this.composed() && this.available().length >= 3);

  /** Seconds between turns of the ring, from the owner's carousel spec; none when it has none. */
  readonly every = computed(() => {
    const ms = this.section().layout?.carousel?.autoplayMs ?? 0;
    return ms > 0 ? ms / 1000 : 0;
  });

  /** The card spec's own motions, each with its trigger: the entrance, the hover, the press. */
  readonly cardMotion = computed(() => {
    const c = this.section().card;
    return c ? [c.enter, c.hover, c.press] : null;
  });

  /** Whether the owner narrowed this section with a filter of its own. */
  readonly narrowed = computed(() => {
    const f = this.section().filter;
    return !!(f?.facets?.length || f?.disciplineIds?.length || f?.tagIds?.length);
  });

  /** "Try again" here asks the section's own read again, or the site's shared one. */
  private readonly attempt = signal(0);

  /**
   * The section's own query when the owner narrowed it (`filter`); the store's first page
   * otherwise, which the shell already loaded - one request, not two for the same nine.
   */
  private readonly own = toSignal(
    combineLatest([
      toObservable(computed(() => ({ s: this.section(), narrowed: this.narrowed(), lang: this.site.language() }))),
      toObservable(this.attempt)
    ]).pipe(
      switchMap(([{ s, narrowed, lang }]) => {
        if (!narrowed) return of(null);
        const f = s.filter;
        return this.api.work(this.site.slug, { facets: f?.facets, disciplineIds: f?.disciplineIds, tagIds: f?.tagIds }, 1, 24, lang).pipe(
          map(p => ({ state: 'ready', items: p.items, total: p.totalCount }) as OwnRead),
          catchError(() => of({ state: 'failed', items: [], total: 0 } as OwnRead)),
          startWith({ state: 'loading', items: [], total: 0 } as OwnRead)
        );
      })
    ),
    { initialValue: null as OwnRead | null }
  );

  readonly state = computed<LoadState>(() => {
    if (this.narrowed()) return this.own()?.state ?? 'loading';
    return this.site.workState();
  });

  readonly total = computed(() => (this.narrowed() ? this.own()?.total ?? 0 : this.site.workTotal()));

  retry(): void {
    if (this.narrowed()) this.attempt.update(n => n + 1);
    else this.site.retry();
  }

  /**
   * §7, the work order - the same order everywhere, from the same function: the face's leading
   * discipline first, then showcase, then the lens. A narrowed section ranks its own page the
   * same way.
   */
  private readonly available = computed(() =>
    this.narrowed()
      ? leadFirst(this.own()?.items ?? [], this.site.portfolio()?.showcase ?? [], this.site.lens())
      : this.site.workByLens()
  );

  readonly ordered = computed(() => {
    const all = this.available();
    const cap = this.limit() ?? (this.composed() ? all.length : this.wheel() ? 9 : 3);
    return all.slice(0, cap);
  });

  /** The index with every face's work, for a face with nothing published. */
  readonly everything = computed(() => ({ ...this.site.carried(), as: ALL_FACES }));

  /** The pieces as the ring wants them - a card's worth each, the API's shape left behind. */
  readonly orbit = computed<OrbitItem[]>(() =>
    this.ordered().map(item => {
      const c = this.cover(item);
      return {
        id: item.id,
        title: item.title,
        summary: item.summary,
        href: '/work/' + item.slug,
        kinds: facetKinds(item.facets),
        facts: item.facts ?? [],
        coverUrl: c ? this.api.mediaUrl(c.url) : null,
        coverAlt: c?.alt ?? '',
        coverWidth: c?.width ?? null,
        coverHeight: c?.height ?? null,
        coverSources: c?.sources ?? [],
        year: item.publishedAt ? item.publishedAt.slice(0, 4) : null,
        language: item.primaryLanguage ?? null,
        color: c?.color ?? null
      };
    })
  );

  cover(item: WorkItemSummary) {
    return cardCover(item.coverImage, this.inBrowser);
  }

  kinds(item: WorkItemSummary): string {
    return item.facets.map(f => label(FACET, f)).join(', ');
  }

  /** §7, the row metadata: an engineer reads the practices first. */
  practices(item: WorkItemSummary): string | null {
    if (this.site.lens() !== 'Engineer') return null;
    return this.site.disciplineNames(item.disciplineIds).join(' · ') || null;
  }

  facetKinds = facetKinds;
}
