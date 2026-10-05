import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { SystemNav } from './system-nav';
import { AuditEntry, SystemApi, UserRecord, adminLinkFor } from './system-api';

/**
 * The audit log: every create, change and delete, written by the database interceptor rather
 * than by anyone remembering to - who did it, to what, which properties changed (never their
 * values), and when.
 *
 * Narrowed by kind from a list, and to one record by its row's own "only this" - an id is never
 * typed. A record that has a screen of its own links to it; who did it reads as the account's
 * name when the reader may list accounts, and as "an account" when not.
 */
@Component({
  selector: 'folio-admin-audit-log',
  imports: [DatePipe, RouterLink, SystemNav],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Audit log</h1>
          <p class="screen__lead">Every change, recorded as it was saved. Values are not kept, only the names of what changed.</p>
        </div>
      </header>
      <folio-system-nav />

      <div class="actions">
        <select class="input" style="inline-size:auto" aria-label="Kind of record" (change)="setType(asSelect($event).value)">
          <option value="" [selected]="!entityType()">Every kind of record</option>
          @for (t of types(); track t) { <option [value]="t" [selected]="t === entityType()">{{ t }}</option> }
        </select>
        @if (entityId()) {
          <span class="state">one {{ entityType() || 'record' }}</span>
          <button class="button button--quiet" type="button" (click)="setId(null)">Show all of this kind</button>
        }
      </div>

      @if (problem(); as p) {
        <p class="note note--bad" role="alert">{{ p }}</p>
      } @else if (page(); as pg) {
        @if (pg.items.length) {
          <table class="table">
            <thead><tr><th>When</th><th>Who</th><th>Did</th><th>To</th><th>Changed</th><th></th></tr></thead>
            <tbody>
              @for (a of pg.items; track a.sequence) {
                <tr>
                  <td class="nowrap">{{ a.at | date: 'd MMM yyyy, HH:mm:ss' }}</td>
                  <td>{{ who(a) }}</td>
                  <td><span class="state" [class.state--published]="a.action === 'Added'">{{ a.action }}</span></td>
                  <td>@if (link(a); as l) { <a [routerLink]="l">{{ a.entityType }}</a> } @else { {{ a.entityType }} }</td>
                  <td class="changed">{{ a.changedProperties || '—' }}</td>
                  <td>@if (entityId() !== a.entityId) { <button class="button button--quiet" type="button" (click)="only(a)">Only this</button> }</td>
                </tr>
              }
            </tbody>
          </table>
          <div class="actions">
            <button class="button button--quiet" type="button" (click)="go(pageNo() - 1)" [disabled]="pageNo() <= 1">Newer</button>
            <span class="note">Page {{ pageNo() }} of {{ pages() }} · {{ pg.totalCount }} entries</span>
            <button class="button button--quiet" type="button" (click)="go(pageNo() + 1)" [disabled]="pageNo() >= pages()">Older</button>
          </div>
        } @else {
          <p class="empty">Nothing recorded{{ entityType() ? ' for ' + entityType() : '' }}.</p>
        }
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
    .nowrap { white-space: nowrap; }
    .changed { font-family: var(--folio-font-mono); font-size: 12px; overflow-wrap: anywhere; max-inline-size: 28rem; }
  `
})
export class AuditLog {
  private readonly api = inject(SystemApi);

  readonly page = signal<{ items: AuditEntry[]; totalCount: number } | null>(null);
  readonly problem = signal<string | null>(null);
  readonly pageNo = signal(1);
  readonly entityType = signal<string | null>(null);
  readonly entityId = signal<string | null>(null);
  /** Every kind seen so far, so the list grows as the owner pages rather than being a guess. */
  private readonly seen = signal(new Set<string>());
  private readonly users = signal<Map<string, UserRecord>>(new Map());

  readonly types = computed(() => [...this.seen()].sort());
  readonly pages = computed(() => Math.max(1, Math.ceil((this.page()?.totalCount ?? 0) / 50)));

  constructor() {
    void this.load();
    firstValueFrom(this.api.users()).then(list => this.users.set(new Map(list.map(u => [u.id, u]))), () => { /* names withheld */ });
  }

  setType(t: string): void { this.entityType.set(t || null); this.entityId.set(null); this.pageNo.set(1); void this.load(); }
  setId(id: string | null): void { this.entityId.set(id); this.pageNo.set(1); void this.load(); }
  only(a: AuditEntry): void { this.entityType.set(a.entityType); this.setId(a.entityId); }
  go(n: number): void { this.pageNo.set(n); void this.load(); }

  who(a: AuditEntry): string {
    if (!a.actorId) return 'the system';
    const u = this.users().get(a.actorId);
    return u ? u.displayName || u.email : 'an account';
  }

  link(a: AuditEntry): string | null { return adminLinkFor(a.entityType, a.entityId); }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }

  private async load(): Promise<void> {
    this.problem.set(null);
    try {
      const p = await firstValueFrom(this.api.audit({ entityType: this.entityType(), entityId: this.entityId() }, this.pageNo()));
      this.page.set(p);
      this.seen.update(s => { const n = new Set(s); p.items.forEach(a => n.add(a.entityType)); return n; });
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.problem.set(p.detail || p.title || 'The audit log could not be read.');
    }
  }
}
