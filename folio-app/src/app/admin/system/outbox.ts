import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { count } from '../shared/plural';
import { OUTBOX_VIEWS, OutboxMessage, SystemApi, eventName, maskedPayload } from './system-api';

import { SectionTabs } from '../shared/section-tabs';
/** OutboxOptions.MaxAttempts: after this many failures the dispatcher parks a message. */
const MAX_ATTEMPTS = 5;

/** The message as the API sends it, and the parking time it will send once the server has it. */
type Message = OutboxMessage & { parkedAt?: string | null };

/**
 * Delivery: every notice, sweep and side effect the system promised to deliver, and how that
 * promise is going. A message waits until the dispatcher delivers it, is retried with a widening
 * gap when a channel fails, and after five attempts is parked with its last error - which is
 * where a Telegram outage or an unset mail server shows up first.
 *
 * Each message reads as what happened ("A share link was opened"), with its state and its last
 * error; the ids, the event's code name and the payload are under Details, with every
 * credential-shaped value hidden. A parked or failing message can be sent round again once the
 * cause is fixed, one at a time or - on the "Gave up" view - all of them. Administrator-only,
 * because payloads carry reset tokens and addresses.
 */
@Component({
  selector: 'folio-admin-outbox',
  imports: [SectionTabs, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Delivery</h1>
          <p class="screen__lead">What the system has promised to deliver - notices, emails, messages - and how it is going.</p>
        </div>
        <button class="button button--quiet" type="button" (click)="load()" [disabled]="loading()">{{ loading() ? 'Refreshing…' : 'Refresh' }}</button>
      </header>
      <folio-admin-tabs />

      <div class="actions" role="tablist" aria-label="Which messages">
        @for (v of views; track v.key) {
          <button type="button" class="button" [class.button--quiet]="view() !== v.key" role="tab" [attr.aria-selected]="view() === v.key" (click)="show(v.key)">{{ v.label }}</button>
        }
        @if (view() === 'parked' && retryable().length) {
          <button class="button button--quiet" type="button" (click)="retryAll()" [disabled]="!!retrying()">{{ retrying() === 'all' ? 'Trying again…' : 'Retry all that gave up' }}</button>
        }
      </div>
      @if (note(); as n) { <p class="note" [class.note--ok]="!n.bad" [class.note--bad]="n.bad" role="status">{{ n.text }}</p> }

      @if (problem(); as p) {
        <p class="note note--bad" role="alert">{{ p }}</p>
        @if (!forbidden()) { <div class="actions"><button class="button button--quiet" type="button" (click)="load()">Try again</button></div> }
      } @else if (page(); as pg) {
        @for (m of pg.items; track m.sequence) {
          <details class="message">
            <summary>
              <span class="state" [class.state--published]="!!m.processedAt">{{ stateOf(m) }}</span>
              <strong>{{ event(m.type) }}</strong>
              <span class="note">{{ m.occurredAt | date: 'd MMM, HH:mm:ss' }}@if (m.attempts) { · {{ tries(m.attempts) }} }@if (m.processedAt) { · delivered {{ m.processedAt | date: 'HH:mm:ss' }} }@if (m.parkedAt) { · gave up {{ m.parkedAt | date: 'd MMM, HH:mm' }} }</span>
            </summary>
            @if (m.lastError) { <p class="note note--bad">Last error: {{ m.lastError }}</p> }
            @if (canRetry(m)) {
              <div class="actions">
                <button class="button" type="button" (click)="retry(m)" [disabled]="!!retrying()">{{ retrying() === m.messageId ? 'Trying again…' : 'Try again' }}</button>
                <span class="field__help">Sends it once more now. Fix what the error names first, or it will fail the same way.</span>
              </div>
            }
            @if (rowNotes()[m.messageId]; as n) { <p class="note" [class.note--ok]="!n.bad" [class.note--bad]="n.bad" role="status">{{ n.text }}</p> }
            <details class="details">
              <summary>Details</summary>
              <dl class="facts">
                <dt>Event</dt><dd><code>{{ m.type }}</code></dd>
                <dt>Message</dt><dd><code>{{ m.messageId }}</code></dd>
                <dt>Number</dt><dd>{{ m.sequence }}</dd>
              </dl>
              <pre class="payload">{{ payload(m.payload) }}</pre>
            </details>
          </details>
        } @empty {
          <p class="empty">{{ view() === 'parked' ? 'Nothing has given up. Everything that failed is still being retried, or got through.' : view() === 'pending' ? 'Nothing is waiting: everything promised has been delivered.' : 'Nothing has been sent yet. Notices appear here as the site raises them.' }}</p>
        }
        @if (pg.totalCount > 50) {
          <div class="actions">
            <button class="button button--quiet" type="button" (click)="go(pageNo() - 1)" [disabled]="loading() || pageNo() <= 1">Newer</button>
            <span class="note">Page {{ pageNo() }} of {{ pages() }}</span>
            <button class="button button--quiet" type="button" (click)="go(pageNo() + 1)" [disabled]="loading() || pageNo() >= pages()">Older</button>
          </div>
        }
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
    .message { padding: var(--folio-space-2) var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-surface); }
    .message > summary { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); align-items: center; cursor: pointer; min-block-size: 36px; }
    .message[open] { display: grid; gap: var(--folio-space-2); }
    .details > summary { cursor: pointer; font-size: var(--folio-step--1); color: var(--folio-text-muted); min-block-size: 32px; display: flex; align-items: center; }
    .details[open] { display: grid; gap: var(--folio-space-2); }
    .facts { display: grid; grid-template-columns: max-content minmax(0, 1fr); gap: var(--folio-space-1) var(--folio-space-4); margin: 0; font-size: var(--folio-step--1); }
    .facts dt { color: var(--folio-text-muted); }
    .facts dd { margin: 0; overflow-wrap: anywhere; }
    .payload { margin: 0; padding: var(--folio-space-3); max-block-size: 24rem; overflow: auto; font-family: var(--folio-font-mono); font-size: 12px; background: var(--folio-bg); border-radius: var(--folio-radius-1); white-space: pre-wrap; overflow-wrap: anywhere; }
  `
})
export class Outbox {
  private readonly api = inject(SystemApi);

  readonly views = OUTBOX_VIEWS;
  readonly view = signal<string>('pending');
  readonly pageNo = signal(1);
  readonly page = signal<{ items: Message[]; totalCount: number } | null>(null);
  readonly problem = signal<string | null>(null);
  readonly forbidden = signal(false);
  readonly loading = signal(false);
  readonly retrying = signal<string | null>(null);
  readonly rowNotes = signal<Record<string, { text: string; bad: boolean } | undefined>>({});
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  readonly pages = computed(() => Math.max(1, Math.ceil((this.page()?.totalCount ?? 0) / 50)));
  readonly retryable = computed(() => (this.page()?.items ?? []).filter(m => this.parked(m)));

  readonly event = eventName;
  readonly payload = maskedPayload;

  constructor() { void this.load(); }

  show(view: string): void { this.view.set(view); this.pageNo.set(1); this.note.set(null); void this.load(); }
  go(n: number): void { this.pageNo.set(n); void this.load(); }

  async load(): Promise<void> {
    this.problem.set(null);
    this.loading.set(true);
    this.rowNotes.set({});
    try { this.page.set(await firstValueFrom(this.api.outbox(this.view(), this.pageNo()))); } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.forbidden.set(p.status === 403);
      this.problem.set(p.status === 403 ? 'Delivery is for administrators: messages carry addresses and reset links.'
        : p.code === 'network.unavailable' ? 'The server could not be reached.'
        : p.detail || p.title || 'The messages could not be read.');
    } finally {
      this.loading.set(false);
    }
  }

  /** Parked by the server's own record when it sends one; until then, by the attempt count. */
  parked(m: Message): boolean {
    return 'parkedAt' in m ? !!m.parkedAt : !m.processedAt && m.attempts >= MAX_ATTEMPTS;
  }

  stateOf(m: Message): string {
    return m.processedAt ? 'Delivered' : this.parked(m) ? 'Gave up' : m.attempts ? 'Retrying' : 'Waiting';
  }

  /** Parked, or failing and waiting out its backoff: worth a nudge. */
  canRetry(m: Message): boolean {
    return !m.processedAt && (this.parked(m) || m.attempts > 0);
  }

  tries(n: number): string { return count(n, 'attempt'); }

  async retry(m: Message): Promise<void> {
    if (this.retrying()) return;
    this.retrying.set(m.messageId);
    this.note.set(null);
    try {
      await firstValueFrom(this.api.retryOutbox(m.messageId));
      this.setRow(m.messageId, 'Sent round again. Refresh in a moment to see how it went.', false);
    } catch (e) {
      this.setRow(m.messageId, this.refusal(e as ApiProblem), true);
    } finally {
      this.retrying.set(null);
    }
  }

  async retryAll(): Promise<void> {
    const all = this.retryable();
    if (!all.length || this.retrying()) return;
    this.retrying.set('all');
    this.note.set(null);
    let sent = 0;
    const failed: string[] = [];
    for (const m of all) {
      try {
        await firstValueFrom(this.api.retryOutbox(m.messageId));
        sent++;
      } catch (e) {
        failed.push(m.messageId);
        this.setRow(m.messageId, this.refusal(e as ApiProblem), true);
      }
    }
    this.retrying.set(null);
    this.note.set(failed.length
      ? { text: `${count(sent, 'message')} sent round again; ${count(failed.length, 'message')} could not be - each says why.`, bad: true }
      : { text: `${count(sent, 'message')} sent round again. Refresh in a moment to see how they went.`, bad: false });
  }

  private refusal(p: ApiProblem): string {
    switch (p.code) {
      case 'outbox.already_processed': return 'This was delivered already; sending it again would deliver it twice.';
      case 'outbox.redacted': return 'This carried a reset link or code, which was cleared when it gave up. Ask for a new one instead.';
      case 'outbox.not_found': return 'This message is no longer in the outbox. Refresh the list.';
      default: return p.status === 404 || p.status === 405 ? 'This server cannot retry messages yet.' : p.detail || p.title || 'It could not be sent again.';
    }
  }

  private setRow(id: string, text: string, bad: boolean): void {
    this.rowNotes.update(n => ({ ...n, [id]: { text, bad } }));
  }
}
