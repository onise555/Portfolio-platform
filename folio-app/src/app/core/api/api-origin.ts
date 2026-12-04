import { InjectionToken } from '@angular/core';

/**
 * Where the API lives, as the code that builds a request sees it: empty, on both sides.
 *
 * In the browser because the dev proxy and the production reverse proxy both put the API on the
 * same origin - which is also what lets the SameSite=Strict auth cookie work at all.
 *
 * On the server too, so that a read the render makes and the same read the browser makes after
 * hydration are one request to Angular's transfer cache, which keys a response by its URL. The
 * render used to ask an absolute internal address (`http://127.0.0.1:5133/api/...`) where the
 * browser asks `/api/...`; the keys never met, the browser read everything a second time, and
 * while it did, Home's sections stood empty - a phone saw the footer rise into view and drop
 * again (CLS 0.66). Where the render actually sends the request is the server's own backend's
 * business (`ServerApiBackend`, from `SERVER_API_ORIGIN`).
 */
export const API_ORIGIN = new InjectionToken<string>('API_ORIGIN', {
  providedIn: 'root',
  factory: () => ''
});

/**
 * The address the server render reaches the API on (`FOLIO_API_ORIGIN`): internal, never one a
 * reader can reach. Provided in app.config.server.ts; null in the browser, which has no use for it.
 */
export const SERVER_API_ORIGIN = new InjectionToken<string | null>('SERVER_API_ORIGIN', {
  providedIn: 'root',
  factory: () => null
});
