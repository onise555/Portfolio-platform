import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AccountApi } from '../account/account-api';
import { AdminSession } from '../admin-session';

/**
 * Who an account id is, in words: "You", a colleague's name, or "another account".
 *
 * Records say who made or decided something by user id. The people on the installation are
 * listed once (an administrator may read the list; anyone else is refused, and then every id
 * that is not the signed-in person's reads "another account" - true, and never a GUID).
 * Screens call `load()` from their constructor and `name(id)` from the template.
 */
@Injectable({ providedIn: 'root' })
export class PeopleNames {
  private readonly api = inject(AccountApi);
  private readonly session = inject(AdminSession);
  private readonly names = signal<ReadonlyMap<string, string>>(new Map());
  private asked: Promise<void> | null = null;

  load(): Promise<void> {
    this.asked ??= firstValueFrom(this.api.users()).then(
      users => this.names.set(new Map(users.map(u => [u.id, u.displayName || u.email]))),
      () => { /* not an administrator, or the list failed: ids read as "another account" */ }
    );
    return this.asked;
  }

  /** `withName` adds the signed-in person's own name: "You (Onise)". */
  name(id: string | null | undefined, withName = false): string {
    if (!id) return '—';
    const me = this.session.user();
    if (me && me.userId === id) return withName && me.displayName ? `You (${me.displayName})` : 'You';
    return this.names().get(id) ?? 'Another account';
  }
}
