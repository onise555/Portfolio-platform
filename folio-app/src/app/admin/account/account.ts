import { ChangeDetectionStrategy, Component, inject, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { IdentityPanel } from './identity-panel';
import { unsavedGuard } from '../shared/unsaved';
import { AccountAccess } from './account-access';
import { PasskeysPanel } from './passkeys-panel';
import { PasswordPanel } from './password-panel';
import { PreferencesPanel } from './preferences-panel';
import { SessionsPanel } from './sessions-panel';
import { TwoFactorPanel } from './two-factor-panel';

import { SectionTabs } from '../shared/section-tabs';
import { AdminSession } from '../admin-session';
import { HelpersPanel } from './helpers-panel';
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
  imports: [SectionTabs, RouterLink, Icon, IdentityPanel, PasskeysPanel, TwoFactorPanel, PasswordPanel, SessionsPanel, PreferencesPanel, HelpersPanel],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Account &amp; security</h1>
          <p class="screen__lead">Who you are here, how you sign in, and how the admin addresses you.</p>
        </div>
      </header>
      <folio-admin-tabs />

      @switch (access.state()) {
        @case ('error') {
          <p class="note note--bad" role="alert">{{ access.problem() }}</p>
          <div class="actions"><button class="button button--quiet" type="button" (click)="access.load(true)">Try again</button></div>
        }
        @case ('ready') {
          @if (access.account()) {
            <!-- Two columns as the sheet sets them (section 18): who you are and how you prove it on the left,
                 what you sign in with on the right; one column on a narrow screen, in that order. -->
            <div class="acc">
              <div class="acc__col">
                <folio-account-identity />
                <folio-account-two-factor />
                <folio-account-sessions />
                <!-- The owner decides who helps (docs/ROLES.md); someone who helps has their own account here and no more. -->
                @if (session.portfolio() && !session.helping()) { <folio-account-helpers /> }
              </div>
              <div class="acc__col">
                <folio-account-password />
                <folio-account-passkeys />
                <folio-account-preferences />
                @if (!session.helping()) {
                <section class="panel">
                  <h2 class="panel__title">Delete this account</h2>
                  <p class="note">The portfolio and everything in it - pieces, feedback, share links, pages, settings - is deleted under Site settings, after a backup is offered. The account itself stays, so somebody can always sign in; another administrator can remove it from Users.</p>
                  <div class="actions"><a class="button button--danger button--small" routerLink="/admin/site" fragment="delete-portfolio"><folio-icon name="trash" />Delete the portfolio…</a></div>
                </section>
                }
              </div>
            </div>
          }
        }
        @default { <p class="empty">Loading your account…</p> }
      }
    </div>
  `,
  styles: `
    .acc { display: grid; gap: 16px; align-items: start; }
    @container admin-screen (min-width: 900px) { .acc { grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); } }
    .acc__col { display: grid; gap: 16px; min-inline-size: 0; }
  `
})
export class AccountScreen {
  readonly access = inject(AccountAccess);
  readonly session = inject(AdminSession);

  private readonly password = viewChild(PasswordPanel);
  private readonly preferences = viewChild(PreferencesPanel);
  private readonly identity = viewChild(IdentityPanel);
  private readonly guard = unsavedGuard(() => !!this.password()?.dirty() || !!this.preferences()?.dirty() || !!this.identity()?.dirty(), 'changes to your account');

  constructor() {
    void this.access.load();
  }

  askLeave() { return this.guard.ask(); }
}
