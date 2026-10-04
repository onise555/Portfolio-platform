import { ChangeDetectionStrategy, Component, effect, inject, input, output, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { FeedbackApi } from './feedback-api';

/**
 * What a person who left feedback can ask for: a copy of everything held about them, or for
 * it to be gone. The request arrives as an email to the owner, because feedback is left
 * without an account, so the owner types the address the request came from and acts on it.
 *
 * The export is handed over as the JSON file the API answers, saved to disk, since that is
 * the form it goes back to the person in. Erasure deletes every record with that address,
 * the body included (a testimonial often names its own author), so it asks twice and then
 * says how many records went, which is the sentence the owner sends back.
 */
@Component({
  selector: 'folio-admin-feedback-author-rights',
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="panel">
      <h2 class="panel__title">{{ heading() }}</h2>
      <p class="field__help">For a request from the person who wrote it: a copy of what is held, or erasure. Erasure deletes the records, words included; withdrawing only takes one off the site.</p>
      <label class="field">
        <span class="field__label">Their email address</span>
        <input class="input" type="email" autocomplete="off" [value]="email()" (input)="setEmail($event)" />
      </label>
      <div class="actions">
        <button class="button button--quiet" type="button" (click)="exportAll()" [disabled]="!valid() || busy()">Export everything from this author</button>
        @if (confirming()) {
          <button class="button button--danger" type="button" (click)="erase()" [disabled]="busy()">Yes, erase every record from {{ email() }}</button>
          <button class="button button--quiet" type="button" (click)="confirming.set(false)">Keep them</button>
        } @else {
          <button class="button button--danger" type="button" (click)="confirming.set(true)" [disabled]="!valid() || busy()">Erase this author</button>
        }
      </div>
      @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
    </section>
  `
})
export class FeedbackAuthorRights {
  private readonly api = inject(FeedbackApi);
  private readonly session = inject(AdminSession);

  /** Prefilled from the item being read; empty on the inbox. */
  readonly author = input<string | null | undefined>(null);
  readonly heading = input('A person’s data');
  /** How many records went, after an erasure. */
  readonly erased = output<number>();

  readonly email = signal('');
  readonly busy = signal(false);
  readonly confirming = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  constructor() {
    effect(() => this.email.set(this.author() ?? ''));
  }

  valid(): boolean {
    return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(this.email().trim());
  }

  setEmail(e: Event): void {
    this.email.set((e.target as HTMLInputElement).value);
    this.confirming.set(false);
    this.note.set(null);
  }

  async exportAll(): Promise<void> {
    const id = this.session.portfolio()?.id;
    const email = this.email().trim();
    if (!id || !this.valid()) return;
    await this.run(async () => {
      const data = await firstValueFrom(this.api.exportAuthor(id, email));
      const blob = new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' });
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = `feedback-${email.replace(/[^a-z0-9.@_-]+/gi, '_')}.json`;
      a.click();
      URL.revokeObjectURL(url);
      this.note.set({
        text: data.count
          ? `${data.count} ${data.count === 1 ? 'record' : 'records'} saved as a file.`
          : 'Nothing is held for this address. The file says so; that is a complete answer.',
        bad: false
      });
    });
  }

  async erase(): Promise<void> {
    const id = this.session.portfolio()?.id;
    const email = this.email().trim();
    if (!id || !this.valid()) return;
    await this.run(async () => {
      const count = await firstValueFrom(this.api.eraseAuthor(id, email));
      this.confirming.set(false);
      this.note.set({ text: count ? `${count} ${count === 1 ? 'record' : 'records'} erased.` : 'Nothing was held for this address.', bad: false });
      this.erased.emit(count);
    });
  }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.note.set(null);
    try {
      await work();
    } catch (e) {
      const p = e as Partial<ApiProblem>;
      this.note.set({ text: p.detail || p.title || 'That did not go through.', bad: true });
    } finally {
      this.busy.set(false);
    }
  }
}
