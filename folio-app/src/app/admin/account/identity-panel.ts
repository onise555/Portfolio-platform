import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { TOO_MANY } from '../auth/auth-api';
import { PasswordField } from '../auth/password-field';
import { AccountAccess } from './account-access';
import { AccountApi } from './account-api';
import { roleAbout, roleLabel, statusLabel } from './roles';

type Open = 'name' | 'email' | null;

/**
 * Who you are here: your name, the address you sign in with, your role and when you last came.
 *
 * Your own name is yours to change (`PUT /users/me`); the role is not, and says who can change it.
 * The address you sign in with changes with the current password (`PUT /users/me/email`): every
 * other session ends and a pending reset link dies, and no confirmation mail is sent, so the form
 * says that before it is sent. An account with no password signs in with passkeys only and is told
 * to set a password first. Each change edits in place and the facts show what the server stored.
 */
@Component({
  selector: 'folio-account-identity',
  imports: [DatePipe, RouterLink, PasswordField],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    @if (access.account(); as a) {
      <section class="panel">
        <h2 class="panel__title">Your name &amp; email</h2>
        <dl class="facts">
          <dt>Name</dt>
          <dd>
            @if (open() === 'name') {
              <form class="edit" (submit)="$event.preventDefault(); saveName()">
                <label class="field"><span class="field__label">Your name <em>up to 80 characters</em></span>
                  <input class="input" type="text" autocomplete="name" maxlength="80" [value]="name()" (input)="name.set(asInput($event).value)" /></label>
                <div class="actions">
                  <button class="button" type="submit" [disabled]="busy() || !name().trim() || name().trim() === a.displayName">Save the name</button>
                  <button class="button button--quiet" type="button" (click)="close()" [disabled]="busy()">Cancel</button>
                </div>
              </form>
            } @else {
              <span class="value">{{ a.displayName }} <button class="link-button" type="button" (click)="edit('name')">Change</button></span>
            }
          </dd>
          <dt>Email</dt>
          <dd>
            @if (open() === 'email') {
              <form class="edit" (submit)="$event.preventDefault(); saveEmail()">
                <label class="field"><span class="field__label">New address <em>you will sign in with it</em></span>
                  <input class="input" type="email" autocomplete="email" [value]="email()" (input)="email.set(asInput($event).value)" /></label>
                <label class="field"><span class="field__label">Your current password</span>
                  <folio-password-field><input class="input" type="password" autocomplete="current-password" [value]="password()" (input)="password.set(asInput($event).value)" /></folio-password-field></label>
                <p class="field__help">Every other browser is signed out and a reset link already sent stops working. No confirmation mail is sent, so check the address.</p>
                <div class="actions">
                  <button class="button" type="submit" [disabled]="busy() || !emailReady(a.email)">Change the address</button>
                  <button class="button button--quiet" type="button" (click)="close()" [disabled]="busy()">Cancel</button>
                </div>
              </form>
            } @else {
              <span class="value">{{ a.email }}
                @if (a.hasPassword) { <button class="link-button" type="button" (click)="edit('email')">Change</button> }
              </span>
              @if (!a.hasPassword) { <span class="field__help">Changing it needs the current password; this account signs in with passkeys only. Set a password below first.</span> }
            }
          </dd>
          <dt>Role</dt><dd>{{ role(a.role) }} <span class="note">- {{ about(a.role) }}</span></dd>
          <dt>Status</dt><dd>{{ status(a.status) }}</dd>
          <dt>Registered</dt><dd>{{ a.registeredAt | date: 'd MMM yyyy' }}</dd>
          <dt>Last sign-in</dt><dd>{{ a.lastSignInAt ? (a.lastSignInAt | date: 'd MMM yyyy, HH:mm') : 'This is the first' }}</dd>
        </dl>
        @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        <p class="field__help">
          @if (access.canManageUsers()) { Roles are given on <a routerLink="/admin/account/users">Users</a>, like anyone else's. }
          @else { An administrator gives roles. }
        </p>
      </section>
    }
  `,
  styles: `
    .facts { display: grid; grid-template-columns: max-content minmax(0, 1fr); gap: var(--folio-space-2) var(--folio-space-4); margin: 0; font-size: var(--folio-step--1); align-items: baseline; }
    .facts dt { color: var(--folio-text-muted); }
    .facts dd { margin: 0; overflow-wrap: anywhere; min-inline-size: 0; display: grid; gap: var(--folio-space-1); }
    .value { display: inline-flex; flex-wrap: wrap; align-items: baseline; gap: 4px 12px; }
    .edit { display: grid; gap: var(--folio-space-3); max-inline-size: 28rem; padding-block: 4px; }
    .link-button { display: inline-flex; align-items: center; min-block-size: 24px; padding: 0; border: 0; background: none; font: inherit; font-weight: 600; color: var(--folio-text-title); text-decoration: underline; text-underline-offset: 2px; cursor: pointer; }
    .link-button:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; border-radius: 4px; }
    @container admin-screen (max-width: 520px) { .facts { grid-template-columns: minmax(0, 1fr); gap: 2px; } .facts dd { margin-block-end: var(--folio-space-2); } }
  `
})
export class IdentityPanel {
  private readonly api = inject(AccountApi);
  private readonly session = inject(AdminSession);
  readonly access = inject(AccountAccess);

  readonly role = roleLabel;
  readonly about = roleAbout;
  readonly status = statusLabel;

  readonly open = signal<Open>(null);
  readonly name = signal('');
  readonly email = signal('');
  readonly password = signal('');
  readonly busy = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  /** Unsaved typing in an open form, for the screen's leave guard. */
  readonly dirty = computed(() => {
    const a = this.access.account();
    if (!a) return false;
    return (this.open() === 'name' && this.name().trim() !== a.displayName)
      || (this.open() === 'email' && (!!this.email().trim() && this.email().trim() !== a.email));
  });

  edit(which: Open): void {
    const a = this.access.account();
    this.name.set(a?.displayName ?? '');
    this.email.set('');
    this.password.set('');
    this.note.set(null);
    this.open.set(which);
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
    if (!displayName) return;
    await this.run(async () => {
      await firstValueFrom(this.api.updateMe(displayName));
      this.access.patch({ displayName });
      this.session.user.update(u => (u ? { ...u, displayName } : u));
      this.close();
      this.note.set({ text: 'Your name is saved.', bad: false });
    });
  }

  async saveEmail(): Promise<void> {
    const email = this.email().trim();
    await this.run(async () => {
      await firstValueFrom(this.api.changeEmail(email, this.password()));
      this.access.patch({ email });
      this.session.user.update(u => (u ? { ...u, email } : u));
      this.close();
      this.note.set({ text: `You sign in with ${email} now. Every other browser was signed out.`, bad: false });
    });
  }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try {
      await work();
    } catch (e) {
      const p = e as ApiProblem;
      this.note.set({
        text: p.status === 429 ? p.detail ?? TOO_MANY
          : p.code === 'auth.current_password_required' || p.code === 'auth.invalid_credentials' ? 'That is not your current password.'
          : p.detail || p.title || 'That did not go through.',
        bad: true
      });
    } finally {
      this.busy.set(false);
    }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
}
