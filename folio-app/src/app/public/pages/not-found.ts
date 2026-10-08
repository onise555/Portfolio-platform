import { isPlatformBrowser } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, PLATFORM_ID, RESPONSE_INIT, TransferState, inject, makeStateKey, signal
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Icon } from 'design';
import { PortfolioApi } from '../../core/api/portfolio-api';
import { SiteStore } from '../../core/site/site';
import { SearchState } from '../search/search';
import { TPipe } from '../copy-pipe';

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
  imports: [RouterLink, Icon, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (moving()) {
      <div class="nf nf--moving" aria-busy="true">
        <p class="folio-visually-hidden" role="status">{{ 'Following the address to where it moved' | t }}</p>
        <span class="folio-skeleton nf__sk nf__sk--title"></span>
        <span class="folio-skeleton nf__sk nf__sk--line"></span>
      </div>
    } @else {
      <section class="nf" aria-labelledby="nf-title">
        <p class="nf__code">404</p>
        <h1 class="nf__title" id="nf-title">{{ 'Nothing at this address.' | t }}</h1>
        <p class="nf__text">{{ 'It may have moved, or it was never written. Search the work, or go on from here.' | t }}</p>
        <div class="nf__actions">
          <button type="button" class="folio-button folio-button--primary" (click)="search.open.set(true)" aria-haspopup="dialog" aria-keyshortcuts="Control+K Meta+K">
            <folio-icon name="search" />{{ 'Search the work' | t }}
          </button>
        </div>
        <nav class="nf__links" [attr.aria-label]="'Onward' | t">
          <a class="folio-link" routerLink="/work" [queryParams]="site.carried()">{{ 'The work' | t }} <folio-icon name="arrow" /></a>
          <a class="folio-link" routerLink="/about" [queryParams]="site.carried()">About {{ site.ownerName() ?? 'me' }} <folio-icon name="arrow" /></a>
          <a class="folio-link" routerLink="/" [queryParams]="site.carried()">Home <folio-icon name="arrow" /></a>
        </nav>
      </section>
    }
  `,
  styles: `
    :host {
      display: block;
      max-inline-size: calc(var(--folio-page) + 2 * var(--folio-gutter));
      margin-inline: auto;
      padding: var(--folio-space-7) var(--folio-gutter) var(--folio-section);
    }
    .nf { display: grid; gap: var(--folio-space-3); justify-items: start; max-inline-size: 40rem; }
    .nf__code { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); color: var(--folio-text-faint); font-variant-numeric: tabular-nums; }
    .nf__title { margin: 0; font-size: var(--folio-step-5); line-height: 1.05; letter-spacing: -0.025em; color: var(--folio-text-title); text-wrap: balance; }
    .nf__text { margin: 0; font-size: var(--folio-step-1); line-height: 1.5; color: var(--folio-text-muted); max-inline-size: 46ch; text-wrap: pretty; }
    .nf__actions { margin-block-start: var(--folio-space-3); }
    .nf__links { display: flex; flex-wrap: wrap; gap: 0 var(--folio-space-4); margin-block-start: var(--folio-space-2); }
    .nf__links a { min-block-size: 44px; }
    .nf__sk--title { block-size: clamp(2.6rem, 6vw, 3.25rem); inline-size: min(28rem, 85%); }
    .nf__sk--line { block-size: 1.1rem; inline-size: min(22rem, 70%); }
  `
})
export class NotFound {
  readonly site = inject(SiteStore);
  readonly search = inject(SearchState);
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
