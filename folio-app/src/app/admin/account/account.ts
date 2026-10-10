import { ChangeDetectionStrategy, Component, inject, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { IdentityPanel } from './identity-panel';
import { unsavedGuard } from '../shared/unsaved';
import { AccountAccess } from './account-access';
import { PasskeysPanel } from './passkeys-panel';
import { PasswordPanel } from './password-panel';
import { PeoplePanel } from './people-panel';
import { PreferencesPanel } from './preferences-panel';
import { SessionsPanel } from './sessions-panel';
import { TwoFactorPanel } from './two-factor-panel';

import { SectionTabs } from '../shared/section-tabs';
import { AdminSession } from '../admin-session';
import { HelpersPanel } from './helpers-panel';
/**
 * Account and security, laid out as the sheet lays it out: one grid, two equal columns that read
 * across - your name and email beside the password, two-factor beside the passkeys, the sessions
 * beside deleting, then who can sign in here. Preferences and who helps on the portfolio, which
 * the sheet has no frame for, follow in the same grid. One column on a narrow screen, in that
 * order.
 *
 * The account is read once (AccountAccess) and every panel works from that answer, so the
 * screen shows one loading state and one error rather than four. Each panel saves on its own,
 * because each is its own call and a failure in one must not hold up the others. Who can sign in
 * here is for an active Administrator, read off the role.
 */
@Component({
  selector: 'folio-admin-account',
  imports: [SectionTabs, RouterLink, Icon, IdentityPanel, PasskeysPanel, TwoFactorPanel, PasswordPanel, SessionsPanel, PreferencesPanel, HelpersPanel, PeoplePanel],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../admin.css', '../shared/rows.css'],
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Account &amp; security</h1>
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
            <div class="acc">
              <folio-account-identity />
              <folio-account-password />
              <folio-account-two-factor />
              <folio-account-passkeys />
              <folio-account-sessions />
              @if (!session.helping()) {
                <section class="panel" aria-labelledby="delete-title">
                  <div class="fset__h"><h2 class="fset__t" id="delete-title">Delete this account</h2><span class="fset__a">The portfolio goes; the account stays</span></div>
                  <div class="act">
                    <div class="act__r">
                      <span class="act__t" aria-hidden="true"><folio-icon name="trash" /></span>
                      <div class="act__w"><b>Two steps, the portfolio's address in the second</b>
                        <span>Under Site settings: pieces, feedback, share links, pages and settings are removed, and a backup is offered first.</span></div>
                      <a class="button button--danger button--solid button--small" routerLink="/admin/site" fragment="delete-portfolio">Delete…</a>
                    </div>
                  </div>
                </section>
              }
              @if (access.canManageUsers()) { <folio-account-people /> }
              <folio-account-preferences />
              <!-- The owner decides who helps (docs/ROLES.md); someone who helps has their own account here and no more. -->
              @if (session.portfolio() && !session.helping()) { <folio-account-helpers /> }
            </div>
          }
        }
        @default { <p class="empty" role="status">Loading your account…</p> }
      }
    </div>
  `,
  styles: `
    /* The sheet's .two.two--eq: two equal columns reading across, each row as tall as its taller panel. */
    .acc { display: grid; gap: 16px; align-items: start; }
    @container admin-screen (min-width: 900px) { .acc { grid-template-columns: minmax(0, 1fr) minmax(0, 1fr); } }
    .acc > * { min-inline-size: 0; }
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
