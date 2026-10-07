import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, afterNextRender, computed, effect, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterOutlet } from '@angular/router';
import { filter, map, startWith } from 'rxjs';
import { Header } from './public/shell/header';
import { Footer } from './public/shell/footer';
import { TabBar } from './public/shell/tab-bar';
import { AssistantLauncher } from './public/assistant/assistant-launcher';
import { Search } from './public/search/search';
import { PORTFOLIO_SLUG, SiteStore } from './core/site/site';
import { SeoWriter } from './core/site/seo';
import { StructuredData } from './core/site/structured-data';
import { VisitBeacon } from './core/site/visits';

/** Addresses the browser fetches itself: the API, stored files, and the machine files at the root. */
const NOT_A_PAGE = /^\/(api|media|swagger)(\/|$)|\.[a-z0-9]+$/i;

/**
 * The shell: a skip link, the header, the page, the footer. The header and footer read the
 * site store; a page reads it too, and the first one to ask makes the request for all three.
 * The owner's zone (`/admin`, and the password-reset page its email links to) brings its own
 * shell, so the public header and footer step aside there - a workroom is not a page of the site.
 *
 * Two things start here because they belong to the visit rather than to a page: the JSON-LD the
 * server render puts in the head, and - in the browser, after the first paint - the visit beacon.
 * The assistant's launcher sits beside the footer, on the site's pages only.
 *
 * And one listener: a plain link to a page of this site is followed by the router, not the
 * browser (see `follow`).
 */
@Component({
  selector: 'app-root',
  imports: [RouterOutlet, Header, Footer, TabBar, AssistantLauncher, Search],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:click)': 'follow($event)' },
  template: `
    <a class="skip" href="#main">Skip to content</a>

    @if (!admin()) {
      <folio-header />
    }

    <main id="main">
      <router-outlet />
    </main>

    @if (!admin()) {
      <folio-footer />
      <folio-tab-bar />
      <folio-assistant-launcher />
      <folio-search />
    }
  `,
  styles: `
    /* Visible only on keyboard focus. The domain enforces accessibility in the data; this is the
       same commitment at the document level. */
    .skip {
      position: absolute;
      inset-inline-start: -9999px;
      padding: var(--folio-space-2) var(--folio-space-3);
      background: var(--folio-text);
      color: var(--folio-bg);
      z-index: 20;
    }

    .skip:focus { inset-inline-start: var(--folio-space-3); inset-block-start: var(--folio-space-3); }

    main { min-block-size: 60vh; }
    /* The tab bar floats over the bottom of a phone screen; the page ends above it. */
    @media (max-width: 767px) { :host { display: block; padding-block-end: 84px; } }
  `
})
export class App {
  private readonly router = inject(Router);
  private readonly document = inject(DOCUMENT);

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((e): e is NavigationEnd => e instanceof NavigationEnd),
      map(e => e.urlAfterRedirects),
      startWith(this.router.url)
    ),
    { initialValue: this.router.url }
  );

  /** The owner's zone, and the reset page the owner reaches from an email: no public chrome. */
  readonly admin = computed(() => /^\/(admin|reset-password)(\/|\?|$)/.test(this.url()));

  /** The route without its query or fragment: what a canonical link and an alternate are built on. */
  private readonly path = computed(() => this.url().split(/[?#]/)[0] || '/');

  constructor() {
    inject(StructuredData).write(inject(PORTFOLIO_SLUG));

    // The head every page shares: the owner's settings once they arrive, then on each navigation
    // the canonical address, <html lang> and an alternate per language the page exists in.
    const site = inject(SiteStore);
    const seo = inject(SeoWriter);
    effect(() => seo.site(site.settings()));
    effect(() => {
      if (this.admin()) return;
      const page = site.pageLanguages();
      const served = page?.served ?? site.served();
      seo.language(served);
      seo.addresses(this.path(), page?.languages ?? site.languages(), served);
    });
    const beacon = inject(VisitBeacon);
    afterNextRender(() => {
      beacon.start();
      site.restoreLens();
    });
  }

  /**
   * A plain `<a href>` to a page of this site, followed by the router. The design library's
   * cards and the Orbit wheel know nothing of a router and render plain links; followed by the
   * browser, every click on one reloaded the application and dropped `?lang=`, so a reader in
   * Georgian who opened a piece landed on its English page. Through the router the language
   * guard carries the language over and nothing reloads. A `routerLink` has already handled its
   * own click; a modified click, another window, a download or another origin is the browser's.
   */
  follow(e: MouseEvent): void {
    if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
    const a = (e.target as Element | null)?.closest?.('a[href]') as HTMLAnchorElement | null;
    // An SVG <a> has an animated href object rather than a string; it is left to the browser.
    if (!a || typeof a.href !== 'string' || (a.target && a.target !== '_self') || a.hasAttribute('download')) return;
    const here = this.document.defaultView?.location;
    if (!here) return;
    const url = new URL(a.href, here.href);
    if (url.origin !== here.origin || NOT_A_PAGE.test(url.pathname)) return;
    // A fragment on this same page is the browser's to scroll to.
    if (url.pathname === here.pathname && url.search === here.search && url.hash) return;
    e.preventDefault();
    void this.router.navigateByUrl(url.pathname + url.search + url.hash);
  }
}
