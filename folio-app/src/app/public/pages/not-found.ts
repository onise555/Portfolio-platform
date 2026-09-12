import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { SiteStore } from '../../core/site/site';

/**
 * Not here. FRONTEND-DESIGN §15 wants a redirect resolved before a 404 is admitted; that is
 * step 4. Until then this keeps the shell around the miss and offers the three ways onward.
 */
@Component({
  selector: 'folio-not-found',
  imports: [RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1 class="nf__title">Nothing at this address.</h1>
    <p class="nf__text">It may have moved, or it is not written yet.</p>
    <nav class="nf__links" aria-label="Onward">
      <a routerLink="/work">The work <folio-icon name="arrow" /></a>
      <a routerLink="/about">About {{ site.portfolio()?.fullName ?? '' }} <folio-icon name="arrow" /></a>
      <a routerLink="/">Home <folio-icon name="arrow" /></a>
    </nav>
  `,
  styles: `
    :host { display: block; max-inline-size: var(--folio-page); margin-inline: auto; padding: var(--folio-space-7) var(--folio-space-4); }
    .nf__title { font-size: var(--folio-step-4); }
    .nf__text { color: var(--folio-text-muted); margin-block: var(--folio-space-3) var(--folio-space-5); }
    .nf__links { display: flex; flex-wrap: wrap; gap: var(--folio-space-4); }
    .nf__links a { display: inline-flex; align-items: center; gap: 0.4em; text-decoration: none; }
    .nf__links a:hover { text-decoration: underline; }
  `
})
export class NotFound {
  readonly site = inject(SiteStore);
}
