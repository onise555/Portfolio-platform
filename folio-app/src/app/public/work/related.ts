import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { CoverImage, RelatedWork, WorkItemSummary } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { CardCover, cardCover } from '../media/cover';
import { FACET, label } from '../sections/labels';
import { TPipe } from '../copy-pipe';

/**
 * A cover as a related piece or a neighbour draws it: the picture at a fixed frame, its
 * placeholder's colour and blur behind it while it arrives, its encoded sizes as sources.
 */
@Component({
  selector: 'folio-cover-frame',
  imports: [TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[style.background-color]': 'cover()?.color ?? null', '[style.background-image]': 'blur()' },
  template: `
    @if (cover(); as c) {
      <picture>
        @for (s of c.sources; track s.type) { <source [type]="s.type" [srcset]="s.srcset" [attr.sizes]="sizes()" /> }
        <img [src]="c.url" [alt]="c.alt" [attr.width]="c.width" [attr.height]="c.height" [attr.sizes]="c.sources.length ? sizes() : null" loading="lazy" decoding="async" />
      </picture>
    }
  `,
  styles: `
    :host { display: block; overflow: hidden; aspect-ratio: var(--frame, 3 / 2); border-radius: var(--folio-radius-media); background-color: var(--folio-sunk); background-size: cover; background-position: center; }
    picture { display: contents; }
    img { display: block; inline-size: 100%; block-size: 100%; object-fit: cover; transition: scale var(--folio-duration-large) var(--folio-ease); }
  `
})
export class CoverFrame {
  readonly cover = input<CardCover | null>(null);
  readonly sizes = input('(min-width: 1024px) 380px, (min-width: 600px) 50vw, 100vw');
  readonly blur = computed(() => (this.cover()?.blur ? `url("${this.cover()!.blur}")` : null));
}

/**
 * What to read next - the three the API ranked, each with the reason it is here. Not cards in
 * boxes: the picture, and the words beneath it, the way a printed index lists its plates. A piece
 * from another discipline says so first: the inverted similarity exists to send a backend reader
 * to a film, and the reader should see that it was meant. Each cover keeps the piece's
 * view-transition name, so it opens into the case study it leads to.
 */
@Component({
  selector: 'folio-related',
  imports: [RouterLink, Icon, CoverFrame, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (items().length) {
      <section class="related" aria-labelledby="related-title">
        <h2 class="related__title" id="related-title">{{ 'Related' | t }}</h2>
        <ul class="related__grid" role="list">
          @for (r of items(); track r.id) {
            <li>
              <article class="piece">
                <a class="piece__link" [routerLink]="['/work', r.slug]" [queryParams]="site.carried()">
                  <folio-cover-frame class="piece__cover" [cover]="cover(r.coverImage)" [style.view-transition-name]="'work-' + r.id" />
                  <p class="piece__meta">
                    @if (r.isCrossDiscipline) { <span class="piece__cross">{{ 'From another discipline' | t }}</span> }
                    <span>{{ r.reason }}</span>
                  </p>
                  <h3 class="piece__title">{{ r.title }}</h3>
                  <p class="piece__summary">{{ r.summary }}</p>
                  <span class="piece__more" aria-hidden="true">{{ 'Read the case study' | t }}<folio-icon name="arrow" /></span>
                </a>
              </article>
            </li>
          }
        </ul>
      </section>
    }
  `,
  styles: `
    :host { display: block; }
    .related__title { font-size: 1.5rem; letter-spacing: -0.02em; color: var(--folio-text-title); padding-block-start: 24px; border-block-start: 1px solid var(--folio-border); margin-block-end: 24px; }
    .related__grid { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(min(17rem, 100%), 1fr)); gap: 32px 28px; }
    .piece { block-size: 100%; }
    .piece__link { display: grid; gap: var(--folio-space-2); align-content: start; block-size: 100%; color: inherit; text-decoration: none; border-radius: var(--folio-radius-media); }
    .piece__link:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 4px; }
    .piece__cover { margin-block-end: var(--folio-space-2); }
    .piece__link:hover .piece__cover ::ng-deep img { scale: var(--folio-hover-scale); }
    .piece__meta { display: flex; flex-wrap: wrap; gap: 0 8px; margin: 0; font-family: var(--folio-font-mono); font-size: 0.78125rem; letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); line-height: 1.4; color: var(--folio-text-faint); }
    .piece__meta span + span::before { content: '·'; margin-inline-end: 8px; }
    .piece__cross { color: var(--folio-text-muted); font-weight: 500; }
    .piece__title { font-size: 1.25rem; font-weight: 600; letter-spacing: -0.02em; line-height: 1.25; color: var(--folio-text-title); transition: color var(--folio-duration-small) var(--folio-ease); }
    .piece__link:hover .piece__title { color: var(--folio-text-muted); }
    .piece__summary { margin: 0; font-size: var(--folio-step--1); line-height: 1.5; color: var(--folio-text-muted); display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
    .piece__more { display: inline-flex; align-items: center; gap: 6px; margin-block-start: var(--folio-space-1); font-size: var(--folio-step--1); font-weight: 500; color: var(--folio-accent); }
    .piece__more folio-icon { inline-size: 16px; block-size: 16px; transition: translate var(--folio-duration-medium) var(--folio-ease); }
    .piece__link:hover .piece__more folio-icon, .piece__link:focus-visible .piece__more folio-icon { translate: var(--folio-hover-shift) 0; }
  `
})
export class Related {
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  readonly site = inject(SiteStore);
  readonly items = input.required<readonly RelatedWork[]>();

  cover(c: CoverImage | null | undefined): CardCover | null {
    return cardCover(c, this.inBrowser);
  }
}

/**
 * The way on in the index's own order: the newer piece and the older one, each a large link with
 * its cover, its kind and its title. Inside a share link the way on stays inside the link.
 * `named` is the set of pieces whose cover already carries a view-transition name on this page
 * (the related three): a name may stand on one element only, so a neighbour that is also related
 * leaves it to the related card.
 */
@Component({
  selector: 'folio-neighbours',
  imports: [RouterLink, Icon, CoverFrame, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (previous() || next()) {
      <nav class="near" [attr.aria-label]="'More work' | t">
        @for (n of both(); track n.dir) {
          @if (n.piece; as w) {
            <a class="near__link" [class.near__link--next]="n.dir === 'next'" [routerLink]="link(w)" [queryParams]="token() ? null : site.carried()">
              <folio-cover-frame class="near__cover" [cover]="cover(w.coverImage)" sizes="160px"
                                 [style.view-transition-name]="named().has(w.id) ? null : 'work-' + w.id" />
              <span class="near__words">
                <span class="near__dir">
                  @if (n.dir === 'previous') { <folio-icon class="near__back" name="arrow" /> }
                  {{ n.dir === 'previous' ? ('Previous' | t) : ('Next' | t) }}
                  @if (n.dir === 'next') { <folio-icon name="arrow" /> }
                </span>
                <span class="near__title">{{ w.title }}</span>
                @if (kinds(w); as k) { <span class="near__kind">{{ k }}</span> }
              </span>
            </a>
          } @else {
            <span class="near__gap" aria-hidden="true"></span>
          }
        }
      </nav>
    }
  `,
  styles: `
    :host { display: block; }
    .near { display: grid; gap: var(--folio-space-3); padding-block: var(--folio-space-4); border-block: 1px solid var(--folio-border); }
    @media (min-width: 768px) { .near { grid-template-columns: 1fr 1fr; gap: var(--folio-space-5); } }
    .near__link {
      display: grid; grid-template-columns: 7.5rem minmax(0, 1fr); gap: var(--folio-space-3); align-items: center;
      padding: var(--folio-space-2); margin: calc(-1 * var(--folio-space-2));
      border-radius: var(--folio-radius-2); color: inherit; text-decoration: none;
      transition: background var(--folio-duration-small) var(--folio-ease);
    }
    @media (min-width: 768px) {
      .near__link { grid-template-columns: 10rem minmax(0, 1fr); }
      .near__link--next { grid-template-columns: minmax(0, 1fr) 10rem; text-align: end; }
      .near__link--next .near__cover { order: 2; }
      .near__link--next .near__dir { justify-content: flex-end; }
    }
    .near__link:hover { background: var(--folio-raised); }
    .near__link:hover .near__cover ::ng-deep img { scale: var(--folio-hover-scale); }
    .near__link:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .near__words { display: grid; gap: var(--folio-space-1); min-inline-size: 0; }
    .near__dir { display: inline-flex; align-items: center; gap: 6px; font-size: var(--folio-step--1); font-weight: 500; color: var(--folio-accent); }
    .near__dir folio-icon { inline-size: 16px; block-size: 16px; transition: translate var(--folio-duration-medium) var(--folio-ease); }
    .near__back { rotate: 180deg; }
    .near__link:hover .near__dir folio-icon:not(.near__back) { translate: var(--folio-hover-shift) 0; }
    .near__link:hover .near__back { translate: calc(-1 * var(--folio-hover-shift)) 0; }
    .near__title { font-family: var(--folio-font-display); font-size: var(--folio-step-2); font-weight: 600; line-height: 1.15; letter-spacing: -0.01em; color: var(--folio-text-title); text-wrap: balance; }
    .near__kind { font-size: 0.8125rem; color: var(--folio-text-faint); }
    .near__gap { display: none; }
    @media (min-width: 768px) { .near__gap { display: block; } }
  `
})
export class Neighbours {
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  readonly site = inject(SiteStore);

  readonly previous = input<WorkItemSummary | null>(null);
  readonly next = input<WorkItemSummary | null>(null);
  /** On `/s/{token}/…` the neighbours open inside the same link. */
  readonly token = input<string | null>(null);
  readonly named = input<ReadonlySet<string>>(new Set());

  readonly both = computed(() => [
    { dir: 'previous' as const, piece: this.previous() },
    { dir: 'next' as const, piece: this.next() }
  ]);

  link(w: WorkItemSummary): string[] {
    const t = this.token();
    return t ? ['/s', t, 'work', w.slug] : ['/work', w.slug];
  }

  kinds(w: WorkItemSummary): string {
    return (w.facets ?? []).map(f => label(FACET, f)).join(', ');
  }

  cover(c: CoverImage | null | undefined): CardCover | null {
    return cardCover(c, this.inBrowser);
  }
}
