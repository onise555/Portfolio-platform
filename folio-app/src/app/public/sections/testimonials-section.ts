import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { Pager, Paged } from '../shell/pager';
import { RouterLink } from '@angular/router';
import { Feedback, PortfolioSection, WorkItemSummary } from '../../core/api/models';
import { LoadState, SiteStore } from '../../core/site/site';
import { SECTION_TITLES, SECTION_ICONS } from './labels';
import { Icon } from 'design';

/**
 * `SectionKind.Testimonials`. Published feedback only - the route sees nothing else. Every
 * field of `FeedbackPublicDto`: the body as a quote, the author and their context, the rating
 * as stars, the kind as a label, the date, the owner's reply indented, and the work it was
 * about as a link when the item is known. On Home, one pull quote; on About, all of them.
 */
@Component({
  selector: 'folio-testimonials-section',
  imports: [RouterLink, DatePipe, Icon, Pager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { role: 'region', '[attr.aria-labelledby]': "'section-' + section().key", '[class.section--teaser]': 'teaser()' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">
      <folio-icon class="section__icon" [name]="icon" />{{ section().title ?? title }}
    </h2>

    <div class="section__body">
      <ul class="rows spec-items">
        @for (f of shown(); track f.id) {
          <li class="row quote">
            <blockquote class="quote__body">
              <p>{{ f.body }}</p>
            </blockquote>
            <p class="meta quote__meta">
              <span class="quote__author">{{ f.authorName }}</span>
              @if (f.authorContext) {
                <span>{{ f.authorContext }}</span>
              }
              @if (f.rating) {
                <span role="img" [attr.aria-label]="f.rating + ' out of 5'">{{ stars(f.rating) }}</span>
              }
              @if (kindLabel(f.kind); as k) {
                <span>{{ k }}</span>
              }
              <span><time [attr.datetime]="f.submittedAt">{{ f.submittedAt | date: 'MMM yyyy' }}</time></span>
              @if (workFor(f); as w) {
                <span>about <a [routerLink]="['/work', w.slug]">{{ w.title }}</a></span>
              }
            </p>
            @if (f.reply; as r) {
              <div class="quote__reply">
                <p class="row__note">{{ r.text }}</p>
                <p class="meta"><span>Reply</span><span><time [attr.datetime]="r.at">{{ r.at | date: 'MMM yyyy' }}</time></span></p>
              </div>
            }
          </li>
        } @empty {
          @if (state() === 'loading') {
            <li class="section__empty" aria-busy="true">Reading what people said…</li>
          } @else if (state() === 'failed') {
            <li class="section__empty">The references could not be read just now.</li>
          } @else {
            <li class="section__empty">No references yet.</li>
          }
        }
      </ul>
      @if (teaser() && total() > shown().length) {
        <a class="section__more" routerLink="/about" queryParamsHandling="preserve" fragment="section-{{ section().key }}">
          {{ total() - shown().length }} more {{ total() - shown().length === 1 ? 'reference' : 'references' }}
        </a>
      }
      <!-- In full, past the first page: the rest a page at a time, from the paged route. -->
      @if (!teaser() && page(); as pg) { <folio-pager [page]="pg" label="Pages of references" previous="Earlier" next="More" (go)="go.emit($event)" /> }
    </div>
  `,
  styles: `
    /* A quote is someone else's words, so it stands on its own panel: the surface colour, a
       hairline, the page's radius, 24px inside. The same panel on Home and About. */
    .quote {
      padding: var(--folio-space-4);
      background: var(--folio-panel);
      backdrop-filter: var(--folio-panel-blur);
      -webkit-backdrop-filter: var(--folio-panel-blur);
      box-shadow: var(--folio-panel-edge);
      border: 1px solid var(--folio-border);
      border-radius: var(--folio-radius-2);
    }
    .quote__body { margin: 0; }
    .quote__body p {
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-1);
      font-weight: 500;
      line-height: 1.4;
      margin: 0;
      text-wrap: pretty;
      max-inline-size: 40ch;
    }
    /* On Home one quote carries the section, so it is set a step larger and hangs its opening mark. */
    :host(.section--teaser) .quote__body p { font-size: var(--folio-step-2); line-height: 1.3; text-indent: -0.4em; }
    .quote__body p::before { content: '“'; }
    .quote__body p::after { content: '”'; }
    .quote__meta { margin-block-start: var(--folio-space-3); align-items: baseline; }
    .quote__author { color: var(--folio-text); font-weight: 500; }
    /* The reply is the owner's aside, one quiet line, never a second quote. */
    .quote__reply {
      margin-block-start: var(--folio-space-3);
      padding-inline-start: var(--folio-space-3);
      border-inline-start: 2px solid var(--folio-border);
      display: flex;
      flex-wrap: wrap;
      gap: var(--folio-space-2) var(--folio-space-3);
      align-items: baseline;
      font-size: var(--folio-step--1);
    }
    .quote__reply .row__note { font-size: inherit; }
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
  readonly icon = SECTION_ICONS.Testimonials;
  readonly teaser = computed(() => this.density() === 'teaser');

  /** The highest-rated first; a recruiter reads one and it should be the best one. */
  private readonly ordered = computed(() =>
    [...this.feedback()].sort((a, b) => (b.rating ?? 0) - (a.rating ?? 0) || b.submittedAt.localeCompare(a.submittedAt))
  );

  readonly shown = computed(() => (this.teaser() ? this.ordered().slice(0, 1) : this.ordered()));

  stars(rating: number): string {
    return '★'.repeat(Math.max(0, Math.min(5, rating))) + '☆'.repeat(Math.max(0, 5 - rating));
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
