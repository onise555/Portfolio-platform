import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { DatePipe } from '@angular/common';
import { IconName } from './icon';

/**
 * One piece of work, as a card.
 *
 * Deliberately ignorant of the API: it takes the handful of things a card shows and nothing
 * else. That is what lets the admin preview render the identical component the visitor sees —
 * if this knew about PublicPortfolio, the preview would need its own copy, and within a month
 * the two would disagree.
 */
@Component({
  selector: 'folio-work-card',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  // The grid item is this element, not the article inside it - so the span the lead card
  // takes has to be on the host, or the grid never sees it.
  host: { '[class.lead]': 'lead()' },
  template: `
    <article class="card" [class.card--lead]="lead()" [attr.lang]="language()">
      <a class="card__link" [attr.href]="href()">
        @if (coverUrl(); as cover) {
          <div class="card__cover" [style.background-color]="coverColor()" [style.background-image]="blur()">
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
          </div>
        }

        <div class="card__body">
          <p class="card__meta">
            @if (practices(); as line) {
              <span class="card__practices">{{ line }}</span>
            }
            <span class="card__kind">
              @for (k of kinds(); track k.label) {
                <span class="card__facet">{{ k.label }}</span>
              }
              @if (kinds().length === 0) { {{ kind() }} }
            </span>
            @if (facts().length > 0) {
              <span class="card__facts">
                @for (f of facts(); track f) {
                  <span class="card__fact">{{ f }}</span>
                }
              </span>
            }
            @if (publishedAt(); as when) {
              <time [attr.datetime]="when">{{ when | date: 'yyyy' }}</time>
            }
          </p>

          <h3 class="card__title">{{ title() }}</h3>
          <p class="card__summary">{{ summary() }}</p>
        </div>
      </a>
    </article>
  `,
  styles: `
    /* The card is a panel - the surface colour, a hairline, the page's radius - with the
       cover inset at the smaller radius and the words under it; the edge draws in on hover. */
    .card {
      --cover-ratio: 3 / 2;
      block-size: 100%;
      /* A section's card spec reaches here as custom properties - the shell, the frame, the
         slots, the title size - so the owner's card is this card, not a second component. */
      padding: var(--card-pad, var(--folio-space-2));
      background: var(--card-bg, var(--folio-panel));
      backdrop-filter: var(--card-backdrop, var(--folio-panel-blur));
      -webkit-backdrop-filter: var(--card-backdrop, var(--folio-panel-blur));
      box-shadow: var(--card-shadow, var(--folio-panel-edge));
      border: var(--card-border, 1px solid var(--folio-border));
      border-radius: var(--folio-radius-2);
      transition: border-color var(--folio-duration-small) var(--folio-ease);
    }
    .card:hover { border-color: var(--folio-text); }

    /* The lead card is wider and taller. The asymmetry is the point: a grid where every cell
       is identical is the single strongest tell of a generated portfolio. */
    :host { display: block; min-inline-size: 0; max-inline-size: var(--card-max, none); }
    /* Only where the grid has the tracks: on one column a span of two made an empty track
       and a screen of nothing under the lead card on a phone. */
    @media (min-width: 768px) { :host(.lead) { grid-column: span 2; } }
    :host(.lead) .card__title { font-size: var(--card-title-size, var(--folio-step-2)); }
    .card--lead { --cover-ratio: 16 / 10; }
    .card--lead .card__title { font-size: var(--card-title-size, var(--folio-step-2)); }

    .card__link { display: block; text-decoration: none; }
    .card__body { padding: 0 var(--folio-space-2) var(--folio-space-2); }

    .card__cover {
      display: var(--card-media, block);
      aspect-ratio: var(--cover-ratio);
      overflow: hidden;
      background-color: var(--folio-bg);
      background-size: cover;
      background-position: center;
      border-radius: var(--folio-radius-1);
      margin-block-end: var(--folio-space-3);
    }
    .card__cover picture { display: contents; }

    .card__cover img {
      inline-size: 100%;
      block-size: 100%;
      object-fit: var(--card-fit, cover);
      transition: scale var(--folio-duration-large) var(--folio-ease);
    }

    .card__link:hover .card__cover img { scale: 1.03; }

    /* The kind and the year as words, in the text face, at caption size - no pictograms and no
       tracked capitals; a word says "Game" better than a joypad does. */
    .card__meta {
      display: flex;
      align-items: baseline;
      gap: var(--folio-space-3);
      font-size: var(--folio-step--1);
      color: var(--folio-text-muted);
      margin: 0 0 var(--folio-space-2);
    }

    .card__kind { display: var(--card-tags, inline); }
    /* The engineer's line: the practices the piece is filed under, before what kind it is. */
    .card__practices { color: var(--folio-text); }
    .card__facet + .card__facet::before { content: ', '; }
    /* The three facts the server chose - "Unity 6 · Web, Windows · 15 minutes" - as one quiet
       run after the kind; a middle dot between them, never a pictogram. */
    .card__facts { display: var(--card-meta, inline); }
    .card__meta time { display: var(--card-meta, inline); }
    .card__fact + .card__fact::before { content: ' · '; }
    .card__title {
      display: var(--card-title, block);
      font-size: var(--card-title-size, var(--folio-step-1));
      font-weight: 600;
      margin-block-end: var(--folio-space-2);
      text-decoration: underline;
      text-decoration-color: transparent;
      text-underline-offset: 0.15em;
      text-decoration-thickness: 1px;
      transition: text-decoration-color var(--folio-duration-medium) var(--folio-ease);
    }
    .card__link:hover .card__title { text-decoration-color: var(--folio-text); }
    .card__summary { display: var(--card-summary, block); color: var(--folio-text-muted); margin: 0; font-size: var(--folio-step--1); line-height: 1.5; }
  `
})
export class WorkCard {
  readonly title = input.required<string>();
  readonly summary = input.required<string>();
  readonly kind = input.required<string>();
  /** The kinds with their icons; when given, drawn instead of the plain `kind` text. */
  readonly kinds = input<readonly { icon: IconName; label: string }[]>([]);
  /** Up to three facts the API chose from the facets (`WorkItemSummaryDto.facts`); shown after the kind. */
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
   * A line before the kind, composed by the list for its reader - an engineer's "Backend · Games"
   * - shown whether or not the kinds are. Null shows nothing.
   */
  readonly practices = input<string | null>(null);
  readonly publishedAt = input<string | null>(null);
  /** The language the title and summary are written in - `lang` on the card, for the reader's voice. */
  readonly language = input<string | null>(null);

  /** The first card in a list gets more room. Decided by the list, not here. */
  readonly lead = input(false);

  readonly blur = computed(() => (this.coverBlur() ? `url("${this.coverBlur()}")` : null));
}
