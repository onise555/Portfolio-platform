import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { TOO_MANY } from '../auth/auth-api';
import { PasswordField } from '../auth/password-field';
import { AccountAccess } from './account-access';
import { AccountApi } from './account-api';
import { roleAbout, roleLabel } from './roles';

/**
 * Your name and the address you sign in with, as the sheet draws them: the name in a field with
 * Save under it, the address in a box with how it stands ("Verified") and Change… beside it.
 *
 * The name is yours to change (`PUT /users/me`). The address changes the way the sheet says it
 * does - "a change is confirmed from the new address": the current password asks
 * (`PUT /users/me/email`), a link goes to the new address, and the account moves only when it is
 * opened. Until then the box says which address it is waiting for, and the move can be sent again
 * or taken back (`DELETE /users/me/email/pending`). An address nothing has answered at yet offers a
 * link of its own (`POST /users/me/email/confirmation`); "Verified" means a link sent to it was
 * opened, or a reset sent to it was completed.
 *
 * The role is not yours to give yourself, so it is a line under the form, with who gives it.
 */
@Component({
  selector: 'folio-account-identity',
  imports: [DatePipe, RouterLink, PasswordField],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../admin.css', '../shared/rows.css'],
  template: `
    @if (access.account(); as a) {
      <section class="panel" aria-labelledby="identity-title">
        <div class="fset__h"><h2 class="fset__t" id="identity-title">Your name &amp; email</h2></div>

        <form class="id__form" (submit)="$event.preventDefault(); saveName()">
          <label class="field"><span class="field__label">Name</span>
            <input class="input" type="text" autocomplete="name" maxlength="80" [value]="name()" (input)="name.set(asInput($event).value)" /></label>

          <div class="field">
            <span class="field__label" id="email-label">Email <em>a change is confirmed from the new address</em></span>
            <div class="pick" aria-labelledby="email-label">
              <div><b>{{ a.email }}</b><span [class.pick__ok]="!!a.emailConfirmedAt">{{ a.emailConfirmedAt ? 'Verified' : 'Not confirmed yet' }}</span></div>
              @if (a.hasPassword && open() !== 'email') {
                <button class="button button--quiet button--small" type="button" (click)="edit()" [disabled]="busy()">Change…</button>
              }
            </div>
            @if (a.pendingEmail === a.email) {
              <p class="field__help" role="status">A confirmation link is waiting at this address; it works for a day.
                <button class="link-button" type="button" (click)="confirmOwn()" [disabled]="busy()">Send it again</button></p>
            } @else if (a.pendingEmail; as p) {
              <p class="field__help" role="status">Waiting for <strong>{{ p }}</strong> to confirm: the link sent there works for a day. Until it is opened you sign in with {{ a.email }}.
                <span class="id__links">
                  <button class="link-button" type="button" (click)="edit(p)" [disabled]="busy()">Send it again</button>
                  <button class="link-button" type="button" (click)="cancelMove()" [disabled]="busy()">Keep {{ a.email }}</button>
                </span>
              </p>
            } @else if (!a.emailConfirmedAt && open() !== 'email') {
              <p class="field__help">Nothing has answered at this address yet, and a reset link would go there.
                <button class="link-button" type="button" (click)="confirmOwn()" [disabled]="busy()">Send a confirmation link</button></p>
            }
            @if (!a.hasPassword) {
              <p class="field__help">This account signs in with passkeys only. Set a password below to change the address; it is what proves the change is yours.</p>
            }
          </div>

          @if (open() !== 'email') {
            <div class="actions">
              <button class="button button--quiet button--small" type="submit" [disabled]="busy() || !nameReady()">{{ busy() && saving() === 'name' ? 'Saving…' : 'Save' }}</button>
            </div>
          }
        </form>

        @if (open() === 'email') {
          <form class="id__move" (submit)="$event.preventDefault(); sendMove()">
            <label class="field"><span class="field__label">New address <em>the link goes there</em></span>
              <input class="input" type="email" autocomplete="email" autofocus [value]="email()" (input)="email.set(asInput($event).value)" /></label>
            <label class="field"><span class="field__label">Your current password</span>
              <folio-password-field><input class="input" type="password" autocomplete="current-password" [value]="password()" (input)="password.set(asInput($event).value)" /></folio-password-field></label>
            <p class="field__help">The account moves when the link is opened; every other browser is signed out then, and {{ a.email }} is told.</p>
            <div class="actions">
              <button class="button button--small" type="submit" [disabled]="busy() || !emailReady(a.email)">{{ busy() ? 'Sending…' : 'Send the link' }}</button>
              <button class="button button--quiet button--small" type="button" (click)="close()" [disabled]="busy()">Cancel</button>
            </div>
          </form>
        }

        @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" [attr.role]="n.bad ? 'alert' : 'status'">{{ n.text }}</p> }

        <p class="field__help id__role">{{ role(a.role) }} - {{ about(a.role) }}.
          @if (access.canManageUsers()) { Roles are given on <a routerLink="/admin/account/users">Users</a>. } @else { An administrator gives roles. }
          @if (a.lastSignInAt) { <span class="id__last">Last sign-in {{ a.lastSignInAt | date: 'd MMM yyyy, HH:mm' }}.</span> }
        </p>
      </section>
    }
  `,
  styles: `
    .id__form, .id__move { display: grid; gap: 14px; min-inline-size: 0; }
    .id__move { padding: 16px; border: 1px solid var(--folio-border); border-radius: 12px; background: var(--folio-raised); }
    .id__form .actions, .id__move .actions { justify-content: flex-start; }
    .id__links { display: inline-flex; flex-wrap: wrap; gap: 4px 14px; margin-inline-start: 6px; }
    .id__role { padding-block-start: 2px; }
    .id__last { white-space: nowrap; }
    /* The sheet's .pick: the address on the page's ground, how it stands under it, Change… inside. */
    .pick { display: flex; align-items: center; gap: 10px; min-block-size: 48px; padding: 5px 6px 5px 14px; border: 1px solid var(--folio-border); border-radius: 10px; background: var(--folio-bg); min-inline-size: 0; }
    .pick > div { flex: 1; min-inline-size: 0; }
    .pick b { display: block; font-size: 14px; font-weight: 600; line-height: 1.3; color: var(--folio-text-title); overflow-wrap: anywhere; }
    .pick span { display: block; font-size: 12px; line-height: 1.4; color: var(--folio-text-faint); }
    .pick span.pick__ok { color: var(--admin-ok); }
    .pick .button--small { flex: none; }
    .link-button { display: inline-flex; align-items: center; min-block-size: 24px; padding: 0; border: 0; background: none; font: inherit; font-weight: 600; color: var(--folio-text-title); text-decoration: underline; text-underline-offset: 2px; cursor: pointer; }
    .link-button:hover:not(:disabled) { color: var(--folio-accent); }
    .link-button:disabled { opacity: 0.5; cursor: not-allowed; }
    .link-button:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; border-radius: 4px; }
  `
})
export class IdentityPanel {
  private readonly api = inject(AccountApi);
  private readonly session = inject(AdminSession);
  readonly access = inject(AccountAccess);

  readonly role = roleLabel;
  readonly about = roleAbout;

  readonly open = signal<'email' | null>(null);
  readonly name = signal('');
  readonly email = signal('');
  readonly password = signal('');
  readonly busy = signal(false);
  readonly saving = signal<'name' | 'email' | 'own' | 'cancel' | null>(null);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  readonly nameReady = computed(() => {
    const n = this.name().trim();
    return !!n && n !== this.access.account()?.displayName;
  });

  /** Unsaved typing, for the screen's leave guard. */
  readonly dirty = computed(() => {
    const a = this.access.account();
    if (!a) return false;
    return this.nameReady() || (this.open() === 'email' && !!this.email().trim() && this.email().trim() !== a.email);
  });

  constructor() {
    // The field starts as the account's name, and follows it when something else renames it -
    // never while the owner is typing a new one.
    let last: string | undefined;
    effect(() => {
      const n = this.access.account()?.displayName;
      if (n !== undefined && n !== last) {
        if (last === undefined || this.name().trim() === last) this.name.set(n);
        last = n;
      }
    });
  }

  edit(prefill = ''): void {
    this.email.set(prefill);
    this.password.set('');
    this.note.set(null);
    this.open.set('email');
  }

  close(): void {
    this.open.set(null);
    this.password.set('');
  }

  emailReady(current: string): boolean {
    const e = this.email().trim();
    return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(e) && e.toLowerCase() !== current.toLowerCase() && !!this.password();
  }

  async saveName(): Promise<void> {
    const displayName = this.name().trim();
    if (!this.nameReady()) return;
    await this.run('name', async () => {
      await firstValueFrom(this.api.updateMe(displayName));
      this.access.patch({ displayName });
      this.session.user.update(u => (u ? { ...u, displayName } : u));
      this.note.set({ text: 'Your name is saved.', bad: false });
    });
  }

  async sendMove(): Promise<void> {
    const email = this.email().trim().toLowerCase();
    await this.run('email', async () => {
      await firstValueFrom(this.api.changeEmail(email, this.password()));
      this.access.patch({ pendingEmail: email });
      this.close();
      this.note.set({ text: `A link is on its way to ${email}. Open it there and the account moves.`, bad: false });
    });
  }

  async cancelMove(): Promise<void> {
    await this.run('cancel', async () => {
      await firstValueFrom(this.api.cancelEmailChange());
      this.access.patch({ pendingEmail: null });
      this.note.set({ text: 'The account stays where it is; the link sent stops working.', bad: false });
    });
  }

  async confirmOwn(): Promise<void> {
    const at = this.access.account()?.email;
    await this.run('own', async () => {
      await firstValueFrom(this.api.confirmMyEmail());
      this.access.patch({ pendingEmail: at ?? null });
      this.note.set({ text: `A link is on its way to ${at}. Open it there to confirm the address.`, bad: false });
    });
  }

  private async run(what: 'name' | 'email' | 'own' | 'cancel', work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.saving.set(what);
    this.note.set(null);
    try {
      await work();
    } catch (e) {
      const p = e as ApiProblem;
      this.note.set({
        text: p.status === 429 ? p.detail ?? TOO_MANY
          : p.code === 'auth.current_password_required' || p.code === 'auth.invalid_credentials' ? 'That is not your current password.'
          : p.code === 'user.email_taken' ? 'Another account signs in with that address.'
          : p.code === 'user.email_same' ? 'That is the address the account already has.'
          : p.detail || p.title || 'That did not go through.',
        bad: true
      });
    } finally {
      this.busy.set(false);
      this.saving.set(null);
    }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
