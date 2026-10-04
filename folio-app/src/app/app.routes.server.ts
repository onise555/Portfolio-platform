import { RenderMode, ServerRoute } from '@angular/ssr';

/**
 * Server-rendered per request, not prerendered at build. The pages are the API's data, which
 * changes when the owner publishes and not when the site is built; the API caches its public
 * reads for sixty seconds, so a render is cheap and never stale by more than that.
 */
export const serverRoutes: ServerRoute[] = [
  // Parameterised routes are named one by one: the builder treats a route it cannot match to an
  // entry as one to prerender, and a route with a parameter cannot be prerendered without a list
  // of its values - the wildcard below does not reach them.
  { path: 'work/:slug', renderMode: RenderMode.Server },
  { path: 's/:token', renderMode: RenderMode.Server },
  { path: 's/:token/work/:slug', renderMode: RenderMode.Server },
  { path: 'admin/work/:id', renderMode: RenderMode.Client },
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
