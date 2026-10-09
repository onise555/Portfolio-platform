import { AdminConfirm } from '../shared/confirm';
import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, inject, input, output, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { count } from '../shared/plural';
import { FeedbackApi, FeedbackAuthor, FeedbackAuthorExport, kindLabel } from './feedback-api';

/**
 * What a person who left feedback can ask for: a copy of everything held about them, or for
 * it to be gone. The request arrives as an email to the owner, because feedback is left
 * without an account, so the owner gives the address the request came from - on an item's page
 * it is already filled in.
 *
 * Nothing is handed over or erased blind: "Look it up" lists every record held for the address,
 * each a link to the item, and only then can the list be saved as the JSON file that goes back
 * to the person, or erased. Erasure deletes the records, the words included (a testimonial
 * often names its own author), asks first, and then says how many went - the sentence the owner
 * sends back.
 */
@Component({
  selector: 'folio-admin-feedback-author-rights',
  imports: [RouterLink, DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <section class="rights" [class.panel]="framed()">
    @if (heading()) { <h2 class="panel__title">{{ heading() }}</h2> }
    <p class="field__help">For a request from the person who wrote it: a copy of what is held, or erasure. Erasure deletes the records, words included; withdrawing only takes one off the site.</p>
    @if (!author()) {
      @if (people().length) {
        <label class="field">
          <span class="field__label">Who asked <em>everyone who left an address, newest first</em></span>
          <select class="input" (change)="pick($event)">
            <option value="" [selected]="!isPerson(email())">Choose a person…</option>
            @for (p of people(); track p.email) {
              <option [value]="p.email" [selected]="p.email === email()">{{ p.name }} · {{ p.email }} · {{ records(p.count) }}, last {{ p.latestAt | date: 'd MMM yyyy' }}</option>
            }
          </select>
        </label>
      }
      <label class="field">
        <span class="field__label">{{ people().length ? 'Or the address the request came from' : 'The address the request came from' }}</span>
        <input class="input" type="email" autocomplete="off" [value]="email()" (input)="setEmail($event)" />
      </label>
    } @else {
      <p class="note">Records held for <strong>{{ email() }}</strong>.</p>
    }
    <div class="actions">
      <button class="button button--quiet" type="button" (click)="lookUp()" [disabled]="!valid() || busy()">{{ held() ? 'Look again' : 'Look it up' }}</button>
    </div>

    @if (held(); as h) {
      @if (h.count) {
        <ul class="held">
          @for (e of h.entries; track e.feedbackId) {
            <li><a [routerLink]="['/admin/feedback', e.feedbackId]">{{ e.body }}</a>
              <small class="note"> · {{ kind(e.kind) }} · {{ e.submittedAt | date: 'd MMM yyyy' }}</small></li>
          }
        </ul>
        <div class="actions">
          <button class="button button--quiet" type="button" (click)="save(h)" [disabled]="busy()">Save the copy as a file</button>
          <button class="button button--danger" type="button" (click)="askErase(h.count)" [disabled]="busy()">Erase {{ records(h.count) }}</button>
        </div>
      } @else {
        <p class="note">Nothing is held for this address. Saved as a file, that is a complete answer.</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="save(h)">Save the answer as a file</button></div>
      }
    }
    @if (note(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
    </section>
  `,
  styles: `
    .rights { display: grid; gap: var(--folio-space-3); }
    .held { margin: 0; padding-inline-start: 1.2em; display: grid; gap: var(--folio-space-2); font-size: var(--folio-step--1); }
    .held a { overflow-wrap: anywhere; }
  `
})
export class FeedbackAuthorRights {
  /** Questions before a click that cannot be taken back, asked in the shell's dialog. */
  private readonly dialog = inject(AdminConfirm);

  private readonly api = inject(FeedbackApi);
  private readonly session = inject(AdminSession);

  /** Filled from the item being read; empty on the inbox, where the owner gives the address. */
  readonly author = input<string | null | undefined>(null);
  readonly heading = input<string | null>('A person’s data');
  /** False when a surrounding panel already draws the frame. */
  readonly framed = input(true);
  /** How many records went, after an erasure. */
  readonly erased = output<number>();

  readonly email = signal('');
  /** The people who left an address, for the inbox's picker; read once, empty on an item's page. */
  readonly people = signal<FeedbackAuthor[]>([]);
  readonly busy = signal(false);
  readonly held = signal<FeedbackAuthorExport | null>(null);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);

  readonly kind = kindLabel;

  constructor() {
    effect(() => {
      this.email.set(this.author() ?? '');
      this.held.set(null);
    });
    effect(() => {
      const id = this.session.portfolio()?.id;
      if (!id || untracked(() => this.author())) return;
      firstValueFrom(this.api.authors(id)).then(p => this.people.set(p), () => { /* the address field stands alone */ });
    });
  }

  isPerson(email: string): boolean { return this.people().some(p => p.email === email); }

  /** A person picked from the list: their records are looked up at once. */
  pick(e: Event): void {
    const value = (e.target as HTMLSelectElement).value;
    this.email.set(value);
    this.held.set(null);
    this.note.set(null);
    if (value) void this.lookUp();
  }

  valid(): boolean {
    return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(this.email().trim());
  }

  records(n: number): string { return count(n, 'record'); }

  setEmail(e: Event): void {
    this.email.set((e.target as HTMLInputElement).value);
    this.held.set(null);
    this.note.set(null);
  }

  async lookUp(): Promise<void> {
    const id = this.session.portfolio()?.id;
    const email = this.email().trim();
    if (!id || !this.valid()) return;
    await this.run(async () => {
      this.held.set(await firstValueFrom(this.api.exportAuthor(id, email)));
    });
  }

  save(data: FeedbackAuthorExport): void {
    const blob = new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `feedback-${data.email.replace(/[^a-z0-9.@_-]+/gi, '_')}.json`;
    a.click();
    URL.revokeObjectURL(url);
    this.note.set({ text: data.count ? `${count(data.count, 'record')} saved as a file.` : 'Saved as a file.', bad: false });
  }

  async askErase(n: number): Promise<void> {
    const yes = await this.dialog.ask({
      title: `Erase ${this.records(n)}?`,
      text: 'The words, the name and the address go for good, from the inbox and from the site. Save the copy first if they asked for one.',
      yes: 'Erase', danger: true
    });
    if (yes) await this.erase();
  }

  async erase(): Promise<void> {
    const id = this.session.portfolio()?.id;
    const email = this.email().trim();
    if (!id || !this.valid()) return;
    await this.run(async () => {
      const n = await firstValueFrom(this.api.eraseAuthor(id, email));
      this.held.set(null);
      this.note.set({ text: n ? `${count(n, 'record')} erased.` : 'Nothing was held for this address.', bad: false });
      this.erased.emit(n);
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
