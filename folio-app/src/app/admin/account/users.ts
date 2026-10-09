import { RowMenu, RowMenuItem } from '../shared/ui/row-menu';
import { AdminConfirm } from '../shared/confirm';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { PasswordField } from '../auth/password-field';
import { copyText, generatePassword } from '../auth/password-tools';
import { AdminEnums } from '../shared/enums';
import { unsavedGuard } from '../shared/unsaved';
import { AccountAccess } from './account-access';
import { AccountApi, UserRecord } from './account-api';
import { PASSWORD_MIN_LENGTH } from './password-panel';
import { ROLES, roleAbout, roleLabel, statusLabel } from './roles';

import { SectionTabs } from '../shared/section-tabs';
/** User.Register / ChangeDisplayName. */
const NAME_MAX = 80;

type Confirm = { id: string; action: 'suspend' | 'password' | 'delete' };

/**
 * The accounts on this instance, for an administrator.
 *
 * The API reserves all of this for an active Administrator; the screen reads the signed-in
 * person's role once (AccountAccess) and lists the accounts. Accounts are created with a
 * password (there is no invitation mail) - which the screen can make up, show and copy, because
 * the administrator has to hand it over anyway.
 *
 * Every action that changes someone else's access - suspend, reactivate, unlock, set a password,
 * delete - is a second click away, and its refusal is shown on the row it belongs to. Suspending
 * keeps everything and can be undone. Deleting erases the person (address, name, credentials)
 * and keeps only the id the history names; it is offered only for a suspended account, never for
 * yourself, and only after the account's email is typed back. Editing opens the row's record
 * fresh from the API, so a name or role changed elsewhere is not overwritten blind; your own role
 * cannot be changed from your own row, so an administrator cannot demote themselves by accident.
 */
@Component({
  selector: 'folio-admin-users',
  imports: [SectionTabs, ReactiveFormsModule, DatePipe, RouterLink, PasswordField, RowMenu],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Users</h1>
          <p class="screen__lead">Everyone who can sign in here. Suspending an account keeps it and can be undone; deleting erases the person for good.</p>
        </div>
        <a class="button button--quiet" routerLink="/admin/account">Your account</a>
      </header>
      <folio-admin-tabs />

      @switch (state()) {
        @case ('loading') { <p class="empty">Loading…</p> }
        @case ('forbidden') { <p class="empty">Managing accounts is for administrators. <a routerLink="/admin/account">Back to your account</a>.</p> }
        @case ('error') {
          <p class="note note--bad" role="alert">{{ loadError() }}</p>
          <div class="actions"><button class="button button--quiet" type="button" (click)="load()">Try again</button></div>
        }
        @default {
          @if (gone(); as g) { <p class="note note--ok" role="status">{{ g }}</p> }
          @if (users().length) {
            <table class="table">
              <thead><tr><th>Person</th><th>Role</th><th>Status</th><th>Registered</th><th>Last sign-in</th><th></th></tr></thead>
              <tbody>
                @for (u of users(); track u.id) {
                  @if (editing()?.id === u.id) {
                    <tr>
                      <td colspan="6">
                        <form class="users__edit" [formGroup]="edit" (ngSubmit)="saveEdit(u)" novalidate>
                          <div class="row row--2">
                            <label class="field"><span class="field__label">Display name <em>up to {{ nameMax }}</em></span>
                              <input class="input" formControlName="displayName" [attr.maxlength]="nameMax" required /></label>
                            <label class="field"><span class="field__label">Role</span>
                              <select class="input" formControlName="role">
                                @for (r of roles; track r) { <option [value]="r" [selected]="r === edit.controls.role.value">{{ role(r) }}</option> }
                              </select>
                              @if (u.id === me()) { <span class="field__help">Your own role is changed by another administrator.</span> }
                              @else { <span class="field__help">{{ about(editRole()) }}</span> }</label>
                          </div>
                          <p class="field__help">{{ u.email }}</p>
                          <div class="actions">
                            <button class="button" type="submit" [disabled]="edit.invalid || busy() === u.id">{{ busy() === u.id ? 'Saving…' : 'Save' }}</button>
                            <button class="button button--quiet" type="button" (click)="editing.set(null)">Cancel</button>
                            @if (rowNotes()[u.id]; as n) { <span class="note" [class.note--bad]="n.bad" role="alert">{{ n.text }}</span> }
                          </div>
                        </form>
                      </td>
                    </tr>
                  } @else {
                    <tr>
                      <td>
                        <strong>{{ u.displayName }}</strong>@if (u.id === me()) { <small class="note you">you</small> }<br />
                        <small class="note">{{ u.email }}</small>
                      </td>
                      <td>{{ role(u.role) }}</td>
                      <td>
                        <span class="state" [class.state--published]="u.status === 'Active'">{{ status(u.status) }}</span>
                        @if (u.suspensionReason) { <br /><small class="note">{{ u.suspensionReason }}</small> }
                        @if (locked(u)) { <br /><small class="note note--bad">Locked after failed sign-ins until {{ u.lockedUntil | date: 'd MMM, HH:mm' }}</small> }
                      </td>
                      <td>{{ u.registeredAt | date: 'd MMM yyyy' }}</td>
                      <td>{{ u.lastSignInAt ? (u.lastSignInAt | date: 'd MMM yyyy, HH:mm') : 'Never' }}</td>
                      <td>
                        @if (confirming()?.id === u.id) {
                          <div class="users__confirm">
                            @switch (confirming()!.action) {
                              @case ('suspend') {
                                <label class="field"><span class="field__label">Reason <em>optional, shown in this list</em></span>
                                  <input class="input" [value]="reason()" (input)="reason.set(asInput($event).value)" /></label>
                                <p class="field__help">Every session {{ u.displayName }} has open ends now. Nothing they made is removed, and they can be reactivated.</p>
                                <div class="actions">
                                  <button class="button button--danger" type="button" (click)="suspend(u)" [disabled]="busy() === u.id">Yes, suspend</button>
                                  <button class="button button--quiet" type="button" (click)="confirming.set(null)">Cancel</button>
                                </div>
                              }
                              @case ('password') {
                                <label class="field"><span class="field__label">New password <em>at least {{ min }} characters</em></span>
                                  <folio-password-field #rowPw><input class="input" type="password" autocomplete="new-password" [attr.minlength]="min"
                                         [value]="newPassword()" (input)="newPassword.set(asInput($event).value)" /></folio-password-field></label>
                                <div class="actions">
                                  <button class="button button--quiet" type="button" (click)="newPassword.set(make()); rowPw.show(true)">Generate one</button>
                                  @if (newPassword()) { <button class="button button--quiet" type="button" (click)="copy(newPassword(), 'row')">{{ copied() === 'row' ? 'Copied' : 'Copy' }}</button> }
                                </div>
                                <p class="field__help">Every session they have open ends. Give them the password through a channel you trust.</p>
                                <div class="actions">
                                  <button class="button button--danger" type="button" (click)="setPassword(u)" [disabled]="busy() === u.id || newPassword().length < min">Yes, set it</button>
                                  <button class="button button--quiet" type="button" (click)="confirming.set(null)">Cancel</button>
                                </div>
                              }
                              @case ('delete') {
                                <p class="field__help">Deleting erases {{ u.displayName }}'s address, name, password and passkeys. The history keeps only "Deleted user". This cannot be undone; the address can be invited again as a new account.</p>
                                <label class="field"><span class="field__label">Type <strong>{{ u.email }}</strong> to confirm</span>
                                  <input class="input" type="email" autocomplete="off" spellcheck="false" [value]="typed()" (input)="typed.set(asInput($event).value)" /></label>
                                <div class="actions">
                                  <button class="button button--danger" type="button" (click)="remove(u)" [disabled]="busy() === u.id || typed().trim().toLowerCase() !== u.email.toLowerCase()">{{ busy() === u.id ? 'Deleting…' : 'Yes, delete' }}</button>
                                  <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep it</button>
                                </div>
                              }
                            }
                          </div>
                        } @else {
                          <div class="actions row-end">
                            <button class="button button--quiet button--small" type="button" (click)="openEdit(u)" [disabled]="busy() === u.id">Edit</button>
                            @if (menuOf(u); as items) {
                              @if (items.length) { <folio-row-menu [label]="'Actions for ' + u.displayName" [items]="items" /> }
                            }
                          </div>
                        }
                        @if (rowNotes()[u.id]; as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
                      </td>
                    </tr>
                  }
                }
              </tbody>
            </table>
          } @else {
            <p class="empty">No accounts yet. Create the first one below.</p>
          }

          <form class="panel" [formGroup]="create" (ngSubmit)="createUser()" novalidate>
            <h2 class="panel__title">New account</h2>
            <p class="field__help">The account can sign in at once with this password. Give it to them yourself, and ask them to change it and add a passkey.</p>
            <div class="row row--2">
              <label class="field"><span class="field__label">Email</span>
                <input class="input" type="email" formControlName="email" autocomplete="off" required /></label>
              <label class="field"><span class="field__label">Display name <em>up to {{ nameMax }}</em></span>
                <input class="input" formControlName="displayName" [attr.maxlength]="nameMax" required /></label>
            </div>
            <div class="row row--2">
              <label class="field"><span class="field__label">Role</span>
                <select class="input" formControlName="role">
                  @for (r of roles; track r) { <option [value]="r" [selected]="r === create.controls.role.value">{{ role(r) }}</option> }
                </select>
                <span class="field__help">{{ about(createRole()) }}</span></label>
              <div class="field"><label class="field__label" for="new-account-password">Password <em>at least {{ min }} characters</em></label>
                <folio-password-field #createPw><input id="new-account-password" class="input" type="password" formControlName="password" autocomplete="new-password" [attr.minlength]="min" required /></folio-password-field>
                <div class="actions">
                  <button class="button button--quiet" type="button" (click)="create.controls.password.setValue(make()); createPw.show(true)">Generate one</button>
                  @if (create.controls.password.value) { <button class="button button--quiet" type="button" (click)="copy(create.controls.password.value, 'create')">{{ copied() === 'create' ? 'Copied' : 'Copy' }}</button> }
                </div>
              </div>
            </div>
            <div class="actions">
              <button class="button" type="submit" [disabled]="create.invalid || creating()">{{ creating() ? 'Creating…' : 'Create the account' }}</button>
              @if (createNote(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
            </div>
          </form>
        }
      }
    </div>
  `,
  styles: `
    .users__edit, .users__confirm { display: grid; gap: var(--folio-space-2); }
    .users__confirm { min-inline-size: 14rem; }
    .you { margin-inline-start: 6px; padding: 1px 7px; border-radius: 999px; background: var(--folio-raised); font-size: 11.5px; vertical-align: 1px; }
    .table td:last-child { min-inline-size: 12rem; }
    @media (max-width: 719px) {
      .table thead { display: none; }
      .table tr { display: grid; padding-block: var(--folio-space-2); border-block-end: 1px solid var(--folio-border); }
      .table td { border: 0; padding-block: var(--folio-space-1); }
    }
  `
})
export class UsersScreen {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(AccountApi);
  private readonly access = inject(AccountAccess);
  private readonly session = inject(AdminSession);
  private readonly fb = inject(FormBuilder).nonNullable;

  /** Too many failed sign-ins: the account opens again by itself at `lockedUntil`. */
  locked(u: UserRecord): boolean {
    return !!u.lockedUntil && new Date(u.lockedUntil).getTime() > Date.now();
  }

  /** The domain's own list, from `/public/enums`; the build's copy until it answers. */
  get roles() { return this.enums.values('UserRole', ROLES); }
  readonly role = roleLabel;
  readonly about = roleAbout;
  readonly status = statusLabel;
  readonly make = generatePassword;
  readonly nameMax = NAME_MAX;
  readonly min = PASSWORD_MIN_LENGTH;
  readonly me = computed(() => this.session.user()?.userId ?? null);

  readonly state = signal<'loading' | 'forbidden' | 'error' | 'ready'>('loading');
  readonly loadError = signal<string | null>(null);
  readonly users = signal<UserRecord[]>([]);

  readonly busy = signal<string | null>(null);
  readonly rowNotes = signal<Record<string, { text: string; bad: boolean } | undefined>>({});
  readonly confirming = signal<Confirm | null>(null);
  readonly reason = signal('');
  readonly newPassword = signal('');
  readonly typed = signal('');
  readonly editing = signal<UserRecord | null>(null);
  readonly copied = signal<'row' | 'create' | null>(null);
  /** Said above the list after a delete: the row it would belong to is gone. */
  readonly gone = signal<string | null>(null);

  readonly edit = this.fb.group({
    displayName: ['', [Validators.required, Validators.maxLength(NAME_MAX)]],
    role: ['Owner', Validators.required]
  });

  readonly create = this.fb.group({
    email: ['', [Validators.required, Validators.email]],
    displayName: ['', [Validators.required, Validators.maxLength(NAME_MAX)]],
    role: ['Owner', Validators.required],
    password: ['', [Validators.required, Validators.minLength(PASSWORD_MIN_LENGTH)]]
  });
  readonly editRole = toSignal(this.edit.controls.role.valueChanges, { initialValue: 'Owner' });
  readonly createRole = toSignal(this.create.controls.role.valueChanges, { initialValue: 'Owner' });
  readonly creating = signal(false);
  readonly createNote = signal<{ text: string; bad: boolean } | null>(null);

  private readonly guard = unsavedGuard(
    () => (this.editing() !== null && this.edit.dirty) || !!(this.create.controls.email.value || this.create.controls.displayName.value),
    'an account you have not saved');

  constructor() {
    void this.load();
  }

  askLeave() { return this.guard.ask(); }

  async load(): Promise<void> {
    this.state.set('loading');
    if (!(await this.access.check()) && this.access.state() === 'ready') {
      this.state.set('forbidden');
      return;
    }
    try {
      this.users.set(await firstValueFrom(this.api.users()));
      this.state.set('ready');
    } catch (e) {
      const p = e as ApiProblem;
      if (p.status === 403 || p.code === 'user.forbidden' || p.code === 'user.suspended') {
        this.state.set('forbidden');
      } else {
        this.loadError.set(p.code === 'network.unavailable' ? 'The server could not be reached.' : p.detail || p.title || 'The accounts could not be read.');
        this.state.set('error');
      }
    }
  }

  private readonly confirmer = inject(AdminConfirm);

  /**
   * The row's "⋯", by what the account can still have done to it: an active one is suspended or
   * given a password, a suspended one reactivated or deleted, a locked one unlocked; nobody does
   * any of it to their own account here. Suspend, a password and delete open their own panel in
   * the row - a reason, the password, the address typed - and the two with nothing to type are
   * asked in the dialog.
   */
  menuOf(u: UserRecord): RowMenuItem[] {
    const items: RowMenuItem[] = [];
    if (u.id !== this.me()) {
      if (u.status === 'Active') {
        items.push({ label: 'Suspend…', run: () => this.ask(u, 'suspend') });
        items.push({ label: 'Set a password…', run: () => this.ask(u, 'password') });
      } else if (u.status === 'Suspended') {
        items.push({ label: 'Reactivate…', run: () => void this.askReactivate(u) });
      }
    }
    if (this.locked(u)) items.push({ label: 'Unlock…', run: () => void this.askUnlock(u) });
    if (u.id !== this.me() && u.status === 'Suspended') {
      items.push({ label: 'Delete this account…', danger: true, divider: true, run: () => this.ask(u, 'delete') });
    }
    return items;
  }

  private async askReactivate(u: UserRecord): Promise<void> {
    const yes = await this.confirmer.ask({
      title: `Reactivate ${u.displayName}?`,
      text: 'They can sign in again with their password or passkeys, as the role they had.',
      yes: 'Reactivate'
    });
    if (yes) await this.reactivate(u);
  }

  private async askUnlock(u: UserRecord): Promise<void> {
    const yes = await this.confirmer.ask({
      title: `Unlock ${u.displayName}?`,
      text: 'The lock from failed sign-ins lifts now. Their open sessions are left alone.',
      yes: 'Unlock'
    });
    if (yes) await this.unlock(u);
  }

  ask(u: UserRecord, action: Confirm['action']): void {
    this.reason.set('');
    this.newPassword.set('');
    this.typed.set('');
    this.gone.set(null);
    this.note(u.id, null);
    this.confirming.set({ id: u.id, action });
  }

  async openEdit(u: UserRecord): Promise<void> {
    if (!(await this.guard.confirmDiscard())) return;
    this.confirming.set(null);
    await this.act(u, async () => {
      const fresh = await firstValueFrom(this.api.user(u.id));
      this.replace(fresh);
      this.edit.reset({ displayName: fresh.displayName, role: fresh.role });
      if (fresh.id === this.me()) this.edit.controls.role.disable(); else this.edit.controls.role.enable();
      this.editing.set(fresh);
    });
  }

  async saveEdit(u: UserRecord): Promise<void> {
    if (this.edit.invalid) return;
    const v = this.edit.getRawValue();
    await this.act(u, async () => {
      await firstValueFrom(this.api.updateUser(u.id, { displayName: v.displayName.trim(), role: v.role }));
      this.edit.markAsPristine();
      this.editing.set(null);
      await this.refresh(u.id, 'Saved.');
    });
  }

  async suspend(u: UserRecord): Promise<void> {
    await this.act(u, async () => {
      await firstValueFrom(this.api.suspendUser(u.id, { reason: this.reason().trim() || null }));
      await this.refresh(u.id, 'Suspended. Their sessions have ended.');
    });
  }

  async reactivate(u: UserRecord): Promise<void> {
    await this.act(u, async () => {
      await firstValueFrom(this.api.reactivateUser(u.id));
      await this.refresh(u.id, 'Reactivated. They can sign in again.');
    });
  }

  async unlock(u: UserRecord): Promise<void> {
    await this.act(u, async () => {
      await firstValueFrom(this.api.unlockUser(u.id));
      await this.refresh(u.id, 'Unlocked. They can sign in now.');
    });
  }

  async setPassword(u: UserRecord): Promise<void> {
    const password = this.newPassword();
    if (password.length < PASSWORD_MIN_LENGTH) return;
    await this.act(u, async () => {
      await firstValueFrom(this.api.setPassword({ newPassword: password, userId: u.id }));
      this.confirming.set(null);
      this.newPassword.set('');
      this.note(u.id, 'Password set. Tell them through a channel you trust.', false);
    });
  }

  async remove(u: UserRecord): Promise<void> {
    if (u.id === this.me() || u.status !== 'Suspended' || this.typed().trim().toLowerCase() !== u.email.toLowerCase()) return;
    this.busy.set(u.id);
    this.note(u.id, null);
    try {
      await firstValueFrom(this.api.deleteUser(u.id));
      this.confirming.set(null);
      this.users.update(list => list.filter(x => x.id !== u.id));
      this.gone.set(`${u.displayName}'s account is deleted.`);
    } catch (e) {
      const p = e as ApiProblem;
      this.note(u.id, p.code === 'user.owns_portfolio'
        ? 'This account still owns a portfolio. Delete or hand over the portfolio first.'
        : p.code === 'user.self_delete' ? 'You cannot delete your own account; another administrator has to.'
        : p.code === 'user.not_found' ? 'This account is already gone. The list has been read again.'
        : p.status === 405 ? 'This server cannot delete accounts yet; it needs updating first.'
        : p.detail || p.title || 'The account was not deleted.');
      if (p.code === 'user.not_found') await this.load();
    } finally {
      this.busy.set(null);
    }
  }

  async createUser(): Promise<void> {
    if (this.create.invalid || this.creating()) return;
    const v = this.create.getRawValue();
    this.creating.set(true);
    this.createNote.set(null);
    try {
      const id = await firstValueFrom(this.api.createUser({ email: v.email.trim(), displayName: v.displayName.trim(), role: v.role, password: v.password }));
      const fresh = await firstValueFrom(this.api.user(id));
      this.users.update(list => [...list, fresh]);
      this.create.reset({ email: '', displayName: '', role: 'Owner', password: '' });
      this.createNote.set({ text: `${fresh.displayName} can sign in now as ${roleLabel(fresh.role)}.`, bad: false });
    } catch (e) {
      const p = e as ApiProblem;
      this.createNote.set({ text: p.detail || p.title || 'The account was not created.', bad: true });
    } finally {
      this.creating.set(false);
    }
  }

  async copy(text: string, which: 'row' | 'create'): Promise<void> {
    if (await copyText(text)) {
      this.copied.set(which);
      setTimeout(() => this.copied.set(null), 2000);
    } else if (which === 'create') {
      this.createNote.set({ text: 'This browser would not copy; select the password and copy it instead.', bad: true });
    }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private async act(u: UserRecord, work: () => Promise<void>): Promise<void> {
    this.busy.set(u.id);
    this.gone.set(null);
    this.note(u.id, null);
    try {
      await work();
    } catch (e) {
      const p = e as ApiProblem;
      this.note(u.id, p.detail || p.title || 'That did not go through.');
    } finally {
      this.busy.set(null);
    }
  }

  /** Re-reads one account after a change, so the row shows what the API now holds. */
  private async refresh(id: string, done: string): Promise<void> {
    this.confirming.set(null);
    this.replace(await firstValueFrom(this.api.user(id)));
    this.note(id, done, false);
  }

  private replace(fresh: UserRecord): void {
    this.users.update(list => list.map(x => (x.id === fresh.id ? fresh : x)));
  }

  private note(id: string, text: string | null, bad = true): void {
    this.rowNotes.update(n => ({ ...n, [id]: text ? { text, bad } : undefined }));
  }
}
