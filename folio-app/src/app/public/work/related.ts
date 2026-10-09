import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { CoverImage, RelatedWork, WorkItemSummary } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { CardCover, cardCover } from '../media/cover';
import { FACET, label, workKind } from '../sections/labels';
import { FolioTilt } from '../composition/tilt';
import { copy } from '../copy';
import { TPipe } from '../copy-pipe';

/**
 * A cover as a related piece or a neighbour draws it: the picture at a fixed frame, its
 * placeholder's colour and blur behind it while it arrives, its encoded sizes as sources.
 */
@Component({
  selector: 'folio-cover-frame',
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
  imports: [RouterLink, CoverFrame, FolioTilt, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (items().length) {
      <section class="related" aria-labelledby="related-title">
        <h2 class="related__title" id="related-title">{{ 'Related' | t }}</h2>
        <ul class="related__grid" role="list">
          @for (r of items(); track r.id) {
            <li folioTilt tiltPart=".piece__cover">
              <article class="piece">
                <a class="piece__link" [routerLink]="['/work', r.slug]" [queryParams]="site.carried()" [attr.title]="r.summary">
                  <folio-cover-frame class="piece__cover folio-tilt__part" [cover]="cover(r.coverImage)" [style.view-transition-name]="'work-' + r.id" />
                  <p class="piece__meta">
                    @if (kinds().get(r.id); as k) { <span>{{ k }}</span> }
                    <span [class.piece__cross]="r.isCrossDiscipline">{{ why(r) }}</span>
                  </p>
                  <h3 class="piece__title">{{ r.title }}</h3>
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
    /* The sheet's related three: the heading at its h2, the cards as .grid3 (three, two, one), a
       cover, one short meta line - the kind and why it is here - and the title. */
    .related__title { margin: 0 0 24px; font-size: var(--folio-type-h2); font-weight: 600; letter-spacing: -0.03em; line-height: 1.1; color: var(--folio-text-title); }
    .related__grid { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: minmax(0, 1fr); gap: 28px; }
    @media (min-width: 601px) { .related__grid { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 36px 24px; } }
    @media (min-width: 901px) { .related__grid { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
    .piece { block-size: 100%; }
    .piece__link { display: grid; gap: 6px; align-content: start; block-size: 100%; color: inherit; text-decoration: none; border-radius: 12px; }
    .piece__link:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 4px; }
    .piece__cover { position: relative; margin-block-end: 8px; border-radius: 12px; }
    .piece__link:hover .piece__cover ::ng-deep img { scale: var(--folio-hover-scale); }
    .piece__meta { display: flex; flex-wrap: wrap; gap: 0 8px; margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); line-height: 1.4; color: var(--folio-text-faint); }
    .piece__meta span + span::before { content: '·'; margin-inline-end: 8px; }
    .piece__cross { color: var(--folio-text-muted); }
    .piece__title { margin: 0; font-size: 1.25rem; font-weight: 600; letter-spacing: -0.02em; line-height: 1.25; color: var(--folio-text-title); transition: color var(--folio-duration-small) var(--folio-ease); }
    .piece__link:hover .piece__title { color: var(--folio-accent); }
  `
})
export class Related {
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  readonly site = inject(SiteStore);
  readonly items = input.required<readonly RelatedWork[]>();
  /** Each related piece's kind by id ("Code", "Film"), from the index the page already read. */
  readonly kinds = input<ReadonlyMap<string, string>>(new Map());

  cover(c: CoverImage | null | undefined): CardCover | null {
    return cardCover(c, this.inBrowser);
  }

  /** Why it is here, in a few words: another discipline, or the first thing it shares. */
  why(r: RelatedWork): string {
    if (r.isCrossDiscipline) return copy('Another discipline');
    return (r.reason ?? '').split(/,\s*/)[0] ?? '';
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
                <span class="near__dir">{{ n.dir === 'previous' ? ('Previous' | t) : ('Next' | t) }}</span>
                <span class="near__title">{{ w.title }}</span>
              </span>
              <folio-icon class="near__arrow" [class.near__back]="n.dir === 'previous'" name="arrow" />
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
    /* The sheet's .pager: the older and the newer piece as two cards side by side (one above the
       other on a phone) - a 96 thumbnail, the word in mono, the title; the newer one mirrored. */
    .near { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; padding-block: 28px 8px; }
    @media (max-width: 600px) { .near { grid-template-columns: minmax(0, 1fr); } }
    .near__link {
      display: flex; align-items: center; gap: 14px; min-inline-size: 0;
      padding: 14px; border: 1px solid var(--folio-border); border-radius: 14px; background: var(--folio-surface);
      color: inherit; text-decoration: none;
      transition: border-color var(--folio-duration-small) var(--folio-ease), translate var(--folio-duration-small) var(--folio-ease);
    }
    .near__link--next { flex-direction: row-reverse; text-align: end; }
    @media (max-width: 600px) { .near__link--next { flex-direction: row; text-align: start; } }
    .near__link:hover { border-color: var(--folio-control); }
    .near__link:hover .near__cover ::ng-deep img { scale: var(--folio-hover-scale); }
    .near__link:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .near__cover { flex: none; inline-size: 96px; border-radius: 8px; }
    .near__words { display: grid; gap: 2px; flex: 1; min-inline-size: 0; }
    .near__dir { font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .near__title { font-size: 1rem; font-weight: 600; line-height: 1.3; color: var(--folio-text-title); overflow-wrap: anywhere; }
    .near__arrow { flex: none; inline-size: 18px; block-size: 18px; color: var(--folio-text-faint); transition: translate var(--folio-duration-medium) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease); }
    .near__back { rotate: 180deg; }
    .near__link:hover .near__arrow { color: var(--folio-accent); translate: var(--folio-hover-shift) 0; }
    .near__link:hover .near__back { translate: calc(-1 * var(--folio-hover-shift)) 0; }
    .near__gap { display: block; }
    @media (max-width: 600px) { .near__gap { display: none; } }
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
