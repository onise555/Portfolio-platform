import {
  ApplicationConfig,
  provideBrowserGlobalErrorListeners,
  provideZonelessChangeDetection
} from '@angular/core';
import { provideRouter, withInMemoryScrolling, withViewTransitions } from '@angular/router';
import { provideClientHydration, withEventReplay } from '@angular/platform-browser';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';

import { routes } from './app.routes';
import { authExpiryInterceptor } from './admin/auth/auth-interceptor';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideZonelessChangeDetection(),
    // View Transitions on navigation are the one page-level motion FRONTEND-DESIGN §12 keeps:
    // native, 240ms, and a 1ms cross-fade under reduced motion (tokens.css). Scrolling restores
    // on back and goes to the fragment when a link names one.
    provideRouter(
      routes,
      withViewTransitions({ skipInitialTransition: true }),
      withInMemoryScrolling({ scrollPositionRestoration: 'enabled', anchorScrolling: 'enabled' })
    ),
    provideClientHydration(withEventReplay()),

    // withFetch is required under SSR: the XHR backend has no server implementation.
    // The interceptor only reports a 401; the admin's session decides what it means (auth-interceptor.ts).
    provideHttpClient(withFetch(), withInterceptors([authExpiryInterceptor]))
  ]
};
