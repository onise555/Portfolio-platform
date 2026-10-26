import {
  AngularNodeAppEngine,
  createNodeRequestHandler,
  isMainModule,
  writeResponseToNodeResponse,
} from '@angular/ssr/node';
import express from 'express';
import { randomBytes } from 'node:crypto';
import { join } from 'node:path';

const browserDistFolder = join(import.meta.dirname, '../browser');

const app = express();
const angularApp = new AngularNodeAppEngine();

// Which server this is. The dev server's own client opens a socket back to it and loads its
// modules from it, so the policy below allows that there and nowhere else.
const production = process.env['NODE_ENV'] === 'production';

/**
 * The site's own security headers - the page, the admin and the sign-in forms are all served
 * from here, and until now none of them carried any: the API's responses had the full set
 * (SecurityHeadersMiddleware) while the HTML that holds the admin could be framed by any other
 * site, sniffed, and named Express in every answer.
 *
 * - framing: nobody, not even this site (frame-ancestors 'none' and X-Frame-Options DENY) - a
 *   sign-in form inside somebody else's page is how a click is stolen;
 * - nosniff, a referrer cut to the origin elsewhere, the sensors and payment switched off;
 * - HSTS when the request came over https (the proxy says so in X-Forwarded-Proto).
 */
app.disable('x-powered-by');
app.use((req, res, next) => {
  res.setHeader('X-Content-Type-Options', 'nosniff');
  res.setHeader('X-Frame-Options', 'DENY');
  res.setHeader('Referrer-Policy', 'strict-origin-when-cross-origin');
  res.setHeader('Permissions-Policy', 'camera=(), microphone=(), geolocation=(), payment=(), usb=(), interest-cohort=()');
  res.setHeader('Cross-Origin-Opener-Policy', 'same-origin');
  if (overHttps(req)) res.setHeader('Strict-Transport-Security', 'max-age=63072000; includeSubDomains');
  next();
});

/**
 * The content policy for a rendered page, with this response's nonce.
 *
 * Scripts: this site's own files, and the three inline ones the page needs - the theme set before
 * paint, and Angular's two for replaying clicks made before hydration - by nonce, so no injected
 * script runs; Cloudflare's Turnstile for the contact forms. Styles stay open to inline ones: the
 * owner's theme is inlined server side and components carry style bindings, and a style cannot
 * run code. Frames: the two video players a block can embed, and Turnstile. Images from anywhere
 * over https, because a piece can show a picture by its address. Geist is served from here; Google
 * stays allowed for Noto Sans Georgian until it is too (CLAUDE.md, Next 6).
 */
function contentPolicy(nonce: string, https: boolean): string {
  const dev = production ? '' : ' ws: wss: http://localhost:* http://127.0.0.1:*';
  return [
    "default-src 'self'",
    `script-src 'self' 'nonce-${nonce}' https://challenges.cloudflare.com`,
    "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com",
    "font-src 'self' data: https://fonts.gstatic.com",
    "img-src 'self' data: blob: https:",
    "media-src 'self' blob:",
    `connect-src 'self' https://challenges.cloudflare.com${dev}`,
    'frame-src https://www.youtube-nocookie.com https://www.youtube.com https://player.vimeo.com https://challenges.cloudflare.com',
    "worker-src 'self'",
    "manifest-src 'self'",
    "frame-ancestors 'none'",
    "base-uri 'self'",
    "form-action 'self'",
    "object-src 'none'",
    // Only where the page itself came over https: on plain http it would send every file to an https that is not there.
    ...(https ? ['upgrade-insecure-requests'] : []),
  ].join('; ');
}

/**
 * The nonce into the page: where index.html holds its place (ngCspNonce on the root, which Angular
 * copies to the script that swaps the stylesheet in), and on every script that has none of its own.
 */
function withNonce(html: string, nonce: string): string {
  return html
    .replaceAll('FOLIO_CSP_NONCE', nonce)
    .replace(/<script\b(?![^>]*\bnonce=)/g, `<script nonce="${nonce}"`);
}

/** Whether the visitor's request came over https, here or at the proxy in front (X-Forwarded-Proto). */
function overHttps(req: express.Request): boolean {
  return req.secure || String(req.headers['x-forwarded-proto'] ?? '').split(',')[0].trim() === 'https';
}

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
    .then(async ([response, gone]) => {
      if (!response) return next();
      const headers = new Headers(response.headers);
      let body: BodyInit | null = response.body;
      if ((headers.get('content-type') ?? '').includes('text/html')) {
        const nonce = randomBytes(16).toString('base64');
        body = withNonce(await response.text(), nonce);
        headers.set('Content-Security-Policy', contentPolicy(nonce, overHttps(req)));
        headers.delete('content-length');
      }
      if (req.path.startsWith('/s/')) {
        headers.set('X-Robots-Tag', 'noindex, nofollow');
        headers.set('Cache-Control', 'no-store');
      }
      response = new Response(body, {
        status: gone ?? response.status,
        statusText: gone === 410 ? 'Gone' : gone === 404 ? 'Not Found' : response.statusText,
        headers,
      });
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
