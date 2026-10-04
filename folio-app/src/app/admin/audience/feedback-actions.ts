import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AudienceApi, FeedbackAdmin } from './audience-api';

/**
 * What can be done to one piece of feedback, by its status. Pending: approve, reject with a
 * reason, have the model screen it. Published: withdraw with a reason. Any: record consent
 * that came by other means, delete. The reason is asked for inline, beside the button, and the
 * API's refusal is shown in the same place. Replying lives on the detail page, where the draft is.
 */
@Component({
  selector: 'folio-feedback-actions',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    @let f = item();
    <div class="actions">
      @if (f.status === 'Pending') {
        <button class="button" type="button" (click)="approve()" [disabled]="busy()">Approve</button>
        <button class="button button--quiet" type="button" (click)="ask('reject')" [disabled]="busy()">Reject</button>
        <button class="button button--quiet" type="button" (click)="screen()" [disabled]="busy()">Screen</button>
      }
      @if (f.status === 'Published') {
        <button class="button button--quiet" type="button" (click)="ask('withdraw')" [disabled]="busy()">Withdraw</button>
      }
      @if (!f.consentedAt) {
        <button class="button button--quiet" type="button" (click)="consent()" [disabled]="busy()">Record consent</button>
      }
      <button class="button button--danger" type="button" (click)="remove()" [disabled]="busy()">{{ confirming() ? 'Delete for good' : 'Delete' }}</button>
    </div>
    @if (asking(); as kind) {
      <form class="reason" (submit)="$event.preventDefault(); withReason(kind)">
        <label class="field">
          <span class="field__label">{{ kind === 'reject' ? 'Why it is rejected' : 'Why it comes down' }} <em>kept with the record</em></span>
          <input class="input" [value]="reason()" (input)="reason.set(asInput($event).value)" required autofocus />
        </label>
        <div class="actions">
          <button class="button" type="submit" [disabled]="!reason().trim() || busy()">{{ kind === 'reject' ? 'Reject' : 'Withdraw' }}</button>
          <button class="button button--quiet" type="button" (click)="asking.set(null)">Cancel</button>
        </div>
      </form>
    }
    @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
  `,
  styles: `
    :host { display: grid; gap: var(--folio-space-2); }
    .reason { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .button { min-block-size: 44px; }
    .button:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
  `
})
export class FeedbackActions {
  private readonly api = inject(AudienceApi);

  readonly item = input.required<FeedbackAdmin>();
  /** The item changed on the server; the owner of the list reloads. */
  readonly changed = output<void>();
  /** The item is gone; the owner of the list drops it. */
  readonly deleted = output<void>();

  readonly busy = signal(false);
  readonly asking = signal<'reject' | 'withdraw' | null>(null);
  readonly reason = signal('');
  readonly confirming = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  ask(kind: 'reject' | 'withdraw'): void { this.reason.set(''); this.asking.set(kind); this.note.set(null); }

  async approve(): Promise<void> { await this.run(() => this.api.moderate(this.item().content.id, true, null), 'Published.'); }

  async withReason(kind: 'reject' | 'withdraw'): Promise<void> {
    const id = this.item().content.id;
    const reason = this.reason().trim();
    const ok = await this.run(() => (kind === 'reject' ? this.api.moderate(id, false, reason) : this.api.withdraw(id, reason)), kind === 'reject' ? 'Rejected.' : 'Taken off the site.');
    if (ok) this.asking.set(null);
  }

  async screen(): Promise<void> {
    this.busy.set(true); this.note.set(null);
    try {
      const after = await firstValueFrom(this.api.screen(this.item().content.id));
      this.note.set({ text: after.screening ? `Screened: ${after.screening}${after.screeningNote ? ' — ' + after.screeningNote : ''}` : 'Screened; no outcome recorded.', bad: false });
      this.changed.emit();
    } catch (e) { this.fail(e); } finally { this.busy.set(false); }
  }

  async consent(): Promise<void> { await this.run(() => this.api.recordConsent(this.item().content.id), 'Consent recorded.'); }

  async remove(): Promise<void> {
    if (!this.confirming()) { this.confirming.set(true); this.note.set({ text: 'Once more to delete; it cannot be brought back.', bad: false }); return; }
    this.busy.set(true); this.note.set(null);
    try {
      await firstValueFrom(this.api.deleteFeedback(this.item().content.id));
      this.deleted.emit();
    } catch (e) { this.fail(e); this.confirming.set(false); } finally { this.busy.set(false); }
  }

  private async run(call: () => ReturnType<AudienceApi['moderate']>, done: string): Promise<boolean> {
    this.busy.set(true); this.note.set(null);
    try {
      await firstValueFrom(call());
      this.note.set({ text: done, bad: false });
      this.changed.emit();
      return true;
    } catch (e) { this.fail(e); return false; } finally { this.busy.set(false); }
  }

  private fail(e: unknown): void {
    const p = e as ApiProblem;
    this.note.set({ text: p.detail || p.title, bad: true });
  }
}
