import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { AudienceApi, Conversation, PendingAction } from './audience-api';
import { Transcript } from './transcript';

const KEY = 'folio.copilot';

/**
 * The owner's copilot: the same assistant a visitor gets, with the owner's face because the
 * owner is asking. A conversation is started with a session key this page mints and keeps in
 * the tab, so a reload resumes it; the API decides the face. The answer streams in sentence by
 * sentence; an action the copilot proposes waits here until it is confirmed or rejected and
 * runs through the ordinary handler, never a second path. Hand-off files the exchange into the
 * moderation queue, as a visitor's would be; ending the conversation forgets it.
 */
@Component({
  selector: 'folio-admin-copilot',
  imports: [RouterLink, Transcript],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <p><a routerLink="/admin/conversations">Back to the conversations</a></p>
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Copilot</h1>
          <p class="screen__lead">Ask about the portfolio, or ask for something to be done; anything that changes the site waits for your word.</p>
        </div>
        @if (conversation(); as c) {
          <div class="actions">
            <span class="state">{{ c.face }}</span>
            <button class="button button--quiet" type="button" (click)="end()" [disabled]="busy()">End and forget</button>
          </div>
        }
      </header>

      @if (conversation(); as c) {
        <section class="panel">
          <folio-transcript [conversation]="live()">
            @if (c.pending && !c.pending.outcome) {
              <div actions class="actions">
                <button class="button" type="button" (click)="confirm()" [disabled]="busy()">Confirm</button>
                <button class="button button--quiet" type="button" (click)="reject()" [disabled]="busy()">Reject</button>
              </div>
            }
          </folio-transcript>
          @if (streaming(); as s) { <p class="turn-live">{{ s }}</p> }
        </section>

        <form class="panel" (submit)="$event.preventDefault(); send()">
          <label class="field">
            <span class="field__label">Your message</span>
            <textarea class="input input--area" [value]="text()" (input)="text.set(asArea($event).value)" rows="3" (keydown.control.enter)="send()"></textarea>
          </label>
          <div class="actions">
            <button class="button" type="submit" [disabled]="!text().trim() || busy()">{{ busy() ? 'Thinking…' : 'Send' }}</button>
            <label class="check"><input type="checkbox" [checked]="stream()" (change)="stream.set(asInput($event).checked)" /> Stream the answer</label>
            @if (note(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
          </div>
        </form>

        <details class="panel">
          <summary class="summary">Hand this on as a note to the queue</summary>
          <form class="handoff" (submit)="$event.preventDefault(); handOff()">
            <label class="field"><span class="field__label">Message</span><textarea class="input input--area" [value]="handoffText()" (input)="handoffText.set(asArea($event).value)" rows="3"></textarea></label>
            <div class="row row--2">
              <label class="field"><span class="field__label">Name <em>optional</em></span><input class="input" [value]="handoffName()" (input)="handoffName.set(asInput($event).value)" /></label>
              <label class="field"><span class="field__label">Email <em>optional</em></span><input class="input" type="email" [value]="handoffEmail()" (input)="handoffEmail.set(asInput($event).value)" /></label>
            </div>
            <div class="actions">
              <button class="button button--quiet" type="submit" [disabled]="!handoffText().trim() || busy()">File it</button>
              @if (handoffNote(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
            </div>
          </form>
        </details>
      } @else {
        <section class="panel">
          <p class="note">{{ resuming() ? 'Picking up where you left off…' : 'No conversation open.' }}</p>
          <div class="actions">
            <button class="button" type="button" (click)="start()" [disabled]="busy() || resuming()">Start a conversation</button>
            @if (note(); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
          </div>
        </section>
      }
    </div>
  `,
  styles: `
    .turn-live { margin: 0; max-inline-size: 62ch; white-space: pre-wrap; line-height: 1.5; padding: var(--folio-space-2) var(--folio-space-3); border: 1px dashed var(--folio-border); border-radius: var(--folio-radius-2); }
    .summary { cursor: pointer; min-block-size: 44px; display: flex; align-items: center; font-weight: 500; }
    .summary:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .handoff { display: grid; gap: var(--folio-space-3); margin-block-start: var(--folio-space-3); }
    .check { min-block-size: 44px; }
    .button { min-block-size: 44px; }
    .button:focus-visible, .input:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
  `
})
export class Copilot {
  private readonly api = inject(AudienceApi);
  private readonly session = inject(AdminSession);
  private readonly destroy = inject(DestroyRef);

  readonly conversation = signal<Conversation | null>(null);
  readonly streaming = signal<string>('');
  readonly text = signal('');
  readonly stream = signal(true);
  readonly busy = signal(false);
  readonly resuming = signal(false);
  readonly note = signal<{ text: string; bad: boolean } | null>(null);
  readonly handoffText = signal('');
  readonly handoffName = signal('');
  readonly handoffEmail = signal('');
  readonly handoffNote = signal<{ text: string; bad: boolean } | null>(null);

  private sessionKey = '';
  private abort: AbortController | null = null;

  /** The transcript as it stands, with the question already shown while the answer is on its way. */
  readonly live = () => {
    const c = this.conversation()!;
    const asked = this.asked();
    if (!asked) return c;
    return { ...c, turns: [...c.turns, { order: c.turns.length + 1, role: 'User', text: asked, at: new Date().toISOString() }] };
  };
  private readonly asked = signal<string | null>(null);

  constructor() {
    this.destroy.onDestroy(() => this.abort?.abort());
    void this.resume();
  }

  asArea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }
  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }

  private async resume(): Promise<void> {
    let kept: { id: string; key: string } | null = null;
    try { kept = JSON.parse(sessionStorage.getItem(KEY) ?? 'null'); } catch { kept = null; }
    if (!kept) return;
    this.resuming.set(true);
    try {
      this.sessionKey = kept.key;
      this.conversation.set(await firstValueFrom(this.api.readConversation(kept.id, kept.key)));
    } catch {
      // Expired or forgotten: start afresh when asked.
      this.forget();
    } finally { this.resuming.set(false); }
  }

  async start(): Promise<void> {
    const slug = this.session.portfolio()?.slug; if (!slug) return;
    this.busy.set(true); this.note.set(null);
    try {
      this.sessionKey = crypto.randomUUID();
      const c = await firstValueFrom(this.api.startConversation(slug, this.sessionKey));
      this.conversation.set(c);
      try { sessionStorage.setItem(KEY, JSON.stringify({ id: c.id, key: this.sessionKey })); } catch { /* the tab keeps it anyway */ }
    } catch (e) { this.fail(e); } finally { this.busy.set(false); }
  }

  async send(): Promise<void> {
    const c = this.conversation(); const text = this.text().trim();
    if (!c || !text || this.busy()) return;
    this.busy.set(true); this.note.set(null); this.asked.set(text); this.text.set('');
    try {
      if (this.stream()) {
        this.abort = new AbortController();
        let answer = '';
        let pending: PendingAction | null = null;
        let citations: string[] = [];
        let outcome: Conversation['outcome'] = null;
        await this.api.streamMessage(c.id, this.sessionKey, text, (name, data) => {
          switch (name) {
            case 'answer': answer += (answer ? ' ' : '') + (JSON.parse(data) as { text: string }).text; this.streaming.set(answer); break;
            case 'citations': citations = JSON.parse(data) as string[]; break;
            case 'proposal': pending = JSON.parse(data) as PendingAction; break;
            case 'outcome': outcome = JSON.parse(data) as Conversation['outcome']; break;
          }
        }, this.abort.signal);
        // The stream carries the answer, not the whole transcript; the transcript is re-read so what is shown is what is kept.
        const after = await firstValueFrom(this.api.readConversation(c.id, this.sessionKey)).catch(() => null);
        this.conversation.set(after ?? { ...c, pending, citations, outcome });
      } else {
        this.conversation.set(await firstValueFrom(this.api.sendMessage(c.id, this.sessionKey, text)));
      }
    } catch (e) {
      this.text.set(text);
      this.fail(e);
    } finally { this.streaming.set(''); this.asked.set(null); this.busy.set(false); this.abort = null; }
  }

  async confirm(): Promise<void> {
    const c = this.conversation(); if (!c) return;
    this.busy.set(true); this.note.set(null);
    try {
      const done = await firstValueFrom(this.api.confirmAction(c.id, this.sessionKey));
      this.conversation.set({ ...c, pending: done, outcome: done.outcome ?? c.outcome });
      this.note.set({ text: done.outcome ? done.outcome.summary : 'Confirmed.', bad: false });
    } catch (e) { this.fail(e); } finally { this.busy.set(false); }
  }

  async reject(): Promise<void> {
    const c = this.conversation(); if (!c) return;
    this.busy.set(true); this.note.set(null);
    try {
      await firstValueFrom(this.api.rejectAction(c.id, this.sessionKey));
      this.conversation.set({ ...c, pending: null });
      this.note.set({ text: 'Rejected; nothing was changed.', bad: false });
    } catch (e) { this.fail(e); } finally { this.busy.set(false); }
  }

  async handOff(): Promise<void> {
    const c = this.conversation(); if (!c) return;
    this.busy.set(true); this.handoffNote.set(null);
    try {
      const id = await firstValueFrom(this.api.handOff(c.id, this.sessionKey, this.handoffText().trim(), this.handoffName().trim() || null, this.handoffEmail().trim() || null));
      this.handoffNote.set({ text: `Filed in the queue as a private note (${id.slice(0, 8)}…).`, bad: false });
      this.handoffText.set('');
    } catch (e) { const p = e as ApiProblem; this.handoffNote.set({ text: p.detail || p.title, bad: true }); } finally { this.busy.set(false); }
  }

  async end(): Promise<void> {
    const c = this.conversation(); if (!c) return;
    this.busy.set(true); this.note.set(null);
    try {
      await firstValueFrom(this.api.endConversation(c.id, this.sessionKey));
      this.forget();
      this.note.set({ text: 'Forgotten.', bad: false });
    } catch (e) { this.fail(e); } finally { this.busy.set(false); }
  }

  private forget(): void {
    this.conversation.set(null); this.sessionKey = '';
    try { sessionStorage.removeItem(KEY); } catch { /* nothing kept */ }
  }

  private fail(e: unknown): void { const p = e as ApiProblem; this.note.set({ text: p.detail || p.title, bad: true }); }
}
