import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import { AdminSession } from '../admin-session';
import { Remote, RemoteNote, load, loading, ready, say } from './remote';
import { SystemApi, USER_ROLES, User } from './system-api';

/**
 * The accounts, for an administrator: who can sign in, as what, and whether they still can.
 * Users are suspended, never deleted - they own published work and audit history, the API
 * says - and a sign-in lock can be lifted early. Anyone else who opens this is told so by the
 * API's own refusal, which is shown rather than guessed at.
 */
@Component({
  selector: 'folio-admin-users',
  imports: [DatePipe, RemoteNote],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Users</h1>
          <p class="screen__lead">Who can sign in, as what. Accounts are suspended, never deleted: they own published work and audit history.</p>
        </div>
      </header>

      <folio-remote-note [remote]="users()" what="the accounts" (retry)="reload()" />
      @if (forbidden()) {
        <p class="note">Only an active administrator manages accounts; your own security is under Account.</p>
      }
      @if (ready(users()); as list) {
        <table class="table">
          <thead><tr><th>Who</th><th>Role</th><th>Status</th><th>Registered</th><th>Last sign-in</th><th></th></tr></thead>
          <tbody>
            @for (u of list; track u.id) {
              <tr [class.row--me]="u.id === me">
                <td>
                  @if (editing() === u.id) {
                    <input class="input" [value]="draftName()" (input)="draftName.set(val($event))" aria-label="Display name" />
                  } @else {
                    {{ u.displayName }}@if (u.id === me) { <span class="note">(you)</span> }
                  }
                  <br /><small class="note">{{ u.email }}</small>
                </td>
                <td>
                  @if (editing() === u.id) {
                    <select class="input" (change)="draftRole.set(val($event))" aria-label="Role">
                      @for (r of roles; track r) { <option [value]="r" [selected]="r === draftRole()">{{ r }}</option> }
                    </select>
                  } @else { {{ u.role }} }
                </td>
                <td>
                  <span class="state" [class.state--published]="u.status === 'Active'" [class.state--bad]="u.status !== 'Active'">{{ u.status }}</span>
                  @if (u.suspensionReason) { <br /><small class="note">{{ u.suspensionReason }}</small> }
                </td>
                <td>{{ u.registeredAt | date: 'd MMM yyyy' }}</td>
                <td>{{ u.lastSignInAt ? (u.lastSignInAt | date: 'd MMM yyyy, HH:mm') : 'never' }}</td>
                <td class="actions">
                  @if (editing() === u.id) {
                    <button class="button" type="button" (click)="save(u)" [disabled]="busy() || !draftName().trim()">Save</button>
                    <button class="button button--quiet" type="button" (click)="editing.set(null)" [disabled]="busy()">Cancel</button>
                  } @else {
                    <button class="button button--quiet" type="button" (click)="edit(u)" [disabled]="busy()">Edit</button>
                    @if (u.status === 'Active') {
                      <button class="button button--danger" type="button" (click)="suspend(u)" [disabled]="busy() || u.id === me">Suspend</button>
                    } @else {
                      <button class="button button--quiet" type="button" (click)="act(u.id, api.reactivateUser(u.id))" [disabled]="busy()">Reactivate</button>
                    }
                    <button class="button button--quiet" type="button" (click)="act(u.id, api.unlockUser(u.id))" [disabled]="busy()" title="Lift a sign-in lock early">Unlock</button>
                    <button class="button button--quiet" type="button" (click)="resetPassword(u)" [disabled]="busy() || u.id === me">Reset password</button>
                  }
                  @if (notes()[u.id]; as n) { <span class="note" [class.note--bad]="n !== 'Done.'" [class.note--ok]="n === 'Done.'" role="status">{{ n }}</span> }
                </td>
              </tr>
            }
          </tbody>
        </table>

        <section class="panel">
          <h2 class="panel__title">New account</h2>
          <form class="row row--2" (submit)="create($event)">
            <label class="field"><span class="field__label">Email</span><input class="input" type="email" autocomplete="off" [value]="newEmail()" (input)="newEmail.set(val($event))" required /></label>
            <label class="field"><span class="field__label">Display name</span><input class="input" autocomplete="off" [value]="newName()" (input)="newName.set(val($event))" required /></label>
            <label class="field"><span class="field__label">Password <em>they change it after the first sign-in</em></span><input class="input" type="password" autocomplete="new-password" [value]="newPassword()" (input)="newPassword.set(val($event))" required /></label>
            <label class="field"><span class="field__label">Role</span>
              <select class="input" (change)="newRole.set(val($event))">
                @for (r of roles; track r) { <option [value]="r" [selected]="r === newRole()">{{ r }}</option> }
              </select>
            </label>
            <div class="actions">
              <button class="button" type="submit" [disabled]="busy() || !newEmail().trim() || !newName().trim() || !newPassword()">Create</button>
              @if (notes()['new']; as n) { <span class="note" [class.note--bad]="n !== 'Created.'" [class.note--ok]="n === 'Created.'" role="status">{{ n }}</span> }
            </div>
          </form>
        </section>
      }
    </div>
  `,
  styles: `
    .row--me td { background: color-mix(in oklab, var(--folio-text) 3%, transparent); }
    .state--bad { color: var(--folio-accent); border-color: var(--folio-accent); }
    .table .input { min-block-size: 40px; min-inline-size: 10rem; }
    .button { min-block-size: 44px; }
    .button:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .input { min-block-size: 44px; }
  `
})
export class Users {
  readonly api = inject(SystemApi);
  private readonly session = inject(AdminSession);
  readonly me = this.session.user()?.userId ?? '';

  readonly ready = ready;
  readonly roles = USER_ROLES;
  readonly users = signal<Remote<User[]>>(loading);
  readonly busy = signal(false);
  readonly notes = signal<Record<string, string>>({});

  readonly editing = signal<string | null>(null);
  readonly draftName = signal('');
  readonly draftRole = signal<string>('Collaborator');

  readonly newEmail = signal('');
  readonly newName = signal('');
  readonly newPassword = signal('');
  readonly newRole = signal<string>('Collaborator');

  constructor() { this.reload(); }

  reload(): void { void load(this.users, this.api.users()); }
  forbidden(): boolean {
    const r = this.users();
    return r.state === 'error' && r.problem.code === 'user.forbidden';
  }
  val(e: Event): string { return (e.target as HTMLInputElement).value; }

  edit(u: User): void {
    this.editing.set(u.id);
    this.draftName.set(u.displayName);
    this.draftRole.set(u.role);
  }
  async save(u: User): Promise<void> {
    if (await this.act(u.id, this.api.updateUser(u.id, { displayName: this.draftName().trim(), role: this.draftRole() }))) this.editing.set(null);
  }
  async suspend(u: User): Promise<void> {
    const reason = prompt(`Suspend ${u.displayName}? Give the reason, which they are shown.`, '');
    if (reason === null) return;
    await this.act(u.id, this.api.suspendUser(u.id, reason.trim() || null));
  }
  async resetPassword(u: User): Promise<void> {
    const pw = prompt(`A new password for ${u.displayName}. Their other sessions end.`, '');
    if (!pw) return;
    await this.act(u.id, this.api.resetPassword(u.id, pw));
  }
  async create(e: Event): Promise<void> {
    e.preventDefault();
    this.busy.set(true);
    this.note('new', '');
    try {
      await firstValueFrom(this.api.createUser({ email: this.newEmail().trim(), displayName: this.newName().trim(), password: this.newPassword(), role: this.newRole() }));
      this.newEmail.set(''); this.newName.set(''); this.newPassword.set('');
      this.note('new', 'Created.');
      this.reload();
    } catch (err) {
      this.note('new', say(err));
    } finally {
      this.busy.set(false);
    }
  }

  /** One write against one account; the refusal lands on that row; success re-reads that account. */
  async act(id: string, call: Observable<void>): Promise<boolean> {
    this.busy.set(true);
    this.note(id, '');
    try {
      await firstValueFrom(call);
      const fresh = await firstValueFrom(this.api.user(id));
      this.users.update(r => (r.state === 'ready' ? { state: 'ready', value: r.value.map(u => (u.id === id ? fresh : u)) } : r));
      this.note(id, 'Done.');
      return true;
    } catch (err) {
      this.note(id, say(err));
      return false;
    } finally {
      this.busy.set(false);
    }
  }
  private note(key: string, text: string): void {
    this.notes.update(n => ({ ...n, [key]: text }));
  }
}
