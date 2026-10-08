import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { unsavedGuard } from '../shared/unsaved';
import { AccountAccess } from './account-access';
import { PasskeysPanel } from './passkeys-panel';
import { PasswordPanel } from './password-panel';
import { PreferencesPanel } from './preferences-panel';
import { SessionsPanel } from './sessions-panel';
import { TwoFactorPanel } from './two-factor-panel';
import { roleAbout, roleLabel, statusLabel } from './roles';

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
  imports: [DatePipe, RouterLink, PasskeysPanel, TwoFactorPanel, PasswordPanel, SessionsPanel, PreferencesPanel],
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

      @switch (access.state()) {
        @case ('error') {
          <p class="note note--bad" role="alert">{{ access.problem() }}</p>
          <div class="actions"><button class="button button--quiet" type="button" (click)="access.load(true)">Try again</button></div>
        }
        @case ('ready') {
          @if (access.account(); as a) {
            <section class="panel">
              <h2 class="panel__title">Your name &amp; email</h2>
              <dl class="facts">
                <dt>Name</dt><dd>{{ a.displayName }}</dd>
                <dt>Email</dt><dd>{{ a.email }}</dd>
                <dt>Role</dt><dd>{{ role(a.role) }} <span class="note">- {{ about(a.role) }}</span></dd>
                <dt>Status</dt><dd>{{ status(a.status) }}</dd>
                <dt>Registered</dt><dd>{{ a.registeredAt | date: 'd MMM yyyy' }}</dd>
                <dt>Last sign-in</dt><dd>{{ a.lastSignInAt ? (a.lastSignInAt | date: 'd MMM yyyy, HH:mm') : 'This is the first' }}</dd>
              </dl>
              <p class="field__help">
                @if (access.canManageUsers()) { Your name is changed on <a routerLink="/admin/account/users">Users</a>, like anyone else's. }
                @else { An administrator can change your name. }
                The email you sign in with cannot be changed yet.
              </p>
            </section>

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
  styles: `
    .facts { display: grid; grid-template-columns: max-content minmax(0, 1fr); gap: var(--folio-space-1) var(--folio-space-4); margin: 0; font-size: var(--folio-step--1); }
    .facts dt { color: var(--folio-text-muted); }
    .facts dd { margin: 0; overflow-wrap: anywhere; }
  `
})
export class AccountScreen {
  readonly access = inject(AccountAccess);

  private readonly password = viewChild(PasswordPanel);
  private readonly preferences = viewChild(PreferencesPanel);
  private readonly guard = unsavedGuard(() => !!this.password()?.dirty() || !!this.preferences()?.dirty(), 'changes to your account');

  readonly role = roleLabel;
  readonly about = roleAbout;
  readonly status = statusLabel;

  constructor() {
    void this.access.load();
  }

  askLeave() { return this.guard.ask(); }
}
