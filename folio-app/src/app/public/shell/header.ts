import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, afterNextRender, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { filter, map, startWith } from 'rxjs';
import { SiteStore } from '../../core/site/site';
import { Media } from '../media/media';
import { FaceMenu } from './face-menu';
import { LanguageSwitch } from './language-switch';
import { ProfessionSwitch } from './profession-switch';
import { SearchTrigger } from '../search/search';

/**
 * The header - FRONTEND-DESIGN §3. Sticky, 56px, the paper blurred behind it, and a hairline
 * that appears once the page has scrolled - at the top there is nothing to separate from.
 *
 * Every link is a route. Work, About and Contact are the site's shape; the owner's pages marked
 * `showInHeader` follow them, and on a phone they are under the tab bar's More. Each link carries
 * the face and the language, not the whole query. Nothing here is an anchor:
 * the first mock-up linked `#work` and `#about` on one long page, and a header that says three
 * things that all mean "scroll down" is not navigation.
 *
 * The profession switch - which face of the portfolio this is - sits at the right on every
 * page. It is the site's one control, so it is never more than a glance away.
 */
@Component({
  selector: 'folio-header',
  imports: [RouterLink, RouterLinkActive, ProfessionSwitch, FaceMenu, Media, LanguageSwitch, SearchTrigger],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '[class.header--scrolled]': 'scrolled()', '[class.header--away]': 'away()', '[class.header--share]': 'onShare()' },
  template: `
    <div class="header__inner">
      <a class="header__name" routerLink="/" [queryParams]="site.carried()">
        @if (avatar(); as a) { <folio-media class="header__mark" [ref]="a" sizes="28px" crop="1 / 1" /> }
        @if (site.ownerName(); as name) {
          <span class="header__word header__word--full">{{ name }}</span>
          <span class="header__word header__word--short" aria-hidden="true">{{ firstName() }}</span>
        } @else {
          <span class="header__word">Home</span>
        }
      </a>

      <nav class="header__nav" aria-label="Site">
        <ul class="header__list">
          <li><a routerLink="/work" [queryParams]="site.carried()" routerLinkActive="header__link--active" ariaCurrentWhenActive="page">Work</a></li>
          <li><a routerLink="/about" [queryParams]="site.carried()" routerLinkActive="header__link--active" ariaCurrentWhenActive="page">About</a></li>
          <li><a routerLink="/contact" [queryParams]="site.carried()" routerLinkActive="header__link--active" ariaCurrentWhenActive="page">Contact</a></li>
          <!-- The colophon is for the engineer: in the header under that lens, in the footer for everyone. -->
          @if (site.lens() === 'Engineer') {
            <li><a routerLink="/architecture" [queryParams]="site.carried()" routerLinkActive="header__link--active" ariaCurrentWhenActive="page">How this site is built</a></li>
          }
          <!-- The owner's pages they asked to have here, in their order, after the site's own. -->
          @for (page of site.headerPages(); track page.id) {
            <li><a [routerLink]="['/', page.slug]" [queryParams]="site.carried()" routerLinkActive="header__link--active" ariaCurrentWhenActive="page" [attr.lang]="page.language">{{ page.title }}</a></li>
          }
        </ul>
      </nav>

      <folio-search-trigger class="header__search" />
      <folio-language-switch />

      <!-- Rendered in the browser only: the pill is measured from layout, and a control whose
           markup depends on a measurement cannot be claimed from the server's HTML. -->
      <folio-profession-switch class="header__faces" [short]="true" ngSkipHydration />
      <folio-face-menu class="header__face" ngSkipHydration />
    </div>
  `,
  styles: `
    /* The navigation is an island: a glass capsule floating 12px under the top edge, the page
       scrolling beneath it, its shadow deepening once there is something under it to shade.
       Not a bar across the viewport - a bar is 2012; the island is of the page's own tiles. */
    :host {
      position: sticky;
      inset-block-start: 0;
      z-index: 10;
      display: block;
      padding: var(--folio-space-3) var(--folio-space-3) 0;
      pointer-events: none;
    }

    .header__inner {
      pointer-events: auto;
      max-inline-size: calc(var(--folio-page) - 2 * var(--folio-space-4));
      margin-inline: auto;
      min-block-size: 52px;
      padding: 6px 8px 6px 14px;
      display: flex;
      align-items: center;
      gap: var(--folio-space-3);
      border: 1px solid var(--folio-border);
      border-radius: 28px;
      background: var(--folio-panel);
      backdrop-filter: var(--folio-panel-blur);
      -webkit-backdrop-filter: var(--folio-panel-blur);
      box-shadow: var(--folio-panel-edge), 0 12px 32px -20px rgba(0, 0, 0, 0.45);
      transition: box-shadow var(--folio-duration-medium) var(--folio-ease);
    }
    :host(.header--scrolled) .header__inner { box-shadow: var(--folio-panel-edge), 0 16px 40px -18px rgba(0, 0, 0, 0.6); }
    /* Reading down, the island steps out of the way; a scroll back up brings it back. */
    .header__inner { transition: box-shadow var(--folio-duration-medium) var(--folio-ease), translate var(--folio-duration-medium) var(--folio-ease), opacity var(--folio-duration-medium) var(--folio-ease); }
    :host(.header--away) .header__inner { translate: 0 calc(-100% - var(--folio-space-4)); opacity: 0; pointer-events: none; }

    @media (min-width: 768px) { .header__inner { gap: var(--folio-space-5); } }

    /* The name gives way before the links do: on a 375px screen "Onise Tsotskhalashvili" trims to
       what fits and Work · About · Contact stay whole, because they are the way onward. */
    .header__name {
      display: inline-flex;
      align-items: center;
      gap: var(--folio-space-2);
      font-family: var(--folio-font-display);
      font-size: var(--folio-step-0);
      font-weight: 600;
      text-decoration: none;
      white-space: nowrap;
      /* Basis zero: on a wrapping row the name never forces the links down, it shrinks. */
      flex: 1 1 0;
      min-inline-size: 0;
      overflow: hidden;
      text-overflow: ellipsis;
    }

    /* The owner's portrait, 28px and round, is the site's mark: an identity the backend
       holds, not a logotype drawn for the occasion. The name trims; the mark does not. */
    .header__mark { inline-size: 28px; block-size: 28px; border-radius: 50%; flex-shrink: 0; box-shadow: 0 0 0 1px var(--folio-border); }
    .header__word { min-inline-size: 0; overflow: hidden; text-overflow: ellipsis; }
    /* On a phone the surname does not fit beside three links; the first name says who this is. */
    .header__word--short { display: none; }
    @media (max-width: 479px) { .header__word--full { display: none; } .header__word--short { display: inline; } }

    /* Three words at reading size. Small capitals made the way onward look like fine print. */
    /* The links sit in the middle of the island, the name and the switch at its ends. */
    .header__nav { flex: 0 0 auto; margin-inline: auto; font-size: var(--folio-step-0); }
    .header__list { display: flex; gap: var(--folio-space-1); margin: 0; padding: 0; list-style: none; }

    /* Each link is a quiet tile the height of a touch target: muted until hovered, and the
       page you are on sits on the surface colour in ink with a short accent under the word -
       the same tile language the rest of the site uses, so the navigation is of the page and
       not a bar laid over it. */
    .header__nav a {
      position: relative;
      display: inline-flex;
      align-items: center;
      min-block-size: 44px;
      padding-inline: var(--folio-space-3);
      border-radius: var(--folio-radius-2);
      text-decoration: none;
      font-weight: 500;
      color: var(--folio-text-muted);
      transition:
        color var(--folio-duration-small) var(--folio-ease),
        background var(--folio-duration-small) var(--folio-ease);
    }
    .header__nav a::after {
      content: '';
      position: absolute;
      inset-inline: var(--folio-space-3);
      inset-block-end: 5px;
      block-size: 2px;
      border-radius: 1px;
      background: var(--folio-accent);
      transform: scaleX(0);
      transform-origin: left;
      transition: transform var(--folio-duration-medium) var(--folio-ease);
    }
    .header__nav a:hover { color: var(--folio-text); background: color-mix(in oklab, var(--folio-text) 6%, transparent); }
    .header__nav a:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .header__link--active, .header__link--active:hover { color: var(--folio-text); background: var(--folio-surface); box-shadow: inset 0 0 0 1px var(--folio-border); }
    .header__link--active::after { transform: scaleX(1); }

    /* One control, two forms: the segmented row where four words fit, the face chip where
       they do not. Never both, never a second row. On a share link the owner chose the face,
       so neither shows. */
    .header__faces { display: none; flex: 0 0 auto; }
    .header__face { display: inline-block; flex: 0 0 auto; }
    @media (min-width: 1024px) { .header__faces { display: flex; } .header__face { display: none; } }
    :host(.header--share) .header__faces, :host(.header--share) .header__face { display: none; }
    /* Under 768 the links live in the tab bar at the bottom of the screen; the island keeps
       the name and the face chip. */
    @media (max-width: 767px) { .header__nav { display: none; } .header__face { margin-inline-start: auto; } }
  `
})
export class Header {
  readonly site = inject(SiteStore);
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);

  readonly scrolled = signal(false);
  /** Scrolling down past the first screen, the island is away; any scroll up returns it. */
  readonly away = signal(false);

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((e): e is NavigationEnd => e instanceof NavigationEnd),
      map(e => e.urlAfterRedirects),
      startWith(this.router.url)
    ),
    { initialValue: this.router.url }
  );

  /** The portrait from the profile, resolved from the portfolio's media list. */
  readonly avatar = computed(() => {
    const id = this.site.portfolio()?.avatarId;
    return id ? this.site.media().get(id) ?? null : null;
  });

  /** The first word of the name, for the narrowest header. */
  readonly firstName = computed(() => (this.site.ownerName() ?? '').split(/\s+/)[0]);

  readonly onHome = computed(() => (this.url().split('?')[0] || '/') === '/');
  /** A share link has its face chosen by the owner; the switch stays away. */
  readonly onShare = computed(() => this.url().startsWith('/s/'));

  constructor() {
    // Only a browser scrolls; the server renders the top of the page, where the line is off.
    afterNextRender(() => {
      const win = this.document.defaultView;
      if (!win) return;
      let last = win.scrollY;
      const read = () => {
        const y = win.scrollY;
        this.scrolled.set(y > 8);
        if (y < 120 || y < last - 4) this.away.set(false);
        else if (y > last + 4) this.away.set(true);
        last = y;
      };
      read();
      win.addEventListener('scroll', read, { passive: true });
    });
  }
}
