import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, afterNextRender, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { filter, map, startWith } from 'rxjs';
import { SiteStore } from '../../core/site/site';
import { LensSwitch } from './lens-switch';

/**
 * The header - FRONTEND-DESIGN §3. Sticky, 56px, the paper blurred behind it, and a hairline
 * that appears once the page has scrolled - at the top there is nothing to separate from.
 *
 * Every link is a route. Work, About and Contact are the site's shape. The owner's pages join
 * them once the API carries a `showInHeader` flag beside `showInFooter`; until then they are
 * linked from the footer, where the flag they do have puts them. Nothing here is an anchor:
 * the first mock-up linked `#work` and `#about` on one long page, and a header that says three
 * things that all mean "scroll down" is not navigation.
 *
 * The lens lives here on every page but Home, where the hero carries it beside the text it
 * changes; one control on a screen, never two.
 */
@Component({
  selector: 'folio-header',
  imports: [RouterLink, RouterLinkActive, LensSwitch],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.header--scrolled]': 'scrolled()' },
  template: `
    <div class="header__inner">
      <a class="header__name" routerLink="/">{{ site.portfolio()?.fullName ?? 'Folio' }}</a>

      <nav class="header__nav" aria-label="Site">
        <a routerLink="/work" routerLinkActive="header__link--active">Work</a>
        <a routerLink="/about" routerLinkActive="header__link--active">About</a>
        <a routerLink="/contact" routerLinkActive="header__link--active">Contact</a>
      </nav>

      @if (!onHome()) {
        <folio-lens-switch class="header__lens" />
      }
    </div>
  `,
  styles: `
    :host {
      position: sticky;
      inset-block-start: 0;
      z-index: 10;
      display: block;
      border-block-end: 1px solid transparent;
      background: color-mix(in oklab, var(--folio-bg) 82%, transparent);
      backdrop-filter: blur(8px);
      transition: border-color var(--folio-duration-medium) var(--folio-ease);
    }
    :host(.header--scrolled) { border-block-end-color: var(--folio-border); }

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
      font-size: var(--folio-step-1);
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

    /* The active page is underlined in the accent; a hovered one draws the line in. */
    .header__nav a {
      position: relative;
      text-decoration: none;
      color: var(--folio-text-muted);
      padding-block: var(--folio-space-2);
      transition: color var(--folio-duration-small) var(--folio-ease);
    }
    .header__nav a::after {
      content: '';
      position: absolute;
      inset-inline: 0;
      inset-block-end: 2px;
      block-size: 1px;
      background: var(--folio-accent);
      transform: scaleX(0);
      transform-origin: left;
      transition: transform var(--folio-duration-medium) var(--folio-ease);
    }
    .header__nav a:hover { color: var(--folio-text); }
    .header__nav a:hover::after, .header__link--active::after { transform: scaleX(1); }
    .header__link--active { color: var(--folio-text); }

    .header__lens { display: none; }
    @media (min-width: 1024px) { .header__lens { display: block; } }
  `
})
export class Header {
  readonly site = inject(SiteStore);
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);

  readonly scrolled = signal(false);

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((e): e is NavigationEnd => e instanceof NavigationEnd),
      map(e => e.urlAfterRedirects),
      startWith(this.router.url)
    ),
    { initialValue: this.router.url }
  );

  readonly onHome = computed(() => (this.url().split('?')[0] || '/') === '/');

  constructor() {
    // Only a browser scrolls; the server renders the top of the page, where the line is off.
    afterNextRender(() => {
      const win = this.document.defaultView;
      if (!win) return;
      const read = () => this.scrolled.set(win.scrollY > 8);
      read();
      win.addEventListener('scroll', read, { passive: true });
    });
  }
}
