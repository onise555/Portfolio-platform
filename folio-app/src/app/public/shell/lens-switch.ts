import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { SiteStore } from '../../core/site/site';

/**
 * The one control the site is built around - FRONTEND-DESIGN §7.
 *
 * Three options, one pressed. Changing it reorders what every page emphasises, as a View
 * Transition where the browser has them (SiteStore.setLens). In the header on wide screens
 * and at the top of Home on narrow ones, so it is never more than a glance away.
 */
@Component({
  selector: 'folio-lens-switch',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="lens" role="group" aria-label="Reading as">
      @for (option of site.lenses; track option) {
        <button
          type="button"
          class="lens__option"
          [class.lens__option--active]="site.lens() === option"
          [attr.aria-pressed]="site.lens() === option"
          (click)="site.setLens(option)">
          {{ option }}
        </button>
      }
    </div>
  `,
  styles: `
    .lens { display: inline-flex; gap: 2px; padding: 2px; border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }

    .lens__option {
      font-size: var(--folio-step--1);
      letter-spacing: 0.06em;
      text-transform: uppercase;
      padding: var(--folio-space-1) var(--folio-space-3);
      background: transparent;
      color: var(--folio-text-muted);
      border: 0;
      border-radius: calc(var(--folio-radius-2) - 2px);
      cursor: pointer;
      transition:
        color var(--folio-duration-small) var(--folio-ease),
        background var(--folio-duration-small) var(--folio-ease);
    }

    .lens__option:hover { color: var(--folio-text); }
    /* The pressed one keeps paper-on-ink under the pointer too - :hover outranks a class, and
       the first version went ink-on-ink the moment it was clicked. */
    .lens__option--active, .lens__option--active:hover { color: var(--folio-bg); background: var(--folio-text); }
  `
})
export class LensSwitch {
  readonly site = inject(SiteStore);
}
