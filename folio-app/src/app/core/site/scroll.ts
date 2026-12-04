import { ViewportScroller } from '@angular/common';
import { DestroyRef, EnvironmentProviders, inject, provideEnvironmentInitializer } from '@angular/core';
import { NavigationEnd, Router, Scroll } from '@angular/router';

/**
 * Where the page stands after a navigation.
 *
 * A new page opens at its top, and the back button returns to where the reader was. A change
 * that stays on the same page - another face, the other language, a filter, the grid or the
 * list - keeps the reader where they are: the words swap in place under the hand that pressed
 * the chip, rather than the page jumping to its top and the card dropping out from under it.
 * A new page of results (`?page=`) is a new page, and opens at its top.
 *
 * The router's own restoration is off (`scrollPositionRestoration: 'disabled'`); its anchor
 * scrolling stays on and is left to it.
 */
export function provideScrollPlacement(): EnvironmentProviders {
  return provideEnvironmentInitializer(() => {
    const router = inject(Router);
    const scroller = inject(ViewportScroller);
    let last: string | null = null;

    const sub = router.events.subscribe(e => {
      if (!(e instanceof Scroll)) return;
      const nav = e.routerEvent;
      const url = nav instanceof NavigationEnd ? nav.urlAfterRedirects : nav.url;
      const place = placeOf(url);
      const before = last;
      last = place;
      // Back and forward: where the reader was.
      if (e.position) { scroller.scrollToPosition(e.position); return; }
      // A fragment: the router scrolls to it.
      if (e.anchor) return;
      if (before !== null && before === place) return;
      // The page the visit opens on, in the next frame: scrolling now, inside hydration, made the
      // browser lay out the whole page there and then, which the frame does anyway a moment later.
      if (before === null && typeof requestAnimationFrame === 'function') {
        requestAnimationFrame(() => scroller.scrollToPosition([0, 0]));
        return;
      }
      scroller.scrollToPosition([0, 0]);
    });
    inject(DestroyRef).onDestroy(() => sub.unsubscribe());
  });
}

/** The page a URL names: its path, and the page of results when it has one. */
export function placeOf(url: string): string {
  const [path, query = ''] = url.split('#')[0].split('?');
  const page = new URLSearchParams(query).get('page');
  return page && page !== '1' ? `${path}?page=${page}` : path;
}
