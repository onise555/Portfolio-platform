import { RenderMode, ServerRoute } from '@angular/ssr';

/**
 * Server-rendered per request, not prerendered at build. The pages are the API's data, which
 * changes when the owner publishes and not when the site is built; the API caches its public
 * reads for sixty seconds, so a render is cheap and never stale by more than that.
 */
export const serverRoutes: ServerRoute[] = [
  {
    // The owner's zone is behind a cookie the server render does not carry: rendered in the
    // browser only, where the session is. `admin/**` does not match `/admin` itself, which is
    // the overview the owner lands on, so it is named on its own.
    path: 'admin',
    renderMode: RenderMode.Client
  },
  {
    path: 'admin/**',
    renderMode: RenderMode.Client
  },
  {
    // A share link is opened once per reading, and the opening is what the owner's view log
    // counts. Rendered on the server too, it was opened twice - once by the renderer, with no
    // referrer, and once by the browser - and the log showed every visit double. The page is
    // noindex and sent to one person; it loses nothing by rendering in the browser alone, and
    // the one request that records the view is the visitor's own, with their referrer.
    path: 's/**',
    renderMode: RenderMode.Client
  },
  {
    // The reset link carries a credential in its query string; rendered on the server it would
    // pass through the renderer's logs and caches. The browser alone reads it.
    path: 'reset-password',
    renderMode: RenderMode.Client
  },
  {
    // The confirmation link carries a credential too, and the page spends it on arrival.
    path: 'confirm-email',
    renderMode: RenderMode.Client
  },
  {
    // The API's /p/{portfolio}/{piece} addresses, redirected in app.routes.ts: permanent, so a
    // crawler that found one in the sitemap keeps the site's address instead.
    path: 'p/**',
    renderMode: RenderMode.Server,
    status: 301
  },
  {
    path: '**',
    renderMode: RenderMode.Server
  }
];
