import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { Icon } from 'design';

/**
 * The line under a list that pages (sheet section 16, the Work list): which rows these are -
 * "1–7 of 9" in the meta face - and the two small arrow buttons, the way back and the way on.
 * An arrow with nowhere to go is shown disabled rather than taken away, so the pair stays where
 * the hand expects it. A list read newest first names its arrows "Newer" and "Older".
 */
@Component({
  selector: 'folio-admin-pager',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (total() > 0) {
      <nav class="pager" [attr.aria-label]="'Pages of ' + noun()">
        <span class="pager__range" role="status">{{ from() }}–{{ to() }} of {{ total().toLocaleString('en-GB') }}</span>
        <span class="pager__a">
          <button class="button button--quiet button--small button--icon" type="button" [attr.aria-label]="back()"
                  [disabled]="busy() || page() <= 1" (click)="go.emit(page() - 1)"><folio-icon name="chevron-left" /></button>
          <button class="button button--quiet button--small button--icon" type="button" [attr.aria-label]="on()"
                  [disabled]="busy() || page() >= pages()" (click)="go.emit(page() + 1)"><folio-icon name="chevron-right" /></button>
        </span>
      </nav>
    }
  `,
  styles: `
    :host { display: block; }
    /* The sheet's bar: the range takes the free space's first half and the arrows the end. */
    .pager { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; }
    .pager__range {
      margin-inline-start: auto; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta);
      letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint);
      font-variant-numeric: tabular-nums;
    }
    .pager__a { display: inline-flex; gap: 8px; margin-inline-start: auto; }
  `
})
export class AdminPager {
  /** The page shown, from 1. */
  readonly page = input.required<number>();
  /** Rows a page holds. */
  readonly size = input.required<number>();
  /** Rows in the whole list. */
  readonly total = input.required<number>();
  /** What the rows are, for the pager's name: "pieces", "files". */
  readonly noun = input('the list');
  readonly back = input('Previous page');
  readonly on = input('Next page');
  /** While a page is being read the arrows wait. */
  readonly busy = input(false);
  readonly go = output<number>();

  readonly pages = computed(() => Math.max(1, Math.ceil(this.total() / Math.max(1, this.size()))));
  readonly from = computed(() => Math.min(this.total(), (this.page() - 1) * this.size() + 1));
  readonly to = computed(() => Math.min(this.total(), this.page() * this.size()));
}
