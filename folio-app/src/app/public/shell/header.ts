import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { SiteStore } from '../../core/site/site';
import { LensSwitch } from './lens-switch';

/**
 * The header - FRONTEND-DESIGN §3. Sticky, 56px, a hairline, the paper blurred behind it.
 *
 * Every link is a route. Work, About and Contact are the site's shape. The owner's pages join
 * them once the API carries a `showInHeader` flag beside `showInFooter`; until then they are
 * linked from the footer, where the flag they do have puts them. Nothing here is an anchor:
 * the first mock-up linked `#work` and `#about` on one long page, and a header that says three
 * things that all mean "scroll down" is not navigation.
 */
@Component({
  selector: 'folio-header',
  imports: [RouterLink, RouterLinkActive, LensSwitch],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="header__inner">
      <a class="header__name" routerLink="/">{{ site.portfolio()?.fullName ?? 'Folio' }}</a>

      <nav class="header__nav" aria-label="Site">
        <a routerLink="/work" routerLinkActive="header__link--active">Work</a>
        <a routerLink="/about" routerLinkActive="header__link--active">About</a>
        <a routerLink="/contact" routerLinkActive="header__link--active">Contact</a>
      </nav>

      <folio-lens-switch class="header__lens" />
    </div>
  `,
  styles: `
    :host {
      position: sticky;
      inset-block-start: 0;
      z-index: 10;
      display: block;
      border-block-end: 1px solid var(--folio-border);
      background: color-mix(in oklab, var(--folio-bg) 82%, transparent);
      backdrop-filter: blur(8px);
    }

    .header__inner {
      max-inline-size: var(--folio-page);
      margin-inline: auto;
      padding-inline: var(--folio-space-4);
      block-size: 56px;
      display: flex;
      align-items: center;
      gap: var(--folio-space-3);
    }

    @media (min-width: 768px) { .header__inner { gap: var(--folio-space-5); } }

    /* The name gives way before the links do: on a 375px screen "Onise Tsotsonava" trims to
       what fits and Work · About · Contact stay whole, because they are the way onward. */
    .header__name {
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-0);
      text-decoration: none;
      white-space: nowrap;
      min-inline-size: 0;
      overflow: hidden;
      text-overflow: ellipsis;
    }

    .header__nav {
      display: flex;
      flex-shrink: 0;
      gap: var(--folio-space-3);
      margin-inline-start: auto;
      font-size: var(--folio-step--1);
      letter-spacing: 0.06em;
      text-transform: uppercase;
    }

    @media (min-width: 768px) { .header__nav { gap: var(--folio-space-4); } }

    .header__nav a { text-decoration: none; color: var(--folio-text-muted); padding-block: var(--folio-space-2); }
    .header__nav a:hover, .header__link--active { color: var(--folio-text); }
    .header__link--active { box-shadow: inset 0 -1px 0 var(--folio-accent); }

    .header__lens { display: none; }
    @media (min-width: 1024px) { .header__lens { display: block; } }
  `
})
export class Header {
  readonly site = inject(SiteStore);
}
