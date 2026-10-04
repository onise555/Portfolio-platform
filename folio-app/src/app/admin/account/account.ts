import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AdminSession } from '../admin-session';
import { AccountAccess } from './account-access';
import { PasskeysPanel } from './passkeys-panel';
import { PasswordPanel } from './password-panel';
import { PreferencesPanel } from './preferences-panel';
import { TwoFactorPanel } from './two-factor-panel';

/**
 * Account and security: the signed-in person's own ways in, and how they are addressed.
 *
 * Ordered the way the API ranks credentials - passkeys first, the authenticator app as the
 * second factor, the password last - with preferences after them. Each panel saves on its own,
 * because each is its own call and a failure in one must not hold up the others. The link to
 * the other accounts appears only for someone the API lets list them.
 */
@Component({
  selector: 'folio-admin-account',
  imports: [RouterLink, PasskeysPanel, TwoFactorPanel, PasswordPanel, PreferencesPanel],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Account &amp; security</h1>
          <p class="screen__lead">
            @if (session.user(); as u) { Signed in as {{ u.displayName || u.email }}@if (u.displayName && u.email) { <span> ({{ u.email }})</span> }. }
            How you sign in, and how the admin addresses you.
          </p>
        </div>
        @if (access.canManageUsers()) {
          <a class="button button--quiet" routerLink="/admin/account/users">Users</a>
        }
      </header>

      <folio-account-passkeys />
      <folio-account-two-factor />
      <folio-account-password />
      <folio-account-preferences />
    </div>
  `
})
export class AccountScreen {
  readonly session = inject(AdminSession);
  readonly access = inject(AccountAccess);

  constructor() {
    void this.access.check();
  }
}
