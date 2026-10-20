import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, UrlTree } from '@angular/router';
import { filter, map } from 'rxjs';
import { Icon, IconName } from './icon';
import { Brand } from './brand';

/** A technology on the card's foot: the API's icon key (or null for a letter) and its name. */
export interface WorkCardStack { icon: string | null; name: string }

/** `standard` is a 4:3 picture; `wide` a 16:9 one with a larger title, for a featured piece. */
export type WorkCardSize = 'standard' | 'wide';

let nextId = 0;

/*
 * The card's geometry, shared by the card and its skeleton so the two are the same shape to the
 * pixel and nothing moves when the real card replaces the placeholder.
 *
 * A section's CardSpec reaches the card as custom properties (composition.ts → cardCss):
 *   --card-bg / --card-border / --card-shadow / --card-backdrop / --card-pad   the shell
 *   --cover-ratio                                                              the picture's shape
 *   --card-fit                                                                 the picture's fit
 *   --card-media / --card-title / --card-summary / --card-tags / --card-meta    the slots (display)
 *   --card-meta-line / --card-actions                                          the meta line, the way on
 *   --card-title-size                                                          the title's size
 *   --card-max (with --card-min on the grid)                                   the sizing
 * With no spec the card has no box at all: a picture with a small corner and the words beneath.
 */
const GEOMETRY = `
  :host { display: block; min-inline-size: 0; max-inline-size: var(--card-max, none); }
  /* How wide the lead card is belongs to the grid it sits in (the share page sets it per width):
     a rule here answered to the window, and a narrow grid in a wide window - the admin's phone
     preview - got a span of two and an empty column the other cards collapsed into. */

  .card {
    --card-ratio: 4 / 3;
    position: relative;
    display: grid;
    block-size: 100%;
    padding: var(--card-pad, 0);
    background: var(--card-bg, transparent);
    border: var(--card-border, 0 solid transparent);
    border-radius: var(--folio-radius-card);
    box-shadow: var(--card-shadow, none);
    backdrop-filter: var(--card-backdrop, none);
    -webkit-backdrop-filter: var(--card-backdrop, none);
  }
  .card--wide { --card-ratio: 16 / 9; }

  .card__link {
    display: grid;
    grid-template-rows: auto 1fr auto;
    gap: 14px;
    block-size: 100%;
    color: inherit;
    text-decoration: none;
    border-radius: var(--folio-radius-card);
  }

  /* The picture: its box is reserved by the ratio before a byte arrives. An owner's aspect
     (--cover-ratio, from the CardSpec) wins over the size's own. */
  .card__cover {
    position: relative;
    display: var(--card-media, block);
    aspect-ratio: var(--cover-ratio, var(--card-ratio));
    overflow: hidden;
    border-radius: var(--folio-radius-media);
    background-color: var(--folio-sunk);
    background-size: cover;
    background-position: center;
  }

  .card__body { display: grid; gap: 6px; align-content: start; min-inline-size: 0; }

  .card__title {
    display: var(--card-title, block);
    margin: 0;
    font-family: var(--folio-font-display);
    font-size: var(--card-title-size, 1.3125rem);
    font-weight: 600;
    line-height: 1.2;
    letter-spacing: -0.012em;
    color: var(--folio-text-title);
  }
  /* Two lines and no more, whatever the slot's display says: the clamp is on the words inside. */
  /* The summary is shown whole: a card never cuts a sentence off with an ellipsis. */
  .card__clamp { overflow-wrap: anywhere; }
  .card--wide .card__title { font-size: var(--card-title-size, var(--folio-step-2)); }

  .card__summary {
    display: var(--card-summary, block);
    margin: 0;
    font-size: 0.9375rem;
    line-height: 1.5;
    color: var(--folio-text-muted);
  }

  .card__meta {
    /* The line goes with its slot, so a card that keeps no meta has no empty line above its title. */
    display: var(--card-meta-line, flex);
    flex-wrap: wrap;
    align-items: baseline;
    gap: 0 8px;
    min-block-size: 1.4em;
    margin: 0;
    font-size: 0.8125rem;
    line-height: 1.4;
    color: var(--folio-text-faint);
  }

  .card__foot { display: flex; align-items: center; gap: 6px; min-block-size: 28px; }
`;

/**
 * One piece of work, as a card.
 *
 * Deliberately ignorant of the API: it takes the handful of things a card shows and nothing
 * else. That is what lets the admin preview render the identical component the visitor sees -
 * if this knew about PublicPortfolio, the preview would need its own copy, and within a month
 * the two would disagree.
 *
 * No box: the picture with a small corner, the kind on a small label at its lower left and the
 * award, when there is one, at its upper right with a brass dot; then the meta line
 * (practices · facts · year), the title and the summary, two lines each so a row of cards is one
 * height; then the stack's logos (four, or three and "+N") and the way in. The whole card is one
 * link. Hover zooms the picture 3% and turns the title to the accent; nothing else moves.
 */
@Component({
  selector: 'folio-work-card',
  imports: [DatePipe, NgTemplateOutlet, RouterLink, Icon, Brand],
  changeDetection: ChangeDetectionStrategy.OnPush,
  // The grid item is this element, not the article inside it - so the span the lead card
  // takes has to be on the host, or the grid never sees it.
  host: { '[class.lead]': 'lead()' },
  template: `
    <article class="card" [class.card--wide]="wide()" [attr.lang]="language()">
      <!-- A page of this site is a router link carrying the face and the language; anything else is a plain link. -->
      @if (route(); as tree) {
        <a class="card__link" [routerLink]="tree" [attr.aria-labelledby]="id + '-title'" [attr.aria-describedby]="id + '-meta ' + id + '-summary'">
          <ng-container [ngTemplateOutlet]="content" />
        </a>
      } @else {
        <a class="card__link" [attr.href]="href()" [attr.aria-labelledby]="id + '-title'" [attr.aria-describedby]="id + '-meta ' + id + '-summary'">
          <ng-container [ngTemplateOutlet]="content" />
        </a>
      }
    </article>

    <ng-template #content>
        <div class="card__cover" data-slot="media" [style.background-color]="coverColor()" [style.background-image]="blur()">
          @if (coverUrl(); as cover) {
            <picture>
              @for (s of coverSources(); track s.type) {
                <source [type]="s.type" [srcset]="s.srcset" [attr.sizes]="sizes()" />
              }
              <img
                [src]="cover"
                [alt]="coverAlt()"
                [attr.width]="coverWidth()"
                [attr.height]="coverHeight()"
                [attr.sizes]="coverSources().length ? sizes() : null"
                [attr.loading]="eager() ? 'eager' : 'lazy'"
                [attr.fetchpriority]="eager() ? 'high' : null"
                decoding="async" />
            </picture>
          } @else {
            <span class="card__blank" aria-hidden="true"><folio-icon [name]="kindIcon()" /></span>
          }

          @if (kindLabel()) {
            <span class="card__kind" data-slot="tags">
              @if (kinds().length) { <folio-icon [name]="kinds()[0].icon" /> }
              <span class="card__chip-words">{{ kindLabel() }}</span>
            </span>
          }
          @if (award(); as a) {
            <span class="card__award"><span class="card__award-dot" aria-hidden="true"></span><span class="card__chip-words">{{ a }}</span></span>
          }
        </div>

        <div class="card__body">
          <p class="card__meta" [id]="id + '-meta'">
            @if (practices(); as line) {
              <span class="card__practices">{{ line }}</span>
            }
            @for (f of facts(); track f) {
              <span class="card__fact" data-slot="meta">{{ f }}</span>
            }
            @if (publishedAt(); as when) {
              <time class="card__fact" data-slot="meta" [attr.datetime]="when">{{ when | date: 'yyyy' }}</time>
            }
          </p>

          <h3 class="card__title" [id]="id + '-title'"><span class="card__clamp">{{ title() }}</span></h3>
          <p class="card__summary" [id]="id + '-summary'"><span class="card__clamp">{{ summary() }}</span></p>
        </div>

        @if (shownStack().length || cta()) {
          <div class="card__foot">
            @if (shownStack().length) {
              <span class="card__stack">
                @for (t of shownStack(); track t.name) {
                  <folio-brand [icon]="t.icon" [name]="t.name" />
                }
                @if (moreStack() > 0) {
                  <span class="card__stack-more" [attr.title]="moreStackNames()">+{{ moreStack() }}</span>
                }
              </span>
            }
            @if (cta(); as words) {
              <span class="card__more">{{ words }}<folio-icon name="arrow" /></span>
            }
          </div>
        }
    </ng-template>
  `,
  styles: GEOMETRY + `
    .card__link:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 4px; }

    .card__cover picture { display: contents; }
    .card__cover img {
      display: block;
      inline-size: 100%;
      block-size: 100%;
      object-fit: var(--card-fit, cover);
      transition: scale var(--folio-duration-large) var(--folio-ease);
    }
    .card__link:hover .card__cover img { scale: var(--folio-hover-scale); }
    /* At night a picture steps back 6%, so the screen does not glare. */
    :host-context([data-theme='dark']) .card__cover img { filter: brightness(0.94); }
    :host-context(.folio-band-dark) .card__cover img, :host-context([data-band='dark']) .card__cover img { filter: brightness(0.94); }

    .card__blank { position: absolute; inset: 0; display: grid; place-items: center; color: var(--folio-text-faint); font-size: 32px; }

    /* The labels on the picture: a small surface panel over a blur, legible on any photograph. */
    .card__kind, .card__award {
      position: absolute;
      display: inline-flex;
      align-items: center;
      gap: 6px;
      max-inline-size: calc(100% - 24px);
      min-block-size: 26px;
      padding: 0 10px;
      border-radius: var(--folio-radius-1);
      background: color-mix(in oklab, var(--folio-surface) 86%, transparent);
      backdrop-filter: blur(8px);
      -webkit-backdrop-filter: blur(8px);
      color: var(--folio-text-title);
      font-size: var(--folio-text-meta);
      font-weight: 500;
      line-height: 1.2;
      white-space: nowrap;
    }
    .card__chip-words { min-inline-size: 0; overflow-wrap: anywhere; }
    .card__kind { display: var(--card-tags, inline-flex); inset-inline-start: 12px; inset-block-end: 12px; }
    .card__kind folio-icon { inline-size: 14px; block-size: 14px; vertical-align: 0; flex-shrink: 0; }
    .card__award { inset-inline-end: 12px; inset-block-start: 12px; }
    .card__award-dot { inline-size: 6px; block-size: 6px; border-radius: 50%; background: var(--folio-horizon-glow); flex-shrink: 0; }
    @media (prefers-reduced-transparency: reduce) {
      .card__kind, .card__award { background: var(--folio-surface); backdrop-filter: none; -webkit-backdrop-filter: none; }
    }

    .card__practices { color: var(--folio-text-muted); }
    .card__meta > * + *::before { content: '·'; margin-inline-end: 8px; color: var(--folio-text-faint); }
    .card__fact { display: var(--card-meta, inline); }

    .card__title { transition: color var(--folio-duration-small) var(--folio-ease); }
    .card__link:hover .card__title { color: var(--folio-accent); }

    .card__stack { display: inline-flex; align-items: center; gap: 4px; --brand-size: 28px; }
    .card__stack-more {
      display: inline-grid;
      place-items: center;
      min-inline-size: 28px;
      block-size: 28px;
      padding-inline: 4px;
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-tile);
      background: var(--folio-raised);
      color: var(--folio-text-muted);
      font-size: 0.75rem;
      font-weight: 500;
      font-variant-numeric: tabular-nums;
    }

    .card__more {
      display: var(--card-actions, inline-flex);
      align-items: center;
      gap: 6px;
      margin-inline-start: auto;
      font-size: 0.875rem;
      font-weight: 500;
      color: var(--folio-accent);
      white-space: nowrap;
    }
    .card__more folio-icon { inline-size: 16px; block-size: 16px; vertical-align: 0; transition: translate var(--folio-duration-medium) var(--folio-ease); }
    .card__link:hover .card__more folio-icon, .card__link:focus-visible .card__more folio-icon { translate: var(--folio-hover-shift) 0; }
  `
})
export class WorkCard {
  readonly title = input.required<string>();
  readonly summary = input.required<string>();
  /** The kind as words ("Game", "Game · Film"); drawn on the picture when `kinds` is empty. */
  readonly kind = input.required<string>();
  /** The kinds with their icons; when given, the label on the picture names them, with the first one's icon. */
  readonly kinds = input<readonly { icon: IconName; label: string }[]>([]);
  /** Up to three facts the API chose from the facets (`WorkItemSummaryDto.facts`); the meta line. */
  readonly facts = input<readonly string[]>([]);
  readonly href = input.required<string>();
  readonly coverUrl = input<string | null>(null);
  readonly coverAlt = input<string>('');
  /** The cover's own size, so the browser reserves its box before a byte arrives. */
  readonly coverWidth = input<number | null>(null);
  readonly coverHeight = input<number | null>(null);
  /** The encoded sizes, best format first, each as a `<source>` - drawn when the cover has them. */
  readonly coverSources = input<readonly { type: string; srcset: string }[]>([]);
  /** How wide the card is at each breakpoint, for the srcset. The list knows; this is a fair default. */
  readonly sizes = input('(min-width: 1024px) 33vw, (min-width: 768px) 50vw, 100vw');
  /** The placeholder's colour and decoded blur, painted behind the picture while it arrives. */
  readonly coverColor = input<string | null>(null);
  readonly coverBlur = input<string | null>(null);
  /** The first card above the fold: fetched at once and before the rest, never lazily. */
  readonly eager = input(false);
  /**
   * A line before the facts, composed by the list for its reader - an engineer's "Backend · Games"
   * - shown whether or not the facts are. Null shows nothing.
   */
  readonly practices = input<string | null>(null);
  readonly publishedAt = input<string | null>(null);
  /** The language the title and summary are written in - `lang` on the card, for the reader's voice. */
  readonly language = input<string | null>(null);

  /** The first card in a list gets more room - two tracks and the wide shape. Decided by the list. */
  readonly lead = input(false);
  /** The picture's shape: 4:3, or 16:9 with a larger title for a featured piece. `lead` implies wide. */
  readonly size = input<WorkCardSize>('standard');
  /** The award to name on the picture ("Best narrative · Tbilisi Game Jam"); null when it has none. */
  readonly award = input<string | null>(null);
  /** The technologies, in the owner's order; four are drawn, or three and "+N". */
  readonly stack = input<readonly WorkCardStack[]>([]);
  /** The words of the way in; null leaves the foot to the logos. */
  readonly cta = input<string | null>('Read the case study');

  /** The query parameters a link to another page of the site keeps from the current address. */
  readonly carry = input<readonly string[]>(['as', 'lang']);

  /** Unique per card, for the link's accessible name and description. */
  readonly id = `work-card-${nextId++}`;

  private readonly router = inject(Router);
  private readonly url = toSignal(
    this.router.events.pipe(filter(e => e instanceof NavigationEnd), map(() => this.router.url)),
    { initialValue: this.router.url }
  );

  /**
   * An address on this site ("/work/signal-loss") as a router link, with the reader's face and
   * language carried from the current address unless the href names its own - followed by the
   * router, so nothing reloads and `?as=` and `?lang=` survive. Null for anything else ("#", an
   * absolute URL), which stays a plain href.
   */
  readonly route = computed<UrlTree | null>(() => {
    const href = this.href();
    if (!href.startsWith('/') || href.startsWith('//')) return null;
    const tree = this.router.parseUrl(href);
    const here = this.router.parseUrl(this.url()).queryParams;
    for (const key of this.carry()) {
      if (tree.queryParams[key] == null && here[key] != null) tree.queryParams[key] = here[key];
    }
    return tree;
  });

  readonly wide = computed(() => this.lead() || this.size() === 'wide');
  readonly blur = computed(() => (this.coverBlur() ? `url("${this.coverBlur()}")` : null));
  readonly kindLabel = computed(() => (this.kinds().length ? this.kinds().map(k => k.label).join(', ') : this.kind()));
  readonly kindIcon = computed<IconName>(() => this.kinds()[0]?.icon ?? 'image');
  readonly shownStack = computed(() => this.stack().slice(0, this.stack().length > 4 ? 3 : 4));
  readonly moreStack = computed(() => this.stack().length - this.shownStack().length);
  readonly moreStackNames = computed(() => this.stack().slice(this.shownStack().length).map(t => t.name).join(', '));
}

/**
 * The card before its piece arrives: the same geometry, the same size input, in the raised
 * colour with a slow light passing over it (standing still under reduced motion). A grid of
 * these is the work list's loading state - never a "Loading…" word.
 */
@Component({
  selector: 'folio-work-card-skeleton',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.lead]': 'lead()', 'aria-hidden': 'true' },
  template: `
    <div class="card" [class.card--wide]="lead() || size() === 'wide'">
      <div class="card__link">
        <div class="card__cover bone"></div>
        <div class="card__body">
          <p class="card__meta"><span class="bone bone--meta"></span></p>
          <span class="bone card__line"></span>
          <span class="bone card__text"></span>
          <span class="bone card__text card__text--short"></span>
        </div>
        @if (foot()) {
          <div class="card__foot"><span class="bone bone--foot"></span></div>
        }
      </div>
    </div>
  `,
  styles: GEOMETRY + `
    .bone {
      display: block;
      border-radius: var(--folio-radius-1);
      background:
        linear-gradient(90deg, transparent, color-mix(in oklab, var(--folio-surface) 55%, transparent), transparent) no-repeat,
        var(--folio-raised);
      background-size: 40% 100%, auto;
      background-position: -60% 0, 0 0;
      animation: bone 1.4s var(--folio-ease) infinite;
    }
    .card__cover.bone { border-radius: var(--folio-radius-media); }
    @keyframes bone { to { background-position: 160% 0, 0 0; } }
    @media (prefers-reduced-motion: reduce) { .bone { animation: none; } }
    .bone--meta { inline-size: 42%; block-size: 0.8em; }
    .bone--foot { inline-size: 88px; block-size: 28px; }
    /* A line of title is the title's own line height; a line of summary the summary's. */
    .card__line { inline-size: 70%; block-size: calc(var(--card-title-size, 1.3125rem) * 1.2); }
    .card--wide .card__line { block-size: calc(var(--card-title-size, var(--folio-step-2)) * 1.2); }
    .card__text { inline-size: 92%; block-size: calc(0.9375rem * 1.5); }
    .card__text--short { inline-size: 64%; }
  `
})
export class WorkCardSkeleton {
  readonly size = input<WorkCardSize>('standard');
  readonly lead = input(false);
  /** Whether the real cards will have a foot (logos or the way in); on by default. */
  readonly foot = input(true);
}
