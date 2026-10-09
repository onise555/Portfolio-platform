import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { TPipe } from '../copy-pipe';

/** The server's paged shape, whatever the row. */
export interface Paged {
  items: readonly unknown[];
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
  hasNext: boolean;
  hasPrevious: boolean;
}

/**
 * Newer and older, and where the reader is: "13–24 of 31". One pager for every paged read the
 * site makes - the work index, a storyboard's panels, the references - so paging reads the same
 * everywhere.
 *
 * Two ways to move. As links (`link`), the page is `?page=` on the address, so a page of the
 * index can be sent and the back button steps back through it; the server renders it. As
 * buttons, it says which page was asked for and the host fetches it - for a list inside a page,
 * where an address per page would mean nothing.
 *
 * Nothing at all when everything fits on one page.
 */
@Component({
  selector: 'folio-pager',
  imports: [RouterLink, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let p = page();
    @if (p.totalPages > 1) {
      <nav class="pager" [attr.aria-label]="label()">
        @if (link()) {
          @if (p.hasPrevious) { <a class="folio-button pager__step" [routerLink]="[]" [queryParams]="{ page: p.pageNumber - 1 }" queryParamsHandling="merge" rel="prev"><folio-icon name="chevron-left" />{{ previous() }}</a> }
          @else { <span class="folio-button pager__step pager__step--off" aria-hidden="true"><folio-icon name="chevron-left" />{{ previous() }}</span> }
        } @else {
          <button type="button" class="folio-button pager__step" [disabled]="!p.hasPrevious" (click)="go.emit(p.pageNumber - 1)"><folio-icon name="chevron-left" />{{ previous() }}</button>
        }

        <span class="pager__where" aria-live="polite">{{ '{range} of {total}' | t: { range: range(), total: p.totalCount } }}</span>

        @if (link()) {
          @if (p.hasNext) { <a class="folio-button pager__step" [routerLink]="[]" [queryParams]="{ page: p.pageNumber + 1 }" queryParamsHandling="merge" rel="next">{{ next() }}<folio-icon name="chevron-right" /></a> }
          @else { <span class="folio-button pager__step pager__step--off" aria-hidden="true">{{ next() }}<folio-icon name="chevron-right" /></span> }
        } @else {
          <button type="button" class="folio-button pager__step" [disabled]="!p.hasNext" (click)="go.emit(p.pageNumber + 1)">{{ next() }}<folio-icon name="chevron-right" /></button>
        }
      </nav>
    }
  `,
  styles: `
    /* The steps are the site's secondary buttons (styles.css); a step that leads nowhere fades. */
    .pager { display: flex; align-items: center; justify-content: space-between; gap: var(--folio-space-3); padding-block: var(--folio-space-4); }
    .pager__step--off { opacity: 0.45; cursor: default; pointer-events: none; }
    .pager__where { font-size: 0.8125rem; color: var(--folio-text-faint); font-variant-numeric: tabular-nums; }
  `
})
export class Pager {
  readonly page = input.required<Paged>();
  /** Pages as `?page=` links rather than buttons. */
  readonly link = input(false);
  readonly label = input('Pages');
  readonly previous = input('Newer');
  readonly next = input('Older');
  readonly go = output<number>();

  /** "13–24": the rows on this page, counted from the size the server paged by. */
  readonly range = computed(() => {
    const p = this.page();
    if (p.items.length === 0) return '0';
    const from = (p.pageNumber - 1) * p.pageSize + 1;
    return `${from}–${from + p.items.length - 1}`;
  });
}
