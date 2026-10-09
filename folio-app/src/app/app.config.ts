import {
  ApplicationConfig,
  inject,
  provideBrowserGlobalErrorListeners,
  provideZonelessChangeDetection
} from '@angular/core';
import { DOCUMENT } from '@angular/common';
import { ActivatedRouteSnapshot, provideRouter, withInMemoryScrolling, withViewTransitions } from '@angular/router';
import { provideClientHydration, withEventReplay } from '@angular/platform-browser';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';

import { routes } from './app.routes';
import { authExpiryInterceptor } from './admin/auth/auth-interceptor';
import { placeOf, provideScrollPlacement } from './core/site/scroll';

/** The page a route tree stands for, as `placeOf` reads a URL: its path, and its page of results. */
function placeOfTree(root: ActivatedRouteSnapshot): string {
  const parts: string[] = [];
  for (let s: ActivatedRouteSnapshot | null = root; s; s = s.firstChild) parts.push(...s.url.map(u => u.path));
  const page = root.queryParamMap.get('page');
  return placeOf('/' + parts.join('/') + (page ? `?page=${page}` : ''));
}

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideZonelessChangeDetection(),
    // View Transitions on navigation are the one page-level motion FRONTEND-DESIGN §12 keeps:
    // native, 240ms, and a 1ms cross-fade under reduced motion (tokens.css). A change that stays
    // on the page - a face, the language, a filter - is marked `vt-in-place` for its length: the
    // words cross-fade where they stand, nothing rises. Where the page stands afterwards is
    // provideScrollPlacement's; the router still goes to a fragment when a link names one.
    provideRouter(
      routes,
      withViewTransitions({
        skipInitialTransition: true,
        onViewTransitionCreated: ({ transition, from, to }) => {
          if (placeOfTree(from) !== placeOfTree(to)) return;
          const root = inject(DOCUMENT).documentElement;
          root.classList.add('vt-in-place');
          transition.finished.finally(() => root.classList.remove('vt-in-place'));
        }
      }),
      withInMemoryScrolling({ scrollPositionRestoration: 'disabled', anchorScrolling: 'enabled' })
    ),
    provideScrollPlacement(),
    provideClientHydration(withEventReplay()),

    // withFetch is required under SSR: the XHR backend has no server implementation.
    // The interceptor only reports a 401; the admin's session decides what it means (auth-interceptor.ts).
    provideHttpClient(withFetch(), withInterceptors([authExpiryInterceptor]))
  ]
};
