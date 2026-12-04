import { mergeApplicationConfig, ApplicationConfig, TransferState, inject } from '@angular/core';
import { provideServerRendering, withRoutes } from '@angular/ssr';

import { appConfig } from './app.config';
import { HttpBackend } from '@angular/common/http';
import { SERVER_API_ORIGIN } from './core/api/api-origin';
import { ServerApiBackend } from './core/api/server-backend';
import { serverRoutes } from './app.routes.server';
import { PORTFOLIO_SLUG, PORTFOLIO_SLUG_KEY, portfolioSlug } from './core/site/site';

/**
 * Declared locally instead of pulling in @types/node: this file compiles with the application's
 * tsconfig, and a single environment variable is no reason to widen its type surface.
 */
declare const process: { env: Record<string, string | undefined> } | undefined;

/**
 * 127.0.0.1 rather than localhost, and http rather than https — both deliberate.
 *
 * Node resolves `localhost` to ::1 first, while Kestrel often listens only on 127.0.0.1, so the
 * name form intermittently fails where the address form does not. And Node does not trust the
 * ASP.NET development certificate, which the browser does; going over http avoids that entirely.
 *
 * This is not a workaround. The link between the renderer and the API is internal: in production
 * both sit behind one reverse proxy and speak http inside it, with TLS terminating at the edge.
 */
const serverConfig: ApplicationConfig = {
  providers: [
    // The server routes decide what renders where; without them every route renders on the
    // server, the owner's zone included, where there is no session cookie to find.
    provideServerRendering(withRoutes(serverRoutes)),
    // Requests stay relative, as in the browser, so the transfer cache matches them; the backend
    // sends each to the internal address (server-backend.ts). After withFetch's, so it wins.
    { provide: SERVER_API_ORIGIN, useValue: process?.env['FOLIO_API_ORIGIN'] ?? 'http://127.0.0.1:5133' },
    // Which portfolio this site process shows (site.ts), passed on to the browser with the page.
    { provide: PORTFOLIO_SLUG, useFactory: () => {
      const slug = portfolioSlug(process?.env['FOLIO_PORTFOLIO']);
      inject(TransferState).set(PORTFOLIO_SLUG_KEY, slug);
      return slug;
    } },
    ServerApiBackend,
    { provide: HttpBackend, useExisting: ServerApiBackend }
  ]
};

export const config = mergeApplicationConfig(appConfig, serverConfig);
