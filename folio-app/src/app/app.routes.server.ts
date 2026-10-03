import { RenderMode, ServerRoute } from '@angular/ssr';

/**
 * Server-rendered per request, not prerendered at build. The pages are the API's data, which
 * changes when the owner publishes and not when the site is built; the API caches its public
 * reads for sixty seconds, so a render is cheap and never stale by more than that.
 */
export const serverRoutes: ServerRoute[] = [
  {
    // The owner's zone is behind a cookie the server render does not carry: rendered in the
    // browser only, where the session is.
    path: 'admin/**',
    renderMode: RenderMode.Client
  },
  {
    path: '**',
    renderMode: RenderMode.Server
  }
];
