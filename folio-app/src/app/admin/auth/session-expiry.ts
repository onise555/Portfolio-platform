import { Injectable } from '@angular/core';

/**
 * The one line between the HTTP layer and the admin's session.
 *
 * The interceptor that notices a 401 is registered for the whole app, and the session it has to
 * end lives in the admin's lazy chunk. Importing AdminSession from the interceptor would pull the
 * admin's API client into every visitor's first download, so the two meet here instead: the
 * session registers what "expired" means when it is created, and the interceptor only reports.
 * Before the admin has been opened nothing is registered, and a 401 means nothing to anyone.
 */
@Injectable({ providedIn: 'root' })
export class SessionExpiry {
  private handler: (() => void) | null = null;

  register(handler: () => void): void {
    this.handler = handler;
  }

  notify(): void {
    this.handler?.();
  }
}
