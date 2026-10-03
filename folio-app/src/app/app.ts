import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterOutlet } from '@angular/router';
import { filter, map, startWith } from 'rxjs';
import { Header } from './public/shell/header';
import { Footer } from './public/shell/footer';
import { TabBar } from './public/shell/tab-bar';

/**
 * The shell: a skip link, the header, the page, the footer. The header and footer read the
 * site store; a page reads it too, and the first one to ask makes the request for all three.
 * The owner's zone (`/admin`) brings its own shell, so the public header and footer step aside
 * there - a workroom is not a page of the site.
 */
@Component({
  selector: 'app-root',
  imports: [RouterOutlet, Header, Footer, TabBar],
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

  readonly admin = computed(() => /^\/admin(\/|\?|$)/.test(this.url()));
}
