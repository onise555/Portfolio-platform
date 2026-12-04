import { DOCUMENT, isPlatformServer } from '@angular/common';
import { Injectable, PLATFORM_ID, REQUEST, inject } from '@angular/core';
import { SERVER_API_ORIGIN } from '../api/api-origin';
import { PortfolioApi } from '../api/portfolio-api';

/**
 * The schema.org graph in the head, as JSON-LD, written by the server render so the first HTML a
 * crawler reads already says who the person is and what the work is (SPEC §10). The browser
 * never writes it: the head the server sent stays, and a client-side navigation changes nothing
 * the graph describes.
 *
 * One swap on the way in. The API names every URL in the graph by the origin it was asked on,
 * and the render asks it on an internal address (`FOLIO_API_ORIGIN`) that no reader can reach -
 * so that origin is replaced by the one the reader's request came in on. `<` is escaped, which
 * is the one character that could end the script element early.
 */
@Injectable({ providedIn: 'root' })
export class StructuredData {
  private readonly document = inject(DOCUMENT);
  private readonly api = inject(PortfolioApi);
  private readonly origin = (inject(SERVER_API_ORIGIN) ?? '').replace(/\/$/, '');
  private readonly request = inject(REQUEST, { optional: true });
  private readonly server = isPlatformServer(inject(PLATFORM_ID));

  write(slug: string): void {
    if (!this.server) return;
    // A graph that could not be read is a head without one, not a page that fails.
    this.api.structuredData(slug).subscribe({ next: text => this.insert(text), error: () => undefined });
  }

  private insert(text: string): void {
    let json: string;
    try {
      const site = this.request ? new URL(this.request.url).origin : null;
      const swapped = site && this.origin ? text.split(this.origin).join(site) : text;
      json = JSON.stringify(JSON.parse(swapped)).replace(/</g, '\\u003c');
    } catch {
      return;
    }

    const head = this.document.head;
    head.querySelector('script[data-folio="structured-data"]')?.remove();
    const script = this.document.createElement('script');
    script.setAttribute('type', 'application/ld+json');
    script.setAttribute('data-folio', 'structured-data');
    script.textContent = json;
    head.appendChild(script);
  }
}
