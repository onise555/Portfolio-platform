import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { AccountAccess } from './account-access';
import { AccountApi, UserRecord } from './account-api';
import { PASSWORD_MIN_LENGTH } from './password-panel';
import { AdminEnums } from '../shared/enums';

/** UserRole on the server, in its order. No route lists them; the API refuses anything else as `user.role`. */
const ROLES = ['Administrator', 'Owner', 'Collaborator'] as const;
/** User.Register / ChangeDisplayName. */
const NAME_MAX = 80;

type Confirm = { id: string; action: 'suspend' | 'reactivate' | 'unlock' | 'password' };

/**
 * The accounts on this instance, for an administrator.
 *
 * The API reserves all of this for an active Administrator, and does not tell a client its own
 * role, so the screen asks by listing: a refusal means the section is not for this person and
 * nothing else is drawn. Accounts are created with a password (there is no invitation mail), and
 * are suspended rather than deleted, because they own published work and audit history.
 *
 * Every action that changes someone else's access - suspend, reactivate, unlock, set a password
 * - is a second click away, and its refusal is shown on the row it belongs to. Editing opens the
 * row's record fresh from the API, so a name or role changed elsewhere is not overwritten blind.
 */
@Component({
  selector: 'folio-admin-users',
  imports: [ReactiveFormsModule, DatePipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Users</h1>
          <p class="screen__lead">Everyone who can sign in to this instance. Accounts are suspended, never deleted.</p>
        </div>
        <a class="button button--quiet" routerLink="/admin/account">Your account</a>
      </header>

      @switch (state()) {
        @case ('loading') { <p class="empty">Loading…</p> }
        @case ('forbidden') { <p class="empty">Managing accounts is for administrators.</p> }
        @case ('error') {
          <p class="note note--bad" role="alert">{{ loadError() }}</p>
          <div class="actions"><button class="button button--quiet" type="button" (click)="load()">Try again</button></div>
        }
        @default {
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
                                @for (r of roles; track r) { <option [value]="r">{{ r }}</option> }
                              </select></label>
                          </div>
                          <p class="field__help">{{ u.email }}. An Administrator manages accounts and the instance; an Owner owns portfolios; a Collaborator helps on them.</p>
                          <div class="actions">
                            <button class="button" type="submit" [disabled]="edit.invalid || busy() === u.id">Save</button>
                            <button class="button button--quiet" type="button" (click)="editing.set(null)">Cancel</button>
                            @if (rowNotes()[u.id]; as n) { <span class="note" [class.note--bad]="n.bad" role="alert">{{ n.text }}</span> }
                          </div>
                        </form>
                      </td>
                    </tr>
                  } @else {
                    <tr>
                      <td>
                        <strong>{{ u.displayName }}</strong>@if (u.id === me()) { <small class="note"> (you)</small> }<br />
                        <small class="note">{{ u.email }}</small>
                      </td>
                      <td>{{ u.role }}</td>
                      <td>
                        <span class="state" [class.state--published]="u.status === 'Active'">{{ u.status }}</span>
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
                                <p class="field__help">Every session {{ u.displayName }} has open ends now.</p>
                                <div class="actions">
                                  <button class="button button--danger" type="button" (click)="suspend(u)" [disabled]="busy() === u.id">Yes, suspend</button>
                                  <button class="button button--quiet" type="button" (click)="confirming.set(null)">Cancel</button>
                                </div>
                              }
                              @case ('reactivate') {
                                <div class="actions">
                                  <button class="button" type="button" (click)="reactivate(u)" [disabled]="busy() === u.id">Yes, reactivate</button>
                                  <button class="button button--quiet" type="button" (click)="confirming.set(null)">Cancel</button>
                                </div>
                              }
                              @case ('unlock') {
                                <p class="field__help">Lifts a sign-in lock from failed attempts now. Their open sessions are left alone.</p>
                                <div class="actions">
                                  <button class="button" type="button" (click)="unlock(u)" [disabled]="busy() === u.id">Yes, unlock</button>
                                  <button class="button button--quiet" type="button" (click)="confirming.set(null)">Cancel</button>
                                </div>
                              }
                              @case ('password') {
                                <label class="field"><span class="field__label">New password <em>at least {{ min }} characters</em></span>
                                  <input class="input" type="password" autocomplete="new-password" [attr.minlength]="min"
                                         [value]="newPassword()" (input)="newPassword.set(asInput($event).value)" /></label>
                                <div class="actions">
                                  <button class="button button--danger" type="button" (click)="setPassword(u)" [disabled]="busy() === u.id || newPassword().length < min">Yes, set it</button>
                                  <button class="button button--quiet" type="button" (click)="confirming.set(null)">Cancel</button>
                                </div>
                              }
                            }
                          </div>
                        } @else {
                          <div class="actions">
                            <button class="button button--quiet" type="button" (click)="openEdit(u)" [disabled]="busy() === u.id">Edit</button>
                            @if (u.status === 'Active') {
                              @if (u.id !== me()) {
                                <button class="button button--quiet" type="button" (click)="ask(u, 'suspend')">Suspend</button>
                                <button class="button button--quiet" type="button" (click)="ask(u, 'password')">Set password</button>
                              }
                            } @else {
                              <button class="button button--quiet" type="button" (click)="ask(u, 'reactivate')">Reactivate</button>
                            }
                            <button class="button button--quiet" type="button" (click)="ask(u, 'unlock')">Unlock</button>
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
            <p class="empty">No accounts.</p>
          }

          <form class="panel" [formGroup]="create" (ngSubmit)="createUser()" novalidate>
            <h2 class="panel__title">New account</h2>
            <p class="field__help">The account can sign in at once with this password; give it to them yourself and ask them to change it, then add a passkey.</p>
            <div class="row row--2">
              <label class="field"><span class="field__label">Email</span>
                <input class="input" type="email" formControlName="email" autocomplete="off" required /></label>
              <label class="field"><span class="field__label">Display name <em>up to {{ nameMax }}</em></span>
                <input class="input" formControlName="displayName" [attr.maxlength]="nameMax" required /></label>
            </div>
            <div class="row row--2">
              <label class="field"><span class="field__label">Role</span>
                <select class="input" formControlName="role">
                  @for (r of roles; track r) { <option [value]="r">{{ r }}</option> }
                </select></label>
              <label class="field"><span class="field__label">Password <em>at least {{ min }} characters</em></span>
                <input class="input" type="password" formControlName="password" autocomplete="new-password" [attr.minlength]="min" required /></label>
            </div>
            @if (createNote(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
            <div class="actions">
              <button class="button" type="submit" [disabled]="create.invalid || creating()">{{ creating() ? 'Creating…' : 'Create the account' }}</button>
            </div>
          </form>
        }
      }
    </div>
  `,
  styles: `
    .users__edit, .users__confirm { display: grid; gap: var(--folio-space-2); }
    .users__confirm { min-inline-size: 14rem; }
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
  readonly editing = signal<UserRecord | null>(null);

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
  readonly creating = signal(false);
  readonly createNote = signal<{ text: string; bad: boolean } | null>(null);

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    this.state.set('loading');
    try {
      this.users.set(await firstValueFrom(this.api.users()));
      this.access.canManageUsers.set(true);
      this.state.set('ready');
    } catch (e) {
      const p = e as ApiProblem;
      if (p.status === 403 || p.code === 'user.forbidden' || p.code === 'user.suspended') {
        this.access.canManageUsers.set(false);
        this.state.set('forbidden');
      } else {
        this.loadError.set(p.detail || p.title || 'The accounts could not be read.');
        this.state.set('error');
      }
    }
  }

  ask(u: UserRecord, action: Confirm['action']): void {
    this.reason.set('');
    this.newPassword.set('');
    this.note(u.id, null);
    this.confirming.set({ id: u.id, action });
  }

  async openEdit(u: UserRecord): Promise<void> {
    this.confirming.set(null);
    await this.act(u, async () => {
      const fresh = await firstValueFrom(this.api.user(u.id));
      this.replace(fresh);
      this.edit.reset({ displayName: fresh.displayName, role: fresh.role });
      this.editing.set(fresh);
    });
  }

  async saveEdit(u: UserRecord): Promise<void> {
    if (this.edit.invalid) return;
    const v = this.edit.getRawValue();
    await this.act(u, async () => {
      await firstValueFrom(this.api.updateUser(u.id, { displayName: v.displayName.trim(), role: v.role }));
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
      await this.refresh(u.id, 'Reactivated.');
    });
  }

  async unlock(u: UserRecord): Promise<void> {
    await this.act(u, async () => {
      await firstValueFrom(this.api.unlockUser(u.id));
      this.confirming.set(null);
      this.note(u.id, 'Unlocked. They can sign in now.', false);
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
      this.createNote.set({ text: `${fresh.displayName} can sign in now as ${fresh.role}.`, bad: false });
    } catch (e) {
      const p = e as ApiProblem;
      this.createNote.set({ text: p.detail || p.title || 'The account was not created.', bad: true });
    } finally {
      this.creating.set(false);
    }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private async act(u: UserRecord, work: () => Promise<void>): Promise<void> {
    this.busy.set(u.id);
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
