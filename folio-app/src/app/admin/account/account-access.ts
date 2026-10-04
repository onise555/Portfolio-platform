import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AccountApi } from './account-api';

/**
 * Whether the signed-in person may manage accounts.
 *
 * The API does not tell a client its own role - `/auth/me` answers id, name and email only, on
 * purpose - and account management is for an active Administrator. So the question is asked the
 * one way the API answers it: by listing users once. A list means yes; `user.forbidden` (403)
 * means no and the users section is not shown at all. Anything else - the network, a 500 - is
 * "unknown", and the section stays hidden rather than offering something that will be refused.
 *
 * Kept for the session, like AdminSession; `forget()` is for sign-out.
 */
@Injectable({ providedIn: 'root' })
export class AccountAccess {
  private readonly api = inject(AccountApi);
  private asking: Promise<boolean> | null = null;

  /** null until asked; then whether the users section belongs on screen. */
  readonly canManageUsers = signal<boolean | null>(null);

  check(): Promise<boolean> {
    if (this.canManageUsers() !== null) return Promise.resolve(this.canManageUsers() as boolean);
    this.asking ??= firstValueFrom(this.api.users()).then(
      () => { this.canManageUsers.set(true); return true; },
      (e: ApiProblem) => {
        const no = e.status === 403 || e.code === 'user.forbidden' || e.code === 'user.suspended';
        if (no) this.canManageUsers.set(false);
        this.asking = null;
        return false;
      }
    );
    return this.asking;
  }

  forget(): void {
    this.canManageUsers.set(null);
    this.asking = null;
  }
}
