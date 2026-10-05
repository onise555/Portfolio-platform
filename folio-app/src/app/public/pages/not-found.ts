import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, PLATFORM_ID, RESPONSE_INIT, TransferState, inject, makeStateKey, signal
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Icon } from 'design';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { SiteStore } from '../../core/site/site';

/** How many redirects one miss may follow before it is admitted as a miss. */
const MAX_HOPS = 3;

/**
 * Not here - but first, FRONTEND-DESIGN §15's question: did the owner say where this address
 * went? An old address from a previous site, a printed card, a talk slide; the owner's redirects
 * answer it, and only a miss that none of them names is admitted as one.
 *
 * Under the server render the answer is a real redirect. The page navigates, and the SSR engine,
 * seeing the render end at another address than it began, answers with that address in Location
 * and the redirect's own status - 301 is cached by browsers, 302 is not, which is why the owner
 * chooses. A miss with no redirect answers 404, so a crawler drops the address rather than
 * indexing a page that says it is not there. The server records that it asked, and the browser,
 * hydrating the same miss, does not ask again: the resolve counts a hit, and a hit is a person.
 * A miss reached by navigating inside the site asks from the browser and replaces the address.
 * A loop, or a chain longer than three, is admitted as a miss at the address the reader asked for.
 */
@Component({
  selector: 'folio-not-found',
  imports: [RouterLink, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (moving()) {
      <p class="nf__text" role="status">Following the address to where it moved…</p>
    } @else {
      <h1 class="nf__title">Nothing at this address.</h1>
      <p class="nf__text">It may have moved, or it is not written yet.</p>
      <nav class="nf__links" aria-label="Onward">
        <a routerLink="/work">The work <folio-icon name="arrow" /></a>
        <a routerLink="/about">About {{ site.portfolio()?.fullName ?? '' }} <folio-icon name="arrow" /></a>
        <a routerLink="/">Home <folio-icon name="arrow" /></a>
      </nav>
    }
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
  private readonly api = inject(PortfolioApi);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly state = inject(TransferState);
  /** Present only under the server render: the status and headers the response will carry. */
  private readonly response = inject(RESPONSE_INIT, { optional: true });
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));

  /** Set while a redirect is being followed, so the miss is never shown for an address that moved. */
  readonly moving = signal(false);

  constructor() {
    // Every miss is this one route, so a redirect from one miss to another keeps this component
    // and changes only its address: each address it lands on is asked about, not just the first.
    this.route.url.pipe(takeUntilDestroyed()).subscribe(segments => this.arrive('/' + segments.map(s => s.path).join('/')));
  }

  private arrive(path: string): void {
    this.moving.set(false);
    if (this.response) this.response.status = 404;

    const extras = this.router.getCurrentNavigation()?.extras.state ?? {};
    const chain = (extras['redirectChain'] as string[] | undefined) ?? [];
    const asked = makeStateKey<boolean>(`folio.redirect-asked:${path}`);

    if (extras['redirectAdmitted']) {
      // Brought back from a loop to be admitted as a miss; the browser hydrating it must not
      // set off round the loop again.
      if (!this.browser) this.state.set(asked, true);
      return;
    }
    if (this.browser && this.state.hasKey(asked)) {
      // The server asked already and found nothing; asking again would only count a second miss.
      this.state.remove(asked);
      return;
    }

    this.api.resolveRedirect(this.site.slug, path).subscribe({
      next: r => {
        const been = [...chain, path];
        // Two redirects can point at each other - each is valid alone - and a chain can run on.
        // Either way the reader is taken back to where they started and told it is not here:
        // under the server render that is a 404 at the address they asked for, not a redirect
        // the browser would follow round the loop request after request.
        if (been.includes(r.toPath.toLowerCase()) || been.length > MAX_HOPS) {
          if (been[0] !== path) this.go(been[0], { redirectAdmitted: true });
          else if (!this.browser) this.state.set(asked, true);
          return;
        }
        this.moving.set(true);
        if (this.response) this.response.status = r.statusCode;
        this.go(r.toPath, { redirectChain: been });
      },
      error: () => {
        if (!this.browser) this.state.set(asked, true);
      }
    });
  }

  /** The reader's query string goes on with them - a campaign tag on a printed link included. */
  private go(path: string, state: Record<string, unknown>): void {
    const { queryParams, fragment } = this.route.snapshot;
    const to = this.router.createUrlTree([path], { queryParams, fragment: fragment ?? undefined });
    void this.router.navigateByUrl(to, { replaceUrl: true, state });
  }
}
