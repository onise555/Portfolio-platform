import { ChangeDetectionStrategy, Component, inject, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IdentityPanel } from './identity-panel';
import { unsavedGuard } from '../shared/unsaved';
import { AccountAccess } from './account-access';
import { PasskeysPanel } from './passkeys-panel';
import { PasswordPanel } from './password-panel';
import { PreferencesPanel } from './preferences-panel';
import { SessionsPanel } from './sessions-panel';
import { TwoFactorPanel } from './two-factor-panel';

import { SectionTabs } from '../shared/section-tabs';
/**
 * Account and security: who you are here, your own ways in, and how you are addressed.
 *
 * The account is read once (AccountAccess) and every panel works from that answer, so the
 * screen shows one loading state and one error rather than four. Ordered the way the API ranks
 * credentials - passkeys first, the authenticator app as the second factor, the password last -
 * with preferences after them. Each panel saves on its own, because each is its own call and a
 * failure in one must not hold up the others. The link to the other accounts appears for an
 * active Administrator, read off the role.
 */
@Component({
  selector: 'folio-admin-account',
  imports: [SectionTabs, RouterLink, IdentityPanel, PasskeysPanel, TwoFactorPanel, PasswordPanel, SessionsPanel, PreferencesPanel],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Account &amp; security</h1>
          <p class="screen__lead">Who you are here, how you sign in, and how the admin addresses you.</p>
        </div>
        @if (access.canManageUsers()) {
          <a class="button button--quiet" routerLink="/admin/account/users">Users</a>
        }
      </header>
      <folio-admin-tabs />

      @switch (access.state()) {
        @case ('error') {
          <p class="note note--bad" role="alert">{{ access.problem() }}</p>
          <div class="actions"><button class="button button--quiet" type="button" (click)="access.load(true)">Try again</button></div>
        }
        @case ('ready') {
          @if (access.account()) {
            <folio-account-identity />

            <folio-account-passkeys />
            <folio-account-two-factor />
            <folio-account-password />
            <folio-account-sessions />
            <folio-account-preferences />
          }
        }
        @default { <p class="empty">Loading your account…</p> }
      }
    </div>
  `,
})
export class AccountScreen {
  readonly access = inject(AccountAccess);

  private readonly password = viewChild(PasswordPanel);
  private readonly preferences = viewChild(PreferencesPanel);
  private readonly identity = viewChild(IdentityPanel);
  private readonly guard = unsavedGuard(() => !!this.password()?.dirty() || !!this.preferences()?.dirty() || !!this.identity()?.dirty(), 'changes to your account');

  constructor() {
    void this.access.load();
  }

  askLeave() { return this.guard.ask(); }
}
