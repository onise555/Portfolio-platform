import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

/**
 * What a list looks like while it is on its way: rows the height of the real ones, so nothing
 * jumps when they arrive. No words on screen; a screen reader hears `label`.
 *
 * ```html
 * @if (read().loading) { <folio-admin-skeleton-rows [rows]="6" [columns]="4" label="Reading the work" /> }
 * ```
 */
@Component({
  selector: 'folio-admin-skeleton-rows',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="sk" role="status" [attr.aria-label]="label()">
      <div class="sk__head"></div>
      @for (r of rowList(); track r) {
        <div class="sk__row" [style.grid-template-columns]="template()">
          @for (c of columnList(); track c) { <span class="sk__cell" [style.inline-size]="width(r, c)"></span> }
        </div>
      }
    </div>
  `,
  styles: `
    .sk { border: 1px solid var(--folio-border); border-radius: 10px; background: var(--folio-surface); overflow: hidden; }
    .sk__head { block-size: 40px; background: var(--folio-raised); border-block-end: 1px solid var(--folio-border); }
    .sk__row { display: grid; gap: var(--folio-space-3); align-items: center; min-block-size: 56px; padding: 0 12px; }
    .sk__row + .sk__row { border-block-start: 1px solid var(--folio-border); }
    .sk__cell { display: block; block-size: 14px; border-radius: 4px; background: var(--folio-raised); animation: sk-breathe 1.4s var(--folio-ease) infinite alternate; }
    @keyframes sk-breathe { from { opacity: 1; } to { opacity: 0.55; } }
    @media (prefers-reduced-motion: reduce) { .sk__cell { animation: none; } }
  `
})
export class SkeletonRows {
  readonly rows = input(5);
  readonly columns = input(4);
  readonly label = input('Reading');

  readonly rowList = computed(() => Array.from({ length: Math.max(1, this.rows()) }, (_, i) => i));
  readonly columnList = computed(() => Array.from({ length: Math.max(1, this.columns()) }, (_, i) => i));
  /** The first column is the name and takes the room; the rest are narrow. */
  readonly template = computed(() => `minmax(0, 2.4fr) repeat(${Math.max(0, this.columns() - 1)}, minmax(0, 1fr))`);

  /** A fixed, uneven rhythm of widths, so the rows read as text rather than as bars. */
  width(row: number, col: number): string {
    const steps = [92, 70, 84, 58, 76];
    return `${steps[(row + col * 2) % steps.length]}%`;
  }
}
