import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { Pager, Paged } from '../shell/pager';
import { RouterLink } from '@angular/router';
import { Feedback, PortfolioSection, WorkItemSummary } from '../../core/api/models';
import { LoadState, SiteStore } from '../../core/site/site';
import { SECTION_TITLES } from './labels';
import { Icon } from 'design';
import { TPipe } from '../copy-pipe';

/**
 * `SectionKind.Testimonials`. Published feedback only - the route sees nothing else. Every
 * field of `FeedbackPublicDto`: the body as a quote, the author and their context, the rating
 * as stars when there is one, the kind, the date, the owner's reply as an aside, and the work it
 * was about as a link when the piece is known.
 *
 * Set as type, not as cards: the best one large under a thin rule, the rest smaller, two abreast
 * on a wide screen, each under its own rule. On Home, the one large quote; on About, all of them.
 */
@Component({
  selector: 'folio-testimonials-section',
  imports: [RouterLink, DatePipe, Icon, Pager, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()' },
  styleUrl: './section.css',
  template: `
    <header class="section__head">
      <h2 class="section__heading" [id]="'section-' + section().key">{{ section().title ?? title }}</h2>
    </header>

    <div class="section__body">
      @if (shown().length) {
        <ul class="quotes spec-items">
          @for (f of shown(); track f.id; let first = $first) {
            <li class="quote" [class.quote--lead]="first">
              <figure class="quote__figure">
                <blockquote class="quote__body"><p>{{ f.body }}</p></blockquote>
                <figcaption class="quote__by">
                  <span class="quote__author">{{ f.authorName }}</span>
                  @if (f.authorContext) { <span>{{ f.authorContext }}</span> }
                </figcaption>
              </figure>
              <p class="quote__meta">
                @if (f.rating) {
                  <span class="quote__stars" role="img" [attr.aria-label]="f.rating + ' out of 5'">{{ stars(f.rating) }}</span>
                }
                @if (kindLabel(f.kind); as k) { <span>{{ k }}</span> }
                <span><time [attr.datetime]="f.submittedAt">{{ f.submittedAt | date: 'MMM yyyy' }}</time></span>
                @if (workFor(f); as w) {
                  <span>{{ 'about' | t }} <a [routerLink]="['/work', w.slug]" queryParamsHandling="preserve">{{ w.title }}</a></span>
                }
              </p>
              @if (f.reply; as r) {
                <div class="quote__reply">
                  <p class="quote__reply-by">{{ 'Reply ·' | t }} <time [attr.datetime]="r.at">{{ r.at | date: 'MMM yyyy' }}</time></p>
                  <p class="quote__reply-text">{{ r.text }}</p>
                </div>
              }
            </li>
          }
        </ul>
      } @else if (state() === 'loading') {
        <div class="quote quote--lead" aria-busy="true" [attr.aria-label]="'References' | t">
          <span class="folio-skeleton" style="inline-size: 92%; block-size: 1.4em"></span>
          <span class="folio-skeleton" style="inline-size: 70%; block-size: 1.4em"></span>
          <span class="folio-skeleton" style="inline-size: 30%; block-size: 0.8em; margin-block-start: var(--folio-space-3)"></span>
        </div>
      } @else if (state() === 'failed') {
        <p class="section__empty">{{ 'The references could not be read just now.' | t }}</p>
      }
      @if (teaser() && total() > shown().length) {
        <a class="section__more" routerLink="/about" queryParamsHandling="preserve" fragment="section-{{ section().key }}">
          {{ '{n} more' | t: { n: total() - shown().length } }} {{ total() - shown().length === 1 ? ('reference' | t) : ('references' | t) }} <folio-icon name="arrow" />
        </a>
      }
      <!-- In full, past the first page: the rest a page at a time, from the paged route. -->
      @if (!teaser() && page(); as pg) { <folio-pager [page]="pg" [label]="'Pages of references' | t" previous="Earlier" next="More" (go)="go.emit($event)" /> }
    </div>
  `,
  styles: `
    .quotes {
      display: grid;
      grid-template-columns: minmax(0, 1fr);
      gap: var(--folio-space-5) var(--folio-space-5);
      margin: 0;
      padding: 0;
      list-style: none;
    }
    @media (min-width: 768px) {
      .quotes { grid-template-columns: repeat(2, minmax(0, 1fr)); }
      .quote--lead { grid-column: 1 / -1; }
    }

    /* Each quote under its own thin rule; the lead one under the title ink, the rest a hairline. */
    .quote { display: grid; gap: var(--folio-space-3); align-content: start; padding-block-start: var(--folio-space-4); border-block-start: 1px solid var(--folio-border); }
    .quote--lead { border-block-start-color: var(--folio-text-title); }
    .quote__figure { margin: 0; display: grid; gap: var(--folio-space-3); }
    .quote__body { margin: 0; }
    .quote__body p {
      margin: 0;
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-1);
      font-weight: 500;
      line-height: 1.45;
      color: var(--folio-text-title);
      text-wrap: pretty;
      max-inline-size: 52ch;
    }
    .quote--lead .quote__body p { font-size: var(--folio-step-3); line-height: 1.25; letter-spacing: -0.015em; max-inline-size: 30ch; text-indent: -0.4em; }
    .quote__body p::before { content: '“'; }
    .quote__body p::after { content: '”'; }

    .quote__by { display: flex; flex-wrap: wrap; gap: 0 var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .quote__by > * + *::before { content: '·'; margin-inline-end: var(--folio-space-2); color: var(--folio-text-faint); }
    .quote__author { color: var(--folio-text-title); font-weight: 600; }

    .quote__meta { margin: 0; display: flex; flex-wrap: wrap; align-items: baseline; gap: 0 var(--folio-space-2); font-size: var(--folio-step--1); color: var(--folio-text-faint); }
    .quote__meta > * + *::before { content: '·'; margin-inline-end: var(--folio-space-2); }
    .quote__meta a { color: var(--folio-text); font-weight: 600; text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    .quote__meta a:hover { color: var(--folio-accent); }
    .quote__stars { color: var(--folio-text-muted); letter-spacing: 0.08em; }

    /* The reply is the owner's aside: indented under a short rule, never a second quote. */
    .quote__reply { display: grid; gap: 2px; padding-inline-start: var(--folio-space-3); border-inline-start: 1px solid var(--folio-border); font-size: var(--folio-step--1); }
    .quote__reply p { margin: 0; }
    .quote__reply-by { color: var(--folio-text-faint); }
    .quote__reply-text { color: var(--folio-text-muted); line-height: 1.5; }

    .quote[aria-busy] { gap: var(--folio-space-2); }
  `
})
export class TestimonialsSection {
  private readonly site = inject(SiteStore);

  readonly section = input.required<PortfolioSection>();
  readonly feedback = input.required<readonly Feedback[]>();
  /** Whether the references are still on their way, arrived, or could not be read. */
  readonly state = input<LoadState>('ready');
  readonly density = input<'teaser' | 'full'>('full');
  /** The page these came from, so the full section can page; null shows what it was given. */
  readonly page = input<Paged | null>(null);
  readonly go = output<number>();

  /** Everything published, not only this page of it. */
  readonly total = computed(() => this.page()?.totalCount ?? this.feedback().length);

  readonly title = SECTION_TITLES.Testimonials;
  readonly teaser = computed(() => this.density() === 'teaser');

  /** The highest-rated first; a recruiter reads one and it should be the best one. */
  private readonly ordered = computed(() =>
    [...this.feedback()].sort((a, b) => (b.rating ?? 0) - (a.rating ?? 0) || b.submittedAt.localeCompare(a.submittedAt))
  );

  readonly shown = computed(() => (this.teaser() ? this.ordered().slice(0, 1) : this.ordered()));

  /** The stars given, and only those: a four is four stars, not four and an empty one. */
  stars(rating: number): string {
    return '★'.repeat(Math.max(0, Math.min(5, rating)));
  }

  constructor() {
    // "About Signal Loss" names any published piece, not only the six the face's first page has.
    this.site.wantAllWork();
  }

  /** The piece a reference is about, when it is published; nothing when it is not. */
  workFor(f: Feedback): WorkItemSummary | null {
    return this.site.pieceById(f.workItemId);
  }

  /** What kind of note this is, in words; a reference is the default and says nothing. */
  kindLabel(kind: string): string | null {
    return FEEDBACK_KIND[kind] ?? null;
  }
}

/** The feedback kinds a published note can have, as a reader reads them. */
const FEEDBACK_KIND: Record<string, string> = {
  Question: 'A question'
};
