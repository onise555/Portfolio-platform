import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { AdminEnums } from '../shared/enums';
import { AccountAccess } from './account-access';
import { AccountApi, UserRecord } from './account-api';
import { ROLES, roleLabel, statusLabel } from './roles';

/**
 * Who can sign in here, as the sheet draws it at the foot of Account & security: a row per
 * account - initials, the name, the address and the role - with the role chosen in place.
 *
 * Shown to an active Administrator only, like the Users tab beside it, which keeps everything else
 * an account can have done to it: making one, the password, suspending, deleting. A role chosen
 * here is the same `PUT /users/{id}` that tab sends, with the name the account already has, and the
 * server's refusal is the rule: the last administrator cannot be demoted (`user.last_administrator`),
 * so the site always has an owner. Your own role is changed by another administrator, so your own
 * row has no picker. Deleted accounts are not people who can sign in, and are left out.
 */
@Component({
  selector: 'folio-account-people',
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrls: ['../admin.css', '../shared/rows.css'],
  template: `
    <section class="panel" aria-labelledby="people-title">
      <div class="fset__h"><h2 class="fset__t" id="people-title">Users</h2><span class="fset__a">Who can sign in here</span></div>

      @if (people(); as list) {
        <div class="act">
          @for (u of list; track u.id) {
            <div class="act__r">
              <span class="act__t" aria-hidden="true">{{ initials(u.displayName) }}</span>
              <div class="act__w"><b>{{ u.displayName }}</b>
                <span>{{ u.email }} · {{ u.id === me() ? 'you' : line(u) }}</span>
                @if (notes()[u.id]; as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
              </div>
              @if (u.id === me()) {
                <span class="act__m">{{ role(u.role) }}</span>
              } @else {
                <select class="input pp__role" [attr.aria-label]="'Role of ' + u.displayName" [disabled]="busy() === u.id || u.status === 'Suspended'"
                        (change)="setRole(u, asSelect($event))">
                  @for (r of roles; track r) { <option [value]="r" [selected]="r === u.role">{{ role(r) }}</option> }
                </select>
              }
            </div>
          }
        </div>
      } @else if (problem(); as p) {
        <p class="note note--bad" role="alert">{{ p }}</p>
        <div class="actions"><button class="button button--quiet button--small" type="button" (click)="load()">Try again</button></div>
      } @else {
        <div class="act__skel" role="status" aria-label="Reading who can sign in"><span class="skeleton"></span><span class="skeleton"></span></div>
      }

      <p class="field__help">The last administrator cannot be demoted or removed - the site would have no owner. Making, suspending and deleting accounts is on <a routerLink="/admin/account/users">Users</a>.</p>
    </section>
  `,
  styles: `
    .pp__role { inline-size: auto; min-inline-size: 132px; min-block-size: var(--admin-control-small); block-size: var(--admin-control-small); }
  `
})
export class PeoplePanel {
  private readonly api = inject(AccountApi);
  private readonly access = inject(AccountAccess);
  private readonly session = inject(AdminSession);
  private readonly enums = inject(AdminEnums);

  readonly role = roleLabel;
  readonly users = signal<UserRecord[] | null>(null);
  readonly problem = signal<string | null>(null);
  readonly busy = signal<string | null>(null);
  readonly notes = signal<Record<string, { text: string; bad: boolean }>>({});

  readonly me = computed(() => this.access.account()?.id ?? this.session.user()?.userId ?? null);
  readonly people = computed(() => this.users()?.filter(u => u.status !== 'Deleted') ?? null);

  get roles() { return this.enums.values('UserRole', ROLES); }

  constructor() {
    void this.load();
  }

  async load(): Promise<void> {
    this.problem.set(null);
    this.users.set(null);
    try {
      this.users.set(await firstValueFrom(this.api.users()));
    } catch (e) {
      const p = e as ApiProblem;
      this.problem.set(p.detail || p.title || 'Who can sign in could not be read.');
    }
  }

  /** "OT" for "Onise Tsotskhalashvili", "N" for "Nino". */
  initials(name: string): string {
    const parts = name.trim().split(/\s+/).filter(Boolean);
    return ((parts[0]?.[0] ?? '') + (parts.length > 1 ? parts[parts.length - 1][0] : '')).toUpperCase() || '·';
  }

  /** "administrator", "invited 1 Oct", "suspended" - how the account stands, after its address. */
  line(u: UserRecord): string {
    if (u.status !== 'Active') return statusLabel(u.status).toLowerCase();
    if (!u.lastSignInAt) return `invited ${new DatePipe('en-GB').transform(u.registeredAt, 'd MMM')}`;
    return roleLabel(u.role).toLowerCase();
  }

  async setRole(u: UserRecord, select: HTMLSelectElement): Promise<void> {
    const next = select.value;
    if (next === u.role || this.busy()) return;
    this.busy.set(u.id);
    this.notes.update(n => ({ ...n, [u.id]: { text: '', bad: false } }));
    try {
      await firstValueFrom(this.api.updateUser(u.id, { displayName: u.displayName, role: next }));
      this.users.update(list => list?.map(x => (x.id === u.id ? { ...x, role: next } : x)) ?? null);
      this.notes.update(n => ({ ...n, [u.id]: { text: `Now ${roleLabel(next).toLowerCase()}.`, bad: false } }));
    } catch (e) {
      const p = e as ApiProblem;
      select.value = u.role;
      this.notes.update(n => ({ ...n, [u.id]: {
        text: p.code === 'user.last_administrator' ? 'The last administrator stays one: the site would have no owner.' : p.detail || p.title || 'The role was not changed.',
        bad: true } }));
    } finally {
      this.busy.set(null);
    }
  }

  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }
}
