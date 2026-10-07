import { Injectable, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { Account, AccountApi } from './account-api';

/**
 * The signed-in person's own account, read once from `/users/me`, and what it allows.
 *
 * `/auth/me` answers id, name and email only, on purpose; `/users/me` answers the rest - role,
 * status, whether the authenticator app is on, whether there is a password, the preferences.
 * The account screen used to read it three times, once per panel, and decided whether to show
 * the users section by listing every user and seeing whether that was refused. Now it is read
 * here once and every panel works from the same answer; a panel that changes something (turning
 * the app on, setting a first password) patches it rather than reading again.
 *
 * Account management is for an active Administrator, which is now read off the role rather than
 * inferred from a refusal. Kept for the session, like AdminSession; `forget()` is for sign-out.
 */
@Injectable({ providedIn: 'root' })
export class AccountAccess {
  private readonly api = inject(AccountApi);
  private asking: Promise<Account | null> | null = null;

  readonly account = signal<Account | null>(null);
  readonly state = signal<'idle' | 'loading' | 'ready' | 'error'>('idle');
  readonly problem = signal<string | null>(null);
  /** How many passkeys the account holds, once the passkeys panel has read them. */
  readonly passkeyCount = signal<number | null>(null);

  /** null until the account is read; then whether the users section belongs on screen. */
  readonly canManageUsers = computed<boolean | null>(() => {
    const a = this.account();
    return a ? a.role === 'Administrator' && a.status === 'Active' : null;
  });

  /** The account, read once; `force` reads it again (after "Try again"). */
  load(force = false): Promise<Account | null> {
    if (!force && this.account()) return Promise.resolve(this.account());
    if (force) this.asking = null;
    this.asking ??= this.read();
    return this.asking;
  }

  /** Whether the person may manage accounts - for the shell, which asks before drawing Users. */
  async check(): Promise<boolean> {
    await this.load();
    return this.canManageUsers() === true;
  }

  /** What a panel just changed, without reading the whole account again. */
  patch(changes: Partial<Account>): void {
    this.account.update(a => (a ? { ...a, ...changes } : a));
  }

  forget(): void {
    this.account.set(null);
    this.state.set('idle');
    this.problem.set(null);
    this.passkeyCount.set(null);
    this.asking = null;
  }

  private async read(): Promise<Account | null> {
    this.state.set('loading');
    this.problem.set(null);
    try {
      const a = await firstValueFrom(this.api.me());
      this.account.set(a);
      this.state.set('ready');
      return a;
    } catch (e) {
      const p = e as ApiProblem;
      this.problem.set(p.code === 'network.unavailable' ? 'The server could not be reached.' : p.detail || p.title || 'Your account could not be read.');
      this.state.set('error');
      this.asking = null;
      return null;
    }
  }
}
