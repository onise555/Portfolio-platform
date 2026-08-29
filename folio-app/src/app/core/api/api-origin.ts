import { InjectionToken } from '@angular/core';

/**
 * Where the API lives.
 *
 * Empty in the browser, because the dev proxy and the production reverse proxy both put the API
 * on the same origin — which is also what lets the SameSite=Strict auth cookie work at all.
 *
 * On the server there is no origin to be relative to: a server-side render calling `/api/...`
 * would fail with "Invalid URL". So SSR provides an absolute one.
 */
export const API_ORIGIN = new InjectionToken<string>('API_ORIGIN', {
  providedIn: 'root',
  factory: () => ''
});
