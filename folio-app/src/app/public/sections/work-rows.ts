import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, computed, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { MotionSpec, WorkItemSummary } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { FolioMotion } from '../composition/motion';
import { FolioTilt } from '../composition/tilt';
import { CardCover, cardCover } from '../media/cover';
import { workMeta } from './labels';
import { TPipe } from '../copy-pipe';

/** One piece as a row needs it: the words already composed for this reader, the cover resolved. */
interface Row {
  item: WorkItemSummary;
  meta: string[];
  cover: CardCover | null;
}

/**
 * The work as an editorial index - Home's work band and the work index share it.
 *
 * A vertical list of large rows, one rule between them: the kind, the year and the practice in
 * the meta face, the title large, one short line under it. The pictures stay out of the way until
 * they are asked for. On a wide screen with a pointer a row's cover appears beside it, in the
 * right-hand stage, while the row is hovered or focused - it follows the row because it belongs
 * to it. Where there is no hover (a phone, a tablet) the cover is simply part of the row: full
 * width above the words on a phone, beside them on a tablet.
 *
 * `view="grid"` is the same pieces as a plain grid of covers - no card boxes, a small radius,
 * the words under the picture - for the reader who scans by image.
 *
 * `skeleton` draws the rows' own outline while the read is on its way: the same rule, the same
 * line heights, so nothing moves when the words arrive.
 *
 * The cover keeps `view-transition-name: work-<id>`, so opening a piece carries its picture into
 * the case study.
 */
@Component({
  selector: 'folio-work-rows',
  imports: [RouterLink, Icon, FolioMotion, FolioTilt, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (skeleton() > 0) {
      <ol class="rows" [class.rows--grid]="view() === 'grid'" [class.rows--list]="view() !== 'grid'" aria-hidden="true">
        @for (n of ghosts(); track n; let first = $first) {
          <li class="row row--ghost" [class.row--lead]="first && lead()">
            <div class="row__cover folio-skeleton"></div>
            <div class="row__text">
              <span class="sk sk--meta folio-skeleton"></span>
              <span class="sk sk--title folio-skeleton"></span>
              <span class="sk sk--line folio-skeleton"></span>
            </div>
          </li>
        }
      </ol>
    } @else {
      <ol class="rows spec-items" [class.rows--grid]="view() === 'grid'" [class.rows--list]="view() !== 'grid'" [class.rows--still]="!!motion()">
        @for (r of rows(); track r.item.id; let i = $index; let first = $first) {
          <li class="row" [class.row--lead]="first && lead()" [class.row--echo]="first && echoLead()" [class.row--bare]="!r.cover" [style.--i]="i < 6 ? i : 5" [folioMotion]="motion()"
              folioTilt tiltPart=".row__cover">
            <article class="row__body" [attr.lang]="r.item.primaryLanguage || null">
              @if (r.cover; as c) {
                <div class="row__cover" [class.folio-tilt__part]="view() === 'grid'" [style.background-color]="c.color" [style.background-image]="c.blur ? 'url(&quot;' + c.blur + '&quot;)' : null" [style.view-transition-name]="'work-' + r.item.id">
                  <picture>
                    @for (s of c.sources; track s.type) {
                      <source [type]="s.type" [srcset]="s.srcset" [attr.sizes]="first && lead() ? leadSizes : sizes()" />
                    }
                    <img
                      [src]="c.url"
                      [alt]="c.alt"
                      [attr.width]="c.width"
                      [attr.height]="c.height"
                      [attr.sizes]="c.sources.length ? (first && lead() ? leadSizes : sizes()) : null"
                      [attr.loading]="first && eager() ? 'eager' : 'lazy'"
                      [attr.fetchpriority]="first && eager() ? 'high' : null"
                      decoding="async" />
                  </picture>
                </div>
              }
              <div class="row__text">
                @if (r.meta.length) {
                  <p class="row__meta">
                    @for (m of r.meta; track $index) { <span>{{ m }}</span> }
                  </p>
                }
                @if (level() === 2) {
                  <h2 class="row__title"><a class="row__link" [routerLink]="['/work', r.item.slug]" [queryParams]="site.carried()">{{ r.item.title }}</a></h2>
                } @else {
                  <h3 class="row__title"><a class="row__link" [routerLink]="['/work', r.item.slug]" [queryParams]="site.carried()">{{ r.item.title }}</a></h3>
                }
                @if (r.item.summary) { <p class="row__summary">{{ r.item.summary }}</p> }
                @if (first && lead() && view() === 'grid') { <span class="row__more" aria-hidden="true">{{ 'Read the case study' | t }} <folio-icon name="arrow" /></span> }
                @if (r.item.facts?.length) {
                  <p class="row__facts">
                    @for (f of r.item.facts; track f) { <span>{{ f }}</span> }
                  </p>
                }
              </div>
              <folio-icon class="row__arrow" name="arrow" />
            </article>
          </li>
        }
      </ol>
    }
  `,
  styles: `
    :host { display: block; min-inline-size: 0; }

    .rows { list-style: none; margin: 0; padding: 0; }

    /* ---- the list: rows on one rule ------------------------------------------------------- */
    .rows--list { border-block-start: 1px solid var(--folio-border); }
    .rows--list .row {
      position: relative;
      padding-block: 20px;
      border-block-end: 1px solid var(--folio-border);
      transition: border-color var(--folio-duration-small) var(--folio-ease);
    }
    .rows--list .row:hover { border-block-end-color: var(--folio-control); }

    .row__body {
      display: grid;
      grid-template-columns: minmax(0, 1fr);
      gap: 16px;
      align-items: center;
    }
    .rows--list .row__arrow { display: none; }

    .row__cover {
      position: relative;
      aspect-ratio: 16 / 9;
      overflow: hidden;
      border-radius: var(--folio-radius-media, var(--folio-radius-2));
      background-color: var(--folio-sunk);
      background-size: cover;
      background-position: center;
    }
    .row__cover picture { display: contents; }
    .row__cover img {
      inline-size: 100%;
      block-size: 100%;
      object-fit: cover;
      transition: scale var(--folio-duration-large) var(--folio-ease);
    }

    .row__text { display: grid; gap: 8px; min-inline-size: 0; }

    /* The meta face: kind, year, practice - small, mono, the faintest ink, numbers in columns. */
    .row__meta, .row__facts {
      display: flex;
      flex-wrap: wrap;
      gap: 0 0.6em;
      margin: 0;
      font-family: var(--folio-font-mono);
      font-size: 0.8125rem;
      line-height: 1.4;
      color: var(--folio-text-faint);
      font-variant-numeric: tabular-nums;
    }
    .row__meta span + span::before, .row__facts span + span::before { content: '·'; margin-inline-end: 0.6em; }
    .row__facts { font-family: var(--folio-font-text); font-size: var(--folio-step--1); }

    .row__title {
      margin: 0;
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-3);
      font-weight: 600;
      line-height: 1.1;
      letter-spacing: -0.02em;
      text-wrap: balance;
      color: var(--folio-text-title);
    }
    .row--lead .row__title { font-size: var(--folio-step-4); }
    .row__link {
      color: inherit;
      text-decoration: none;
      outline: none;
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    /* The whole row is the link's target; the words stay the link's name. */
    .row__link::after { content: ''; position: absolute; inset: 0; z-index: 1; border-radius: var(--folio-radius-2); }
    .row__link:focus-visible::after { outline: 2px solid var(--folio-focus, var(--folio-accent)); outline-offset: 2px; }
    .row:hover .row__link, .row:focus-within .row__link { color: var(--folio-accent); }

    /* One sentence, whole: the owner writes a summary that fits; nothing is cut with dots. */
    .row__summary {
      margin: 0;
      max-inline-size: 60ch;
      color: var(--folio-text-muted);
      font-size: var(--folio-step-0);
      line-height: 1.5;
      text-wrap: pretty;
    }

    .row__arrow {
      color: var(--folio-text-faint);
      font-size: 20px;
      transition:
        color var(--folio-duration-small) var(--folio-ease),
        translate var(--folio-duration-medium) var(--folio-ease);
    }
    .row:hover .row__arrow, .row:focus-within .row__arrow { color: var(--folio-accent); translate: var(--folio-hover-shift) 0; }

    /* A tablet, or any screen without a hover: the cover beside the words, always there. */
    @media (min-width: 600px) {
      .rows--list .row__body { grid-template-columns: minmax(0, 2fr) minmax(0, 3fr) 20px; gap: 24px; }
      .rows--list .row--bare .row__body { grid-template-columns: minmax(0, 1fr) 20px; }
      .rows--list .row__arrow { display: block; }
      .rows--list .row__cover { aspect-ratio: 16 / 10; }
    }

    /* Home: the hero above already shows the lead piece's picture, so where covers sit inline the
       lead row does not repeat it one screen later. On hover-reveal screens it still appears. */
    .row--echo .row__cover { display: none; }
    @media (min-width: 600px) { .rows--list .row--echo .row__body { grid-template-columns: minmax(0, 1fr) 20px; } }

    /* A wide screen with a pointer: the cover waits in the stage at the right and appears
       beside its row while the row is hovered or focused, rising 8px as it fades in. */
    @media (min-width: 960px) and (hover: hover) and (pointer: fine) {
      .rows--list .row__body,
      .rows--list .row--bare .row__body,
      .rows--list .row--echo .row__body { grid-template-columns: minmax(0, 1fr) 20px minmax(16rem, 22rem); gap: 32px; }
      .rows--list .row__text { grid-column: 1; grid-row: 1; }
      .rows--list .row__arrow { grid-column: 2; grid-row: 1; }
      .rows--list .row__cover,
      .rows--list .row--echo .row__cover {
        display: block;
        position: absolute;
        z-index: 2;
        inset-inline-end: 0;
        inset-block-start: 50%;
        inline-size: min(22rem, 30%);
        aspect-ratio: 16 / 10;
        translate: 0 calc(-50% + 8px);
        opacity: 0;
        pointer-events: none;
        box-shadow: var(--folio-shadow-float, none);
        transition:
          opacity var(--folio-duration-medium) var(--folio-ease),
          translate var(--folio-duration-medium) var(--folio-ease);
      }
      .rows--list .row:hover .row__cover,
      .rows--list .row:focus-within .row__cover { opacity: 1; translate: 0 -50%; }
      .rows--list .row:hover .row__cover img { scale: var(--folio-hover-scale); }
    }

    /* ---- the grid: the sheet's .grid3 and .card - three to a row above 900, two to 600, one on a
       phone; 36 between rows and 24 between columns (28 on a phone); covers, no boxes --------- */
    .rows--grid { display: grid; grid-template-columns: minmax(0, 1fr); gap: 28px; }
    @media (min-width: 601px) { .rows--grid { grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 36px 24px; } }
    @media (min-width: 901px) { .rows--grid { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
    .rows--grid .row { position: relative; }
    .rows--grid .row__body { align-items: start; gap: 14px; }
    .rows--grid .row__cover { position: relative; aspect-ratio: 3 / 2; border-radius: 12px; }
    /* A hairline inside the cover, so a light picture keeps its edge on the paper. */
    .rows--grid .row__cover::after { content: ''; position: absolute; inset: 0; z-index: 1; border-radius: inherit; box-shadow: inset 0 0 0 1px rgb(10 10 10 / 0.08); pointer-events: none; }
    :host-context([data-theme='dark']) .rows--grid .row__cover::after { box-shadow: inset 0 0 0 1px rgb(255 255 255 / 0.06); }
    .rows--grid .row:hover .row__cover img { scale: var(--folio-hover-scale); }
    .rows--grid .row__text { gap: 6px; }
    .rows--grid .row__meta { font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); }
    .rows--grid .row__title, .rows--grid .row--lead .row__title { font-size: 1.25rem; line-height: 1.25; letter-spacing: -0.02em; }
    :host-context([lang='ka']) .rows--grid .row__title { letter-spacing: -0.01em; line-height: 1.3; }
    .rows--grid .row:hover .row__link { color: var(--folio-accent); }
    .rows--grid .row__cover img { transition: scale 600ms var(--folio-ease); }
    .rows--grid .row__summary { font-size: 0.9375rem; }
    .rows--grid .row__facts { display: none; }
    .row__more { display: none; }

    /* The sheet's .card--lead: the first piece across the grid, when the rest then fill whole
       rows - its cover 21:9, its words in two columns (the title on the left at 30, the line on
       the right at 17), and the way in under the title. 4:3 and one column on a phone. */
    .rows--grid .row--lead { grid-column: 1 / -1; }
    .rows--grid .row--lead .row__cover { aspect-ratio: 21 / 9; border-radius: 14px; }
    .rows--grid .row--lead .row__text { grid-template-columns: minmax(0, 7fr) minmax(0, 5fr); gap: 8px 48px; align-items: start; margin-block-start: 6px; }
    .rows--grid .row--lead .row__meta { grid-column: 1; grid-row: 1; }
    .rows--grid .row--lead .row__title { grid-column: 1; grid-row: 2; font-size: 1.875rem; letter-spacing: -0.03em; line-height: 1.15; }
    .rows--grid .row--lead .row__summary { grid-column: 2; grid-row: 1 / span 3; max-inline-size: 46ch; font-size: 1.0625rem; }
    .rows--grid .row--lead .row__more { display: inline-flex; align-items: center; gap: 6px; grid-column: 1; grid-row: 3; margin-block-start: 6px; color: var(--folio-accent); font-size: 0.9375rem; font-weight: 600; }
    .rows--grid .row--lead .row__more folio-icon { inline-size: 16px; block-size: 16px; transition: translate var(--folio-duration-small) var(--folio-ease); }
    .rows--grid .row--lead:hover .row__more folio-icon { translate: 3px 0; }
    @media (max-width: 600px) {
      .rows--grid .row--lead .row__cover { aspect-ratio: 4 / 3; }
      .rows--grid .row--lead .row__text { grid-template-columns: minmax(0, 1fr); }
      .rows--grid .row--lead .row__meta, .rows--grid .row--lead .row__title, .rows--grid .row--lead .row__summary, .rows--grid .row--lead .row__more { grid-column: 1; grid-row: auto; }
      .rows--grid .row--lead .row__title { font-size: 1.5rem; }
      .rows--grid .row--lead .row__summary { font-size: 0.9375rem; }
    }
    .rows--grid .row__arrow { display: none; }

    /* ---- arrival: 8px up and into colour, 40ms apart, six at most -------------------------- */
    .rows:not(.rows--still) > .row:not(.row--ghost) {
      animation: rows-arrive var(--folio-duration-medium) var(--folio-ease) both;
      animation-delay: calc(var(--i, 0) * 40ms);
    }
    @keyframes rows-arrive { from { opacity: 0.35; translate: 0 8px; } }

    /* ---- the outline while the read is on its way ------------------------------------------- */
    .row--ghost .row__body, .row--ghost { display: grid; }
    .row--ghost { grid-template-columns: minmax(0, 1fr); gap: 16px; }
    .sk { display: block; }
    .row__cover.folio-skeleton { background-color: var(--folio-raised); background-size: 40% 100%, auto; }
    .sk--meta { block-size: 1.05rem; inline-size: 9rem; }
    .sk--title { block-size: calc(var(--folio-step-3) * 1.1); inline-size: min(22rem, 70%); }
    .row--lead .sk--title { block-size: calc(var(--folio-step-4) * 1.1); }
    .sk--line { block-size: 1.5em; inline-size: min(34rem, 90%); }
    .rows--grid .sk--title { block-size: calc(var(--folio-step-1) * 1.25); }
    @media (min-width: 600px) {
      .rows--list .row--ghost { grid-template-columns: minmax(0, 2fr) minmax(0, 3fr) 20px; gap: 24px; align-items: center; }
      .rows--list .row--ghost .row__cover { aspect-ratio: 16 / 10; }
    }
    @media (min-width: 960px) and (hover: hover) and (pointer: fine) {
      .rows--list .row--ghost { grid-template-columns: minmax(0, 1fr); }
      .rows--list .row--ghost .row__cover { display: none; }
    }
  `
})
export class WorkRows {
  readonly site = inject(SiteStore);
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));

  readonly items = input<readonly WorkItemSummary[]>([]);
  /** How many outline rows to draw while the read is on its way; 0 draws the items. */
  readonly skeleton = input(0);
  readonly view = input<'list' | 'grid'>('list');
  /** The heading level of a row's title: 3 under a section's heading, 2 under a page's. */
  readonly level = input<2 | 3>(3);
  /** The first row leads: a size larger. Home's band; the index is uniform. */
  readonly lead = input(false);
  /** The page's hero already shows the first piece's picture: the first row does not repeat it inline. */
  readonly echoLead = input(false);
  /** The first cover is above the fold: fetched at once. */
  readonly eager = input(false);
  /** A section's card spec motions (enter, hover, press); when given, they replace the arrival. */
  readonly motion = input<readonly (MotionSpec | null | undefined)[] | null>(null);

  readonly ghosts = computed(() => Array.from({ length: this.skeleton() }, (_, i) => i));

  /** The lead cover is the page's width. */
  readonly leadSizes = '(min-width: 1200px) 1136px, 100vw';

  readonly sizes = computed(() =>
    this.view() === 'grid'
      ? '(min-width: 1200px) 384px, (min-width: 960px) 30vw, (min-width: 600px) 45vw, 100vw'
      : '(min-width: 960px) 352px, (min-width: 600px) 38vw, 100vw'
  );

  readonly rows = computed<Row[]>(() => {
    const grid = this.view() === 'grid';
    return this.items().map(item => {
      // The sheet's line: "Code · 2026", "Film · 11 min"; a row in the list also names the practice.
      const practice = grid ? null : this.site.disciplineNames(item.disciplineIds)[0] ?? null;
      const meta = workMeta(item, practice).split(' · ').filter(Boolean);
      return { item, meta, cover: cardCover(item.coverImage, this.inBrowser) };
    });
  });
}
