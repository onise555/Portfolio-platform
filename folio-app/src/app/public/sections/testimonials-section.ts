import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Feedback, PortfolioSection, WorkItemSummary } from '../../core/api/models';
import { SECTION_TITLES } from './labels';

/**
 * `SectionKind.Testimonials`. Published feedback only - the route sees nothing else. Every
 * field of `FeedbackPublicDto`: the body as a quote, the author and their context, the rating
 * as stars, the kind as a label, the date, the owner's reply indented, and the work it was
 * about as a link when the item is known. On Home, one pull quote; on About, all of them.
 */
@Component({
  selector: 'folio-testimonials-section',
  imports: [RouterLink, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.section--teaser]': 'teaser()' },
  styleUrl: './section.css',
  template: `
    <h2 class="section__heading" [id]="'section-' + section().key">
      <small>Testimonials</small>
      {{ section().title ?? title }}
    </h2>

    <div class="section__body">
      <ul class="rows">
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
                <span [attr.aria-label]="f.rating + ' of 5'">{{ stars(f.rating) }}</span>
              }
              @if (f.kind !== 'Testimonial') {
                <span>{{ f.kind }}</span>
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
          <li class="section__empty">Nothing said yet.</li>
        }
      </ul>
      @if (teaser() && feedback().length > shown().length) {
        <a class="section__more" routerLink="/about" fragment="section-{{ section().key }}">
          {{ feedback().length - shown().length }} more →
        </a>
      }
    </div>
  `,
  styles: `
    .quote__body { margin: 0; }
    .quote__body p {
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-2);
      line-height: 1.25;
      margin: 0;
      text-wrap: pretty;
    }
    :host(.section--teaser) .quote__body p { font-size: var(--folio-step-2); }
    .quote__body p::before { content: '“'; color: var(--folio-accent); }
    .quote__body p::after { content: '”'; color: var(--folio-accent); }
    .quote__meta { margin-block-start: var(--folio-space-2); }
    .quote__author { color: var(--folio-text); }
    .quote__reply {
      margin-block-start: var(--folio-space-3);
      padding-inline-start: var(--folio-space-4);
      border-inline-start: 2px solid var(--folio-border);
      display: grid;
      gap: var(--folio-space-1);
    }
  `
})
export class TestimonialsSection {
  readonly section = input.required<PortfolioSection>();
  readonly feedback = input.required<readonly Feedback[]>();
  /** The work items known to the page, so "about Signal Loss" can be a link. */
  readonly work = input<readonly WorkItemSummary[]>([]);
  readonly density = input<'teaser' | 'full'>('full');

  readonly title = SECTION_TITLES.Testimonials;
  readonly teaser = computed(() => this.density() === 'teaser');

  /** The highest-rated first; a recruiter reads one and it should be the best one. */
  private readonly ordered = computed(() =>
    [...this.feedback()].sort((a, b) => (b.rating ?? 0) - (a.rating ?? 0) || b.submittedAt.localeCompare(a.submittedAt))
  );

  readonly shown = computed(() => (this.teaser() ? this.ordered().slice(0, 1) : this.ordered()));

  stars(rating: number): string {
    return '★'.repeat(Math.max(0, Math.min(5, rating))) + '☆'.repeat(Math.max(0, 5 - rating));
  }

  workFor(f: Feedback): WorkItemSummary | null {
    return f.workItemId ? this.work().find(w => w.id === f.workItemId) ?? null : null;
  }
}
