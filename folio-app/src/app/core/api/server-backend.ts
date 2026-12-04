import { Injectable, inject } from '@angular/core';
import { PlatformLocation } from '@angular/common';
import { FetchBackend, HttpBackend, HttpEvent, HttpRequest, HttpResponse } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { SERVER_API_ORIGIN } from './api-origin';

/** Public reads: the portfolio, its work, pages and theme - the same bytes for every reader. */
const PUBLIC_READ = /^\/api\/v1\/(public|themes)\//;

/**
 * The server render's way to the API. Registered in app.config.server.ts only.
 *
 * A request is built relative (`/api/...`), as in the browser, so the transfer cache keys the
 * render's read and the browser's by the same URL. Angular's server platform then makes it
 * absolute against the page's own address - a reader's origin, which on this side would mean the
 * render calling itself through the proxy - so here, the last step before the network, an `/api/`
 * request on the page's own origin is sent to the internal address instead.
 *
 * And one header, on public reads only. The API marks them `no-cache` so that a browser asks again
 * (with its ETag) and an owner who saved sees the change at once; since Angular 20.3.35 the
 * transfer cache refuses anything so marked, and the browser read every one of them twice. What a
 * render puts in the page's state is the page's own content - the same that went into the HTML -
 * so `no-cache` is taken off before the cache looks. `no-store`, `private` or a cookie being set
 * still keep a response out, as Angular intends.
 */
@Injectable()
export class ServerApiBackend implements HttpBackend {
  private readonly fetch = inject(FetchBackend);
  private readonly origin = (inject(SERVER_API_ORIGIN) ?? 'http://127.0.0.1:5133').replace(/\/$/, '');
  private readonly location = inject(PlatformLocation);

  handle(req: HttpRequest<unknown>): Observable<HttpEvent<unknown>> {
    const path = this.ownPath(req.url);
    if (path === null || !path.startsWith('/api/')) return this.fetch.handle(req);
    const sent = this.fetch.handle(req.clone({ url: this.origin + path }));
    if (req.method !== 'GET' || !PUBLIC_READ.test(path)) return sent;
    return sent.pipe(map(event => (event instanceof HttpResponse ? shareable(event) : event)));
  }

  /** The path and query of a URL on the page's own origin (or already relative); null for any other. */
  private ownPath(url: string): string | null {
    if (url.startsWith('/') && !url.startsWith('//')) return url;
    let parsed: URL;
    try {
      parsed = new URL(url);
    } catch {
      return null;
    }
    const { protocol, hostname, port } = this.location;
    const own = `${protocol}//${hostname}${port ? `:${port}` : ''}`;
    return parsed.origin === new URL(own).origin ? parsed.pathname + parsed.search : null;
  }
}

/** The response with `no-cache` taken off, unless something says it belongs to one reader only. */
function shareable(response: HttpResponse<unknown>): HttpResponse<unknown> {
  const control = response.headers.get('cache-control');
  if (!control || response.headers.has('set-cookie')) return response;
  const directives = control.split(',').map(d => d.split('=', 1)[0].trim().toLowerCase());
  if (directives.some(d => d === 'no-store' || d === 'private')) return response;
  return response.clone({ headers: response.headers.delete('cache-control') });
}
