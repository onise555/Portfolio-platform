import { Injectable, signal } from '@angular/core';

/**
 * The last part of the top bar's path on a detail screen: the piece, the message, the link by
 * its own name ("Work / Relay"), where the route only knows a generic title ("Edit piece").
 * A detail screen sets it once it has read its item; the shell clears it on every navigation,
 * so a name never outlives its screen.
 */
@Injectable({ providedIn: 'root' })
export class AdminCrumb {
  readonly label = signal<string | null>(null);

  set(label: string | null | undefined): void {
    const text = label?.trim();
    this.label.set(text ? text : null);
  }
}
