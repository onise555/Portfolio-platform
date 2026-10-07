import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { WorkCard } from 'design';
import { RelatedWork } from '../../core/api/models';

/**
 * What to read next - the three the API ranked, each with the reason it is here. A piece from
 * another discipline says so above its card: the inverted similarity exists to send a backend
 * reader to a film, and the reader should see that it was meant.
 */
@Component({
  selector: 'folio-related',
  imports: [WorkCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (items().length) {
      <section class="related" aria-labelledby="related-title">
        <h2 class="related__title" id="related-title">Related</h2>
        <ul class="related__grid">
          @for (r of items(); track r.id) {
            <li class="related__item">
              @if (r.isCrossDiscipline) { <p class="related__cross">From another discipline</p> }
              <folio-work-card
                [title]="r.title"
                [summary]="r.summary"
                [kind]="r.reason"
                [href]="'/work/' + r.slug"
                [coverUrl]="r.coverImage?.url ?? null"
                [coverAlt]="r.coverImage?.altText ?? ''" />
            </li>
          }
        </ul>
      </section>
    }
  `,
  styles: `
    .related { margin-block-start: var(--folio-space-6); padding-block-start: var(--folio-space-5); border-block-start: 1px solid var(--folio-border); }
    .related__title { font-size: var(--folio-step-2); margin-block-end: var(--folio-space-4); }
    .related__grid { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(auto-fill, minmax(min(18rem, 100%), 1fr)); gap: var(--folio-space-5) var(--folio-space-4); }
    .related__item { display: grid; gap: var(--folio-space-2); align-content: start; }
    .related__cross { margin: 0; font-size: var(--folio-step--1); color: var(--folio-accent); }
  `
})
export class Related {
  readonly items = input.required<readonly RelatedWork[]>();
}
