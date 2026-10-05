import { ChangeDetectionStrategy, Component, afterNextRender, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterOutlet } from '@angular/router';
import { filter, map, startWith } from 'rxjs';
import { Header } from './public/shell/header';
import { Footer } from './public/shell/footer';
import { TabBar } from './public/shell/tab-bar';
import { AssistantLauncher } from './public/assistant/assistant-launcher';
import { PORTFOLIO_SLUG } from './core/site/site';
import { StructuredData } from './core/site/structured-data';
import { VisitBeacon } from './core/site/visits';

/**
 * The shell: a skip link, the header, the page, the footer. The header and footer read the
 * site store; a page reads it too, and the first one to ask makes the request for all three.
 * The owner's zone (`/admin`, and the password-reset page its email links to) brings its own
 * shell, so the public header and footer step aside there - a workroom is not a page of the site.
 *
 * Two things start here because they belong to the visit rather than to a page: the JSON-LD the
 * server render puts in the head, and - in the browser, after the first paint - the visit beacon.
 * The assistant's launcher sits beside the footer, on the site's pages only.
 */
@Component({
  selector: 'app-root',
  imports: [RouterOutlet, Header, Footer, TabBar, AssistantLauncher],
  changeDetection: ChangeDetectionStrategy.OnPush,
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

  constructor() {
    inject(StructuredData).write(inject(PORTFOLIO_SLUG));
    const beacon = inject(VisitBeacon);
    afterNextRender(() => beacon.start());
  }
}
