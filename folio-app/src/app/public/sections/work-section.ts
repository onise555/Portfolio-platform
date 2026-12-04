import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, computed, inject, input, signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Icon, Ring, RingItem, WorkCard } from 'design';
import { catchError, combineLatest, map, of, startWith, switchMap } from 'rxjs';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { PortfolioSection, WorkItemSummary } from '../../core/api/models';
import { leadFirst } from '../../core/site/lens';
import { ALL_FACES, LoadState, SiteStore } from '../../core/site/site';
import { FolioMotion } from '../composition/motion';
import { cardCover } from '../media/cover';
import { FACET, WORK_HEADINGS, facetKinds, label, workMeta } from './labels';
import { copy } from '../copy';
import { HERO_SHOWS_LEAD } from './hero';
import { WorkRows } from './work-rows';
import { TPipe } from '../copy-pipe';

/** A narrowed section's own read, and where it stands. */
interface OwnRead { state: LoadState; items: WorkItemSummary[]; total: number }

/**
 * `SectionKind.Work` - the work band on Home. FRONTEND-DESIGN §8, as the owner set it on
 * 2026-10-08.
 *
 * By default it is an editorial index at the container's full width: the face's pieces as large
 * rows, the lead first and a size larger, each row's cover appearing beside it on hover or focus
 * (inline on a phone) - then the way to every piece, with the real count, and then one full-bleed
 * still of the second piece on a dark band, 21:9, its title as a caption in the meta face. That
 * still is the page changing pace between the index and whatever the owner put next.
 *
 * No ring and no carousel unless the owner composed one: a section the owner laid out in the admin
 * (a grid with span rules, a carousel, a masonry, a scene) gets exactly that, with every piece the
 * section fetched, as the card the section's card spec describes, played with its enter, hover and
 * press motions; a card spec with no layout of its own draws its cards in a grid that fits the
 * width. The Orbit primitive is the ring Home opens its work with (the v13 sheet): the section's
 * pieces on the wheel, nine at most. The section's `filter` is the query it runs - an owner can
 * make this section "Game work only" from the admin and nothing here changes.
 *
 * Three states, never a fourth: the rows' outline while the read is on its way, the rows, or a
 * sentence that the work could not be read with a way to try again. A face with nothing published
 * says so and offers everything instead.
 */
@Component({
  selector: 'folio-work-section',
  imports: [WorkCard, WorkRows, Ring, RouterLink, Icon, FolioMotion, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", class: 'section--teaser', '[class.section--wide]': '!composed()' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">{{ heading() }}</h2>

    <div class="section__body">
      @switch (state()) {
        @case ('loading') {
          <p class="folio-visually-hidden" role="status">{{ 'Loading the work' | t }}</p>
          <folio-work-rows [skeleton]="4" [lead]="true" />
        }
        @case ('failed') {
          <div class="work__problem" role="alert">
            <p class="section__empty">{{ 'The work could not be read just now.' | t }}</p>
            <button type="button" class="folio-button folio-button--secondary" (click)="retry()">{{ 'Try again' | t }}</button>
          </div>
        }
        @default {
          @if (ordered().length) {
            @if (ring()) {
              <folio-ring [items]="ringItems()" [label]="heading()" [open]="'Read the case study' | t" [previous]="'Previous piece' | t" [next]="'Next piece' | t" />
            } @else if (composed()) {
              <div class="work__grid spec-items">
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
                    [cta]="'Read the case study' | t"
                    [folioMotion]="cardMotion()"
                    [style.view-transition-name]="'work-' + item.id" />
                }
              </div>
            } @else {
              <folio-work-rows [items]="ordered()" [lead]="true" [echoLead]="echoLead()" [motion]="cardMotion()" />
            }

            <a class="section__more" routerLink="/work" [queryParams]="site.carried()">
              {{ total() > 1 ? ('All' | t) + ' ' + total() + ' ' + ('pieces' | t) : ('All work' | t) }}<folio-icon name="arrow" />
            </a>
          } @else {
            @if (site.profession() && !narrowed()) {
              <p class="section__empty">{{ 'Nothing is published as {face} yet.' | t: { face: site.profession()!.title } }}</p>
              <a class="section__more" routerLink="/work" [queryParams]="everything()">{{ 'See everything' | t }}<folio-icon name="arrow" /></a>
            } @else {
              <p class="section__empty">{{ 'Nothing is published here yet.' | t }}</p>
            }
          }
        }
      }
    </div>

    <!-- The change of pace: the second piece, edge to edge, on a dark band. -->
    @if (still(); as s) {
      <figure class="work__still folio-band-dark" data-band="dark">
        <div class="work__still-frame" [style.background-color]="s.cover.color" [style.background-image]="s.cover.blur ? 'url(&quot;' + s.cover.blur + '&quot;)' : null">
          <picture>
            @for (src of s.cover.sources; track src.type) {
              <source [type]="src.type" [srcset]="src.srcset" sizes="100vw" />
            }
            <img [src]="s.cover.url" [alt]="s.cover.alt" [attr.width]="s.cover.width" [attr.height]="s.cover.height"
                 [attr.sizes]="s.cover.sources.length ? '100vw' : null" loading="lazy" decoding="async" />
          </picture>
        </div>
        <figcaption class="work__still-caption">
          <a class="work__still-link" [routerLink]="['/work', s.item.slug]" [queryParams]="site.carried()">{{ s.item.title }}</a>
          @for (m of s.meta; track $index) { <span>{{ m }}</span> }
        </figcaption>
      </figure>
    }
  `,
  styles: `
    /* The index takes the container's full width, the heading above it: 24px to the rows on a
       phone, 32 on a wide screen. */
    :host(.section--wide.section--teaser) { gap: 24px; }
    @media (min-width: 960px) { :host(.section--wide.section--teaser) { gap: 32px; } }

    /* The cards without a layout of their own: as many to a row as fit, never narrower than the card's minimum. */
    .work__grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(var(--card-min, 18rem), 100%), 1fr)); gap: 40px 24px; }
    .work__problem { display: grid; gap: 16px; justify-items: start; }
    .section__more { margin-block-start: 24px; }

    /* ---- the still: edge to edge on Home, inside the column anywhere else -------------------
       Home sets --folio-bleed: 1 and is a size container, so 100cqi is the screen's width; the
       admin's preview sets nothing and the still stays in its column. */
    .work__still {
      position: relative;
      margin-block: 32px 0;
      margin-inline: calc(var(--folio-bleed, 0) * (50% - 50cqi));
      background: var(--folio-bg);
      color: var(--folio-text);
    }
    .work__still-frame {
      aspect-ratio: 16 / 9;
      overflow: hidden;
      background-color: var(--folio-sunk);
      background-size: cover;
      background-position: center;
    }
    @media (min-width: 600px) { .work__still-frame { aspect-ratio: 21 / 9; } }
    .work__still-frame picture { display: contents; }
    .work__still-frame img {
      inline-size: 100%;
      block-size: 100%;
      object-fit: cover;
      transition: scale var(--folio-duration-large) var(--folio-ease);
    }
    .work__still:hover .work__still-frame img { scale: var(--folio-hover-scale); }

    /* The caption lines up with the column's first word, in the meta face. */
    .work__still-caption {
      display: flex;
      flex-wrap: wrap;
      gap: 0 10px;
      padding-block: 16px 24px;
      padding-inline: calc(var(--folio-bleed, 0) * max(var(--folio-gutter), (100cqi - var(--folio-page)) / 2));
      font-family: var(--folio-font-mono);
      font-size: 0.8125rem;
      line-height: 1.4;
      color: var(--folio-text-faint);
      font-variant-numeric: tabular-nums;
    }
    .work__still-caption span::before { content: '·'; margin-inline-end: 10px; }
    .work__still-link { color: var(--folio-text-title); font-weight: 500; text-decoration: none; outline: none; }
    .work__still-link::after { content: ''; position: absolute; inset: 0; }
    .work__still-link:focus-visible::after { outline: 2px solid var(--folio-accent); outline-offset: -4px; }
    .work__still:hover .work__still-link { color: var(--folio-accent); }
  `
})
export class WorkSection {
  private readonly api = inject(PortfolioApi);
  readonly site = inject(SiteStore);
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  readonly section = input.required<PortfolioSection>();
  /** How many to show; by default six rows, every one fetched when composed. */
  readonly limit = input<number | null>(null);

  /** The owner's title as written; the lens's own heading in the reader's language. */
  readonly heading = computed(() => this.section().title ?? copy(WORK_HEADINGS[this.site.lens()], this.site.words()));

  /** The owner set the section to Orbit: its pieces on the ring, as Home opens its work. */
  readonly ring = computed(() => this.section().layout?.primitive === 'Orbit');

  /**
   * The owner laid the section out with a primitive of their own (the ring apart), or drew its
   * pieces on a card of their own: the cards, in that layout or in a grid that fits the width.
   */
  readonly composed = computed(() => {
    const s = this.section();
    return s.layout ? s.layout.primitive !== 'Orbit' : !!s.card;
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

  /** Every published piece the section's query matches - the real count, not the ones drawn. */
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
    const cap = this.limit() ?? (this.ring() ? 9 : this.composed() ? all.length : 6);
    return all.slice(0, cap);
  });

  private readonly heroShowsLead = inject(HERO_SHOWS_LEAD, { optional: true }) ?? false;

  /** The hero above shows this band's first piece already (Home, the face's own order). */
  readonly echoLead = computed(() =>
    this.heroShowsLead && !!this.ordered()[0] && this.ordered()[0].id === this.site.workByLens()[0]?.id
  );

  /** The second piece, full-bleed, when it has a picture and the section is the index. */
  readonly still = computed(() => {
    if (this.composed() || this.ring() || this.state() !== 'ready') return null;
    const item = this.ordered()[1];
    const cover = item ? cardCover(item.coverImage, this.inBrowser) : null;
    if (!item || !cover) return null;
    const year = item.publishedAt ? item.publishedAt.slice(0, 4) : '';
    return { item, cover, meta: [this.kinds(item), year].filter(Boolean) };
  });

  /** The index with every face's work, for a face with nothing published. */
  readonly everything = computed(() => ({ ...this.site.carried(), as: ALL_FACES }));

  cover(item: WorkItemSummary) {
    return cardCover(item.coverImage, this.inBrowser);
  }

  /** The pieces on the ring, each with its cover and its mono line - as Home draws them. */
  readonly ringItems = computed<RingItem[]>(() =>
    this.ordered().map(item => {
      const c = cardCover(item.coverImage, this.inBrowser);
      const q = Object.entries(this.site.carried()).filter((e): e is [string, string] => !!e[1]);
      return {
        id: item.id,
        title: item.title,
        summary: item.summary,
        href: `/work/${item.slug}` + (q.length ? '?' + new URLSearchParams(q).toString() : ''),
        meta: workMeta(item, this.site.disciplineNames(item.disciplineIds)[0]),
        coverUrl: c?.url ?? null,
        coverAlt: c?.alt ?? '',
        coverWidth: c?.width ?? null,
        coverHeight: c?.height ?? null,
        coverSources: c?.sources ?? [],
        color: c?.color ?? null
      };
    }));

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
