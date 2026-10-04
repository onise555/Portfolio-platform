import { mergeApplicationConfig, ApplicationConfig } from '@angular/core';
import { provideServerRendering, withRoutes } from '@angular/ssr';

import { appConfig } from './app.config';
import { API_ORIGIN } from './core/api/api-origin';
import { serverRoutes } from './app.routes.server';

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
    // The server routes were written and never handed over: without `withRoutes` every route
    // defaulted to prerendering, which a parameterised route cannot do, so the build failed and
    // the admin was rendered on the server it is meant to stay off.
    provideServerRendering(withRoutes(serverRoutes)),
    { provide: API_ORIGIN, useValue: process?.env['FOLIO_API_ORIGIN'] ?? 'http://127.0.0.1:5133' }
  ]
};

export const config = mergeApplicationConfig(appConfig, serverConfig);
