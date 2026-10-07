import { isPlatformBrowser } from '@angular/common';
import { ChangeDetectionStrategy, Component, PLATFORM_ID, inject, input } from '@angular/core';
import { WorkCard } from 'design';
import { RelatedWork } from '../../core/api/models';
import { cardCover } from '../media/cover';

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
              @let c = cover(r);
              <folio-work-card
                [title]="r.title"
                [summary]="r.summary"
                [kind]="r.reason"
                [href]="'/work/' + r.slug"
                [coverUrl]="c?.url ?? null"
                [coverAlt]="c?.alt ?? ''"
                [coverWidth]="c?.width ?? null"
                [coverHeight]="c?.height ?? null"
                [coverSources]="c?.sources ?? []"
                [coverColor]="c?.color ?? null"
                [coverBlur]="c?.blur ?? null" />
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
  private readonly inBrowser = isPlatformBrowser(inject(PLATFORM_ID));
  readonly items = input.required<readonly RelatedWork[]>();

  cover(r: RelatedWork) {
    return cardCover(r.coverImage, this.inBrowser);
  }
}
