import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { AuditEntry, RECORD_TYPES, SystemApi, UserRecord, actionName, adminLinkFor, changedNames, recordName } from './system-api';

import { SectionTabs } from '../shared/section-tabs';
/**
 * Activity: every create, change and delete, written by the database interceptor rather than by
 * anyone remembering to - who did it, to what, which details changed (never their values), and
 * when.
 *
 * Said in words: "Changed", not "Modified"; "Piece of work", not "WorkItem"; "last seen at", not
 * "LastSeenAt" - and the bookkeeping every change touches (the updated-at stamp, the event list)
 * is left out, because it is on every line and says nothing. Narrowed by kind from the domain's
 * own list, and to one record by its row's "Just this one" - an id is never typed or shown. A
 * record with a screen of its own links to it; who did it reads as "You", as the account's name
 * when the reader may list accounts, and as "an account" when not.
 */
@Component({
  selector: 'folio-admin-audit-log',
  imports: [SectionTabs, DatePipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Activity</h1>
          <p class="screen__lead">Every change, recorded as it was saved. Only the names of what changed are kept, never the values.</p>
        </div>
      </header>
      <folio-admin-tabs />

      <div class="actions">
        <select class="input" style="inline-size:auto" aria-label="Kind of record" (change)="setType(asSelect($event).value)">
          <option value="" [selected]="!entityType()">Every kind of record</option>
          @for (t of types(); track t) { <option [value]="t" [selected]="t === entityType()">{{ name(t) }}</option> }
        </select>
        @if (entityId()) {
          <span class="state">one {{ name(entityType() || '').toLowerCase() || 'record' }}</span>
          <button class="button button--quiet" type="button" (click)="setId(null)">Show all of this kind</button>
        }
        @if (loading() && page()) { <span class="note" role="status">Loading…</span> }
      </div>

      @if (problem(); as p) {
        <p class="note note--bad" role="alert">{{ p }}</p>
        @if (!forbidden()) { <div class="actions"><button class="button button--quiet" type="button" (click)="load()">Try again</button></div> }
      } @else if (page(); as pg) {
        @if (pg.items.length) {
          <table class="table" [attr.aria-busy]="loading()">
            <thead><tr><th>When</th><th>Who</th><th>Did</th><th>To</th><th>Changed</th><th></th></tr></thead>
            <tbody>
              @for (a of pg.items; track a.sequence) {
                <tr>
                  <td class="nowrap">{{ a.at | date: 'd MMM yyyy, HH:mm:ss' }}</td>
                  <td>{{ who(a) }}</td>
                  <td><span class="state" [class.state--published]="a.action === 'Added'">{{ action(a.action) }}</span></td>
                  <td>@if (link(a); as l) { <a [routerLink]="l">{{ name(a.entityType) }}</a> } @else { {{ name(a.entityType) }} }</td>
                  <td class="changed">{{ changed(a.changedProperties) || '—' }}</td>
                  <td>@if (entityId() !== a.entityId) { <button class="button button--quiet" type="button" (click)="only(a)">Just this one</button> }</td>
                </tr>
              }
            </tbody>
          </table>
          <div class="actions">
            <button class="button button--quiet" type="button" (click)="go(pageNo() - 1)" [disabled]="loading() || pageNo() <= 1">Newer</button>
            <span class="note">Page {{ pageNo() }} of {{ pages() }} · {{ pg.totalCount }} entries</span>
            <button class="button button--quiet" type="button" (click)="go(pageNo() + 1)" [disabled]="loading() || pageNo() >= pages()">Older</button>
          </div>
        } @else {
          <p class="empty">Nothing recorded{{ entityType() ? ' for ' + name(entityType()!).toLowerCase() : '' }} yet. Changes appear here as they are saved.</p>
        }
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
    .nowrap { white-space: nowrap; }
    .changed { overflow-wrap: anywhere; max-inline-size: 28rem; }
  `
})
export class AuditLog {
  private readonly api = inject(SystemApi);
  private readonly session = inject(AdminSession);

  readonly page = signal<{ items: AuditEntry[]; totalCount: number } | null>(null);
  readonly problem = signal<string | null>(null);
  readonly forbidden = signal(false);
  readonly loading = signal(false);
  readonly pageNo = signal(1);
  readonly entityType = signal<string | null>(null);
  readonly entityId = signal<string | null>(null);
  /** Kinds the log has named that the build does not know yet, so the filter can reach them too. */
  private readonly seen = signal(new Set<string>());
  private readonly users = signal<Map<string, UserRecord>>(new Map());

  readonly types = computed(() => [...new Set([...RECORD_TYPES, ...this.seen()])].sort((a, b) => recordName(a).localeCompare(recordName(b))));
  readonly pages = computed(() => Math.max(1, Math.ceil((this.page()?.totalCount ?? 0) / 50)));

  readonly name = recordName;
  readonly action = actionName;
  readonly changed = changedNames;

  constructor() {
    void this.load();
    firstValueFrom(this.api.users()).then(list => this.users.set(new Map(list.map(u => [u.id, u]))), () => { /* names withheld */ });
  }

  setType(t: string): void { this.entityType.set(t || null); this.entityId.set(null); this.pageNo.set(1); void this.load(); }
  setId(id: string | null): void { this.entityId.set(id); this.pageNo.set(1); void this.load(); }
  only(a: AuditEntry): void { this.entityType.set(a.entityType); this.setId(a.entityId); }
  go(n: number): void { this.pageNo.set(n); void this.load(); }

  who(a: AuditEntry): string {
    if (!a.actorId) return 'The system';
    if (a.actorId === this.session.user()?.userId) return 'You';
    const u = this.users().get(a.actorId);
    return u ? u.displayName || u.email : 'An account';
  }

  link(a: AuditEntry): string | null { return adminLinkFor(a.entityType, a.entityId); }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }

  async load(): Promise<void> {
    this.problem.set(null);
    this.loading.set(true);
    try {
      const p = await firstValueFrom(this.api.audit({ entityType: this.entityType(), entityId: this.entityId() }, this.pageNo()));
      this.page.set(p);
      this.seen.update(s => { const n = new Set(s); p.items.forEach(a => n.add(a.entityType)); return n; });
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.forbidden.set(p.status === 403);
      this.problem.set(p.status === 403 ? 'Activity is for administrators.'
        : p.code === 'network.unavailable' ? 'The server could not be reached.'
        : p.detail || p.title || 'The activity could not be read.');
    } finally {
      this.loading.set(false);
    }
  }
}
