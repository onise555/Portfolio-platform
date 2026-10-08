import {
  AngularNodeAppEngine,
  createNodeRequestHandler,
  isMainModule,
  writeResponseToNodeResponse,
} from '@angular/ssr/node';
import express from 'express';
import { join } from 'node:path';

const browserDistFolder = join(import.meta.dirname, '../browser');

const app = express();
const angularApp = new AngularNodeAppEngine();

/**
 * Example Express Rest API endpoints can be defined here.
 * Uncomment and define endpoints as necessary.
 *
 * Example:
 * ```ts
 * app.get('/api/{*splat}', (req, res) => {
 *   // Handle API request
 * });
 * ```
 */

/**
 * Serve static files from /browser
 */
app.use(
  express.static(browserDistFolder, {
    maxAge: '1y',
    index: false,
    redirect: false,
  }),
);

/** The API, as the server render reaches it (app.config.server.ts reads the same variable). */
const apiOrigin = (process.env['FOLIO_API_ORIGIN'] ?? 'http://127.0.0.1:5133').replace(/\/$/, '');

/**
 * A share link's page is rendered in the browser only (app.routes.server.ts), so without this a
 * revoked, expired or never-issued link answered 200 and only its page said otherwise. Before
 * the page is sent, the API's status route is asked - it records no view and is never cached -
 * and a link that is gone answers 410, one that never existed 404. The page itself is unchanged:
 * the browser still renders the same explanation. An API that cannot be reached decides nothing.
 */
async function shareStatus(path: string): Promise<404 | 410 | null> {
  const m = /^\/s\/([^/?#]+)/.exec(path);
  if (!m) return null;
  try {
    const r = await fetch(`${apiOrigin}/api/v1/public/share/${encodeURIComponent(decodeURIComponent(m[1]))}/status`,
      { signal: AbortSignal.timeout(2500), headers: { Accept: 'application/json' } });
    return r.status === 410 ? 410 : r.status === 404 ? 404 : null;
  } catch {
    return null;
  }
}

/**
 * Handle all other requests by rendering the Angular application.
 */
app.use((req, res, next) => {
  Promise.all([angularApp.handle(req), shareStatus(req.path)])
    .then(([response, gone]) => {
      if (!response) return next();
      if (req.path.startsWith('/s/')) {
        const headers = new Headers(response.headers);
        headers.set('X-Robots-Tag', 'noindex, nofollow');
        headers.set('Cache-Control', 'no-store');
        response = new Response(response.body, {
          status: gone ?? response.status,
          statusText: gone === 410 ? 'Gone' : gone === 404 ? 'Not Found' : response.statusText,
          headers,
        });
      }
      return writeResponseToNodeResponse(response, res);
    })
    .catch(next);
});

/**
 * Start the server if this module is the main entry point.
 * The server listens on the port defined by the `PORT` environment variable, or defaults to 4000.
 */
if (isMainModule(import.meta.url)) {
  const port = process.env['PORT'] || 4000;
  app.listen(port, (error) => {
    if (error) {
      throw error;
    }

    console.log(`Node Express server listening on http://localhost:${port}`);
  });
}

/**
 * Request handler used by the Angular CLI (for dev-server and during build) or Firebase Cloud Functions.
 */
export const reqHandler = createNodeRequestHandler(app);
