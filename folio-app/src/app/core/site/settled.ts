import { isPlatformBrowser } from '@angular/common';
import { Injectable, PLATFORM_ID, inject, signal } from '@angular/core';
import { NavigationCancel, NavigationEnd, NavigationError, Router } from '@angular/router';
import { first } from 'rxjs';

/**
 * The page the visit opened on is in place and the browser has a moment: what the parts of the
 * shell no reader reaches first - the footer and the assistant's launcher - wait for before they
 * hydrate (`@defer (hydrate when settled())` in app.ts).
 *
 * Not `hydrate on idle`: the browser is idle while the page's own code is still downloading, and
 * Angular, once it has hydrated a block, removes every server-drawn view nothing has claimed yet -
 * the page itself among them, which then came back drawn from nothing (About and Home on a phone:
 * CLS 0.66). The first navigation's end is when the page has claimed its view. The server never
 * settles; it draws these blocks whole, as it always did.
 */
@Injectable({ providedIn: 'root' })
export class PageSettled {
  readonly done = signal(false);

  constructor() {
    if (!isPlatformBrowser(inject(PLATFORM_ID))) return;
    inject(Router).events
      .pipe(first(e => e instanceof NavigationEnd || e instanceof NavigationCancel || e instanceof NavigationError))
      .subscribe(() => {
        const settle = () => this.done.set(true);
        if (typeof requestIdleCallback === 'function') requestIdleCallback(settle, { timeout: 3000 });
        else setTimeout(settle, 200);
      });
  }
}
