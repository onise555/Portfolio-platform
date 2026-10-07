import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { SystemNav } from './system-nav';
import { OUTBOX_VIEWS, OutboxMessage, SystemApi } from './system-api';

/**
 * The outbox: every notice, sweep and side effect the system promised to deliver, and how that
 * promise is going. A message waits until the dispatcher delivers it, is retried with a widening
 * gap when a channel fails, and after five attempts is parked with its last error - which is
 * where a Telegram outage or an unset mail server shows up first.
 *
 * Owner-only, because payloads carry reset tokens and addresses; each payload opens in place,
 * formatted, rather than as one long line.
 */
@Component({
  selector: 'folio-admin-outbox',
  imports: [DatePipe, SystemNav],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Outbox</h1>
          <p class="screen__lead">What the system has promised to deliver, and how it is going.</p>
        </div>
        <button class="button button--quiet" type="button" (click)="load()">Read again</button>
      </header>
      <folio-system-nav />

      <div class="actions" role="tablist" aria-label="Which messages">
        @for (v of views; track v.key) {
          <button type="button" class="button" [class.button--quiet]="view() !== v.key" role="tab" [attr.aria-selected]="view() === v.key" (click)="show(v.key)">{{ v.label }}</button>
        }
      </div>

      @if (problem(); as p) {
        <p class="note note--bad" role="alert">{{ p }}</p>
      } @else if (page(); as pg) {
        @for (m of pg.items; track m.sequence) {
          <details class="message">
            <summary>
              <span class="state" [class.state--published]="!!m.processedAt">{{ m.processedAt ? 'delivered' : m.attempts >= 5 ? 'parked' : m.attempts ? 'retrying' : 'waiting' }}</span>
              <strong>{{ m.type }}</strong>
              <span class="note">{{ m.occurredAt | date: 'd MMM, HH:mm:ss' }}@if (m.attempts) { · {{ m.attempts }} {{ m.attempts === 1 ? 'attempt' : 'attempts' }} }@if (m.processedAt) { · done {{ m.processedAt | date: 'HH:mm:ss' }} }</span>
            </summary>
            @if (m.lastError) { <p class="note note--bad">{{ m.lastError }}</p> }
            <p class="note">Message <code>{{ m.messageId }}</code> · number {{ m.sequence }}</p>
            <pre class="payload">{{ pretty(m.payload) }}</pre>
          </details>
        } @empty {
          <p class="empty">{{ view() === 'parked' ? 'Nothing has given up.' : view() === 'pending' ? 'Nothing is waiting: everything promised has been delivered.' : 'The outbox is empty.' }}</p>
        }
        @if (pg.totalCount > 50) {
          <div class="actions">
            <button class="button button--quiet" type="button" (click)="go(pageNo() - 1)" [disabled]="pageNo() <= 1">Newer</button>
            <span class="note">Page {{ pageNo() }} of {{ pages() }}</span>
            <button class="button button--quiet" type="button" (click)="go(pageNo() + 1)" [disabled]="pageNo() >= pages()">Older</button>
          </div>
        }
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
    .message { padding: var(--folio-space-2) var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); }
    .message summary { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); align-items: center; cursor: pointer; min-block-size: 36px; }
    .message[open] { display: grid; gap: var(--folio-space-2); }
    .payload { margin: 0; padding: var(--folio-space-3); max-block-size: 24rem; overflow: auto; font-family: var(--folio-font-mono); font-size: 12px; background: var(--folio-bg); border-radius: var(--folio-radius-1); white-space: pre-wrap; overflow-wrap: anywhere; }
  `
})
export class Outbox {
  private readonly api = inject(SystemApi);

  readonly views = OUTBOX_VIEWS;
  readonly view = signal<string>('pending');
  readonly pageNo = signal(1);
  readonly page = signal<{ items: OutboxMessage[]; totalCount: number } | null>(null);
  readonly problem = signal<string | null>(null);
  readonly pages = computed(() => Math.max(1, Math.ceil((this.page()?.totalCount ?? 0) / 50)));

  constructor() { void this.load(); }

  show(view: string): void { this.view.set(view); this.pageNo.set(1); void this.load(); }
  go(n: number): void { this.pageNo.set(n); void this.load(); }

  async load(): Promise<void> {
    this.problem.set(null);
    try { this.page.set(await firstValueFrom(this.api.outbox(this.view(), this.pageNo()))); } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.problem.set(p.detail || p.title || 'The outbox could not be read.');
    }
  }

  pretty(payload: string): string {
    try { return JSON.stringify(JSON.parse(payload), null, 2); } catch { return payload; }
  }
}
