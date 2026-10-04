import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Page } from '../../core/api/models';
import { Remote, RemoteNote, load, loading, ready } from './remote';
import { AuditEntry, OutboxMessage, OutboxView, SystemApi } from './system-api';

type Tab = 'audit' | 'outbox';

/**
 * What the system recorded about itself. The audit log: every create, update and delete, from
 * the change tracker, with what changed; filtered by entity type and id, paged. The outbox:
 * what is queued to go out, what went, and what is parked with the error that parked it.
 * Payloads carry tokens, which is why this is the owner's screen alone.
 */
@Component({
  selector: 'folio-admin-audit',
  imports: [DatePipe, RemoteNote],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Audit and outbox</h1>
          <p class="screen__lead">Every change, recorded as it happened; every message, queued, sent or parked with its error.</p>
        </div>
      </header>

      <div class="tabs" role="tablist" aria-label="Audit and outbox">
        <button type="button" role="tab" class="tab" [attr.aria-selected]="tab() === 'audit'" (click)="tab.set('audit')">Audit log</button>
        <button type="button" role="tab" class="tab" [attr.aria-selected]="tab() === 'outbox'" (click)="tab.set('outbox')">Outbox</button>
      </div>

      @switch (tab()) {
        @case ('audit') {
          <section class="panel" role="tabpanel">
            <form class="filters" (submit)="searchAudit($event)">
              <label class="field">
                <span class="field__label">Entity type <em>WorkItem, Portfolio, User, MediaAsset…</em></span>
                <input class="input" [value]="entityType()" (input)="entityType.set(val($event))" list="entity-types" />
                <datalist id="entity-types">
                  @for (t of knownTypes; track t) { <option [value]="t"></option> }
                </datalist>
              </label>
              <label class="field">
                <span class="field__label">Entity id</span>
                <input class="input input--mono" [value]="entityId()" (input)="entityId.set(val($event))" />
              </label>
              <div class="actions">
                <button class="button" type="submit" [disabled]="audit().state === 'loading'">Filter</button>
                <button class="button button--quiet" type="button" (click)="clearAudit()" [disabled]="!entityType() && !entityId()">Clear</button>
              </div>
            </form>

            <folio-remote-note [remote]="audit()" what="the log" (retry)="loadAudit()" />
            @if (ready(audit()); as page) {
              @if (page.items.length) {
                <table class="table">
                  <thead><tr><th>#</th><th>When</th><th>Action</th><th>Entity</th><th>Changed</th><th>By</th></tr></thead>
                  <tbody>
                    @for (e of page.items; track e.sequence) {
                      <tr>
                        <td>{{ e.sequence }}</td>
                        <td class="nowrap">{{ e.at | date: 'd MMM yyyy, HH:mm:ss' }}</td>
                        <td><span class="state" [class.state--published]="e.action !== 'Modified'">{{ e.action }}</span></td>
                        <td>{{ e.entityType }}<br /><button type="button" class="idlink" (click)="filterTo(e)" [title]="'Only this ' + e.entityType">{{ short(e.entityId) }}</button></td>
                        <td class="changed">{{ e.changedProperties || '—' }}</td>
                        <td class="mono">{{ e.actorId ? short(e.actorId) : 'system' }}</td>
                      </tr>
                    }
                  </tbody>
                </table>
                <nav class="pager" aria-label="Pages">
                  <button class="button button--quiet" type="button" (click)="auditPage.set(page.pageNumber - 1); loadAudit()" [disabled]="!page.hasPrevious">Newer</button>
                  <span class="note">Page {{ page.pageNumber }} of {{ page.totalPages }} · {{ page.totalCount }} entries</span>
                  <button class="button button--quiet" type="button" (click)="auditPage.set(page.pageNumber + 1); loadAudit()" [disabled]="!page.hasNext">Older</button>
                </nav>
              } @else {
                <p class="empty">Nothing recorded for that filter.</p>
              }
            }
          </section>
        }

        @case ('outbox') {
          <section class="panel" role="tabpanel">
            <div class="filters">
              <label class="field">
                <span class="field__label">Show</span>
                <select class="input" [value]="view()" (change)="setView(val($event))">
                  <option value="pending">Pending: waiting to go out</option>
                  <option value="parked">Parked: gave up, with the error</option>
                  <option value="all">All, delivered included</option>
                </select>
              </label>
            </div>

            <folio-remote-note [remote]="outbox()" what="the outbox" (retry)="loadOutbox()" />
            @if (ready(outbox()); as page) {
              @if (page.items.length) {
                <table class="table">
                  <thead><tr><th>#</th><th>Type</th><th>Occurred</th><th>State</th><th>Attempts</th><th>Payload</th></tr></thead>
                  <tbody>
                    @for (m of page.items; track m.sequence) {
                      <tr>
                        <td>{{ m.sequence }}</td>
                        <td>{{ m.type }}</td>
                        <td class="nowrap">{{ m.occurredAt | date: 'd MMM, HH:mm:ss' }}</td>
                        <td>
                          @if (m.processedAt) {
                            <span class="state state--published">delivered</span><br /><small class="note">{{ m.processedAt | date: 'd MMM, HH:mm:ss' }}</small>
                          } @else if (view() === 'parked') {
                            <span class="state state--bad">parked</span>
                          } @else {
                            <span class="state">pending</span>
                          }
                          @if (m.lastError) { <p class="note note--bad error">{{ m.lastError }}</p> }
                        </td>
                        <td>{{ m.attempts }}</td>
                        <td>
                          <details class="payload">
                            <summary>{{ m.payload.length }} chars</summary>
                            <pre>{{ pretty(m.payload) }}</pre>
                          </details>
                        </td>
                      </tr>
                    }
                  </tbody>
                </table>
                <nav class="pager" aria-label="Pages">
                  <button class="button button--quiet" type="button" (click)="outboxPage.set(page.pageNumber - 1); loadOutbox()" [disabled]="!page.hasPrevious">Previous</button>
                  <span class="note">Page {{ page.pageNumber }} of {{ page.totalPages }} · {{ page.totalCount }} messages</span>
                  <button class="button button--quiet" type="button" (click)="outboxPage.set(page.pageNumber + 1); loadOutbox()" [disabled]="!page.hasNext">Next</button>
                </nav>
              } @else {
                <p class="empty">{{ view() === 'parked' ? 'Nothing is parked.' : view() === 'pending' ? 'Nothing is waiting.' : 'The outbox is empty.' }}</p>
              }
            }
          </section>
        }
      }
    </div>
  `,
  styles: `
    .tabs { display: flex; gap: var(--folio-space-1); border-block-end: 1px solid var(--folio-border); }
    .tab { font: inherit; font-size: var(--folio-step--1); background: none; border: 0; border-block-end: 2px solid transparent; padding: 0 var(--folio-space-3); min-block-size: 44px; color: var(--folio-text-muted); cursor: pointer; }
    .tab[aria-selected="true"] { color: var(--folio-text); border-block-end-color: var(--folio-text); font-weight: 500; }
    .tab:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; }
    .filters { display: grid; gap: var(--folio-space-3); align-items: end; }
    @media (min-width: 720px) { .filters { grid-template-columns: 1fr 1fr auto; } }
    .nowrap { white-space: nowrap; }
    .mono { font-family: var(--folio-font-mono); font-size: var(--folio-step--1); }
    .changed { max-inline-size: 24rem; overflow-wrap: anywhere; }
    .idlink { font: inherit; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); color: var(--folio-text-muted); background: none; border: 0; padding: 0; min-block-size: 32px; cursor: pointer; text-decoration: underline; text-underline-offset: 0.18em; }
    .idlink:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    .pager { display: flex; gap: var(--folio-space-3); align-items: center; justify-content: space-between; }
    .state--bad { color: var(--folio-accent); border-color: var(--folio-accent); }
    .error { max-inline-size: 28rem; overflow-wrap: anywhere; margin-block-start: var(--folio-space-1); }
    .payload summary { cursor: pointer; min-block-size: 44px; display: flex; align-items: center; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .payload summary:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    .payload pre { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); white-space: pre-wrap; overflow-wrap: anywhere; max-inline-size: 36rem; max-block-size: 20rem; overflow: auto; }
    .button { min-block-size: 44px; }
    .button:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .input { min-block-size: 44px; }
  `
})
export class Audit {
  private readonly api = inject(SystemApi);

  readonly ready = ready;
  readonly tab = signal<Tab>('audit');
  readonly knownTypes = ['Portfolio', 'WorkItem', 'MediaAsset', 'MediaCollection', 'User', 'Feedback', 'ShareLink', 'Theme', 'Page', 'Thread', 'Redirect', 'NotificationSettings', 'SiteSettings', 'Discipline', 'Technology', 'Tag'];

  // --- audit
  readonly entityType = signal('');
  readonly entityId = signal('');
  readonly auditPage = signal(1);
  readonly audit = signal<Remote<Page<AuditEntry>>>(loading);

  // --- outbox
  readonly view = signal<OutboxView>('pending');
  readonly outboxPage = signal(1);
  readonly outbox = signal<Remote<Page<OutboxMessage>>>(loading);

  constructor() {
    this.loadAudit();
    this.loadOutbox();
  }

  val(e: Event): string { return (e.target as HTMLInputElement).value; }
  short(id: string): string { return id.length > 12 ? id.slice(0, 8) + '…' : id; }
  pretty(payload: string): string {
    try { return JSON.stringify(JSON.parse(payload), null, 2); } catch { return payload; }
  }

  loadAudit(): void {
    void load(this.audit, this.api.audit({ entityType: this.entityType().trim(), entityId: this.entityId().trim(), page: this.auditPage(), size: 25 }));
  }
  searchAudit(e: Event): void {
    e.preventDefault();
    this.auditPage.set(1);
    this.loadAudit();
  }
  clearAudit(): void {
    this.entityType.set('');
    this.entityId.set('');
    this.auditPage.set(1);
    this.loadAudit();
  }
  filterTo(entry: AuditEntry): void {
    this.entityType.set(entry.entityType);
    this.entityId.set(entry.entityId);
    this.auditPage.set(1);
    this.loadAudit();
  }

  loadOutbox(): void {
    void load(this.outbox, this.api.outbox(this.view(), this.outboxPage(), 25));
  }
  setView(v: string): void {
    this.view.set(v === 'parked' || v === 'all' ? v : 'pending');
    this.outboxPage.set(1);
    this.loadOutbox();
  }
}
