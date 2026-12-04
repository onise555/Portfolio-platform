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
 * The sheet's reference card, as About draws it: the quote, then the author - initials, name,
 * context - then the meta line, and the owner's answer under it on the panel. Three abreast on a
 * wide screen, two on a tablet, one on a phone; the best one first. On Home, the one; on About,
 * all of them.
 */
@Component({
  selector: 'folio-testimonials-section',
  imports: [RouterLink, DatePipe, Icon, Pager, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()' },
  styleUrl: './section.css',
  template: `
    <header class="section__head">
      <h2 class="section__heading" [id]="'section-' + section().key">{{ section().title ?? (title | t) }}</h2>
    </header>

    <div class="section__body">
      @if (shown().length) {
        <ul class="quotes spec-items">
          @for (f of shown(); track f.id; let first = $first) {
            <li class="quote" [class.quote--lead]="first">
              <figure class="quote__figure">
                <blockquote class="quote__body"><p>{{ f.body }}</p></blockquote>
                <figcaption class="who">
                  <span class="who__avatar" aria-hidden="true">{{ initials(f.authorName) }}</span>
                  <span class="who__name"><b>{{ f.authorName }}</b>@if (f.authorContext) { <span>{{ f.authorContext }}</span> }</span>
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
    /* Columns by the room the section has, not by the window: the same section draws in the
       admin's 375-wide share preview, where the window's width said three and the cards were
       cut to a word a line. */
    :host { display: block; container-type: inline-size; }
    .quotes { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 12px; margin: 0; padding: 0; list-style: none; }
    @container (max-width: 860px) { .quotes { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
    @container (max-width: 560px) { .quotes { grid-template-columns: minmax(0, 1fr); } }
    :host(.section--teaser) .quotes { grid-template-columns: minmax(0, 1fr); max-inline-size: 640px; }

    /* The card: the page's ground in a hairline, 14 round, 20 inside (16 on a phone). */
    .quote { display: grid; gap: 16px; align-content: start; padding: 20px; border: 1px solid var(--folio-border); border-radius: 14px; background: var(--folio-bg); }
    @container (max-width: 560px) { .quote { padding: 16px; } }
    .quote__figure { margin: 0; display: grid; gap: 16px; }
    .quote__body { margin: 0; }
    .quote__body p { margin: 0; font-size: 1.03125rem; font-weight: 500; line-height: 1.45; letter-spacing: -0.01em; color: var(--folio-text-title); text-wrap: pretty; }
    .quote__body p::before { content: '“'; }
    .quote__body p::after { content: '”'; }

    .who { display: flex; align-items: center; gap: 12px; }
    .who__avatar { display: inline-grid; place-items: center; inline-size: 40px; block-size: 40px; flex: none; border-radius: 50%; background: var(--folio-raised); color: var(--folio-text-title); font-size: 0.8125rem; font-weight: 600; }
    .who__name { display: grid; gap: 1px; min-inline-size: 0; }
    .who__name b { font-size: 0.875rem; font-weight: 600; color: var(--folio-text-title); }
    .who__name span { font-size: 0.875rem; color: var(--folio-text-muted); }

    /* The meta line in mono: the stars, the kind, the month, the piece it is about. */
    .quote__meta { margin: 0; display: flex; flex-wrap: wrap; align-items: baseline; gap: 0 0.6em; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .quote__meta > * + *::before { content: '·'; margin-inline-end: 0.6em; }
    .quote__meta a { color: var(--folio-text-muted); text-decoration: none; transition: color var(--folio-duration-small) var(--folio-ease); }
    .quote__meta a:hover { color: var(--folio-accent); }
    .quote__stars { color: var(--folio-text-muted); letter-spacing: 0.08em; }

    /* The owner's answer, under the card's words on the panel: never a second quote. */
    .quote__reply { display: grid; gap: 4px; padding: 12px 14px; border-radius: 10px; background: var(--folio-ground); font-size: 0.875rem; }
    .quote__reply p { margin: 0; }
    .quote__reply-by { font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .quote__reply-text { color: var(--folio-text); line-height: 1.5; }

    .quote[aria-busy] { gap: 10px; }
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

  /** The author's initials for the avatar: two letters, or a dot when there is no name. */
  initials(name: string | null | undefined): string {
    return (name ?? '').split(/\s+/).map(w => w[0] ?? '').join('').slice(0, 2).toUpperCase() || '·';
  }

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
