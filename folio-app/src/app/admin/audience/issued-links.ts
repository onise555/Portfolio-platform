import { Injectable } from '@angular/core';

/**
 * The addresses of links made in this visit to the admin, by link id.
 *
 * A link's token is in the create response and nowhere else - the server keeps only its hash -
 * so "Open as the recipient" is possible only while the admin still holds that response. Kept in
 * memory for the visit and never stored, so a reload forgets them the way the server intends.
 */
@Injectable({ providedIn: 'root' })
export class IssuedLinks {
  private readonly urls = new Map<string, string>();

  remember(id: string, url: string): void { this.urls.set(id, url); }
  url(id: string | null | undefined): string | null { return id ? this.urls.get(id) ?? null : null; }
}
