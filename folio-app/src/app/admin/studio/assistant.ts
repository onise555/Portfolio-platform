import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AdminSession } from '../admin-session';
import {
  Conversation, ConversationSummary, PendingAction, STUDIO_LIMITS, StudioApi, ToolOutcome, problemText
} from './studio-api';

const KEYS = 'folio.studio.assistant.keys';

/**
 * The assistant, from the owner's chair: every conversation held on the portfolio on the left,
 * one of them on the right.
 *
 * Two kinds of conversation share the list. A visitor's is read through the owner's route -
 * what was asked and answered, never who asked - and cannot be written to: its session key is
 * the visitor's and was never sent here. The owner's own are started here, and the API decides
 * their face from the cookie, so the owner gets the copilot that can propose changes. A
 * conversation is only as live as the key it was started with: the key is kept in this tab's
 * session storage, and a conversation whose key is not held opens read-only.
 *
 * The answer streams sentence by sentence over a POST that answers server-sent events; the
 * plain request-and-answer route is one checkbox away. When the assistant wants to do
 * something outward-facing it stops and proposes it, and the proposal is a card with the two
 * choices on it; confirming runs it through the ordinary handler and shows what came of it.
 */
@Component({
  selector: 'folio-admin-assistant',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Assistant</h1>
          <p class="screen__lead">Visitors' conversations to read, and your own to ask in. Nothing outward-facing happens until you confirm it.</p>
        </div>
        <button class="button" type="button" (click)="start()" [disabled]="busy()">New conversation</button>
      </header>

      @if (listError(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }

      <div class="chat">
        <nav class="chat__list" aria-label="Conversations">
          @for (c of list(); track c.id) {
            <button type="button" class="chat__item" [class.on]="c.id === selectedId()" (click)="open(c.id)">
              <span class="chat__first">{{ c.firstQuestion || 'No question yet' }}</span>
              <span class="note">
                {{ c.face }} · {{ c.turns }} turns · {{ c.lastActivityAt | date: 'd MMM, HH:mm' }}
                @if (c.hasPending) { · <strong>waiting for you</strong> }
                @if (holds(c.id)) { · live }
              </span>
            </button>
          } @empty {
            <p class="empty">{{ listLoaded() ? 'No conversations yet.' : 'Loading…' }}</p>
          }
        </nav>

        <section class="chat__pane panel">
          @if (paneError(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
          @if (conversation(); as c) {
            <div class="screen__head">
              <p class="note">
                {{ c.face }} conversation · {{ live() ? 'live in this tab' : 'read-only' }} ·
                {{ expired() ? 'ended' : 'ends' }} {{ c.expiresAt | date: 'd MMM, HH:mm' }}
              </p>
              @if (live()) {
                @if (confirmEnd()) {
                  <span class="actions">
                    <button class="button button--danger" type="button" (click)="end()" [disabled]="busy()">Yes, drop the transcript</button>
                    <button class="button button--quiet" type="button" (click)="confirmEnd.set(false)">Keep it</button>
                  </span>
                } @else {
                  <button class="button button--danger" type="button" (click)="confirmEnd.set(true)">End</button>
                }
              }
            </div>

            <ol class="turns">
              @for (t of c.turns; track t.order; let last = $last) {
                <li class="turn" [class.turn--mine]="t.role === 'Owner' || t.role === 'Visitor'" [class.turn--system]="t.role === 'System'">
                  <span class="turn__who">{{ t.role }} · {{ t.at | date: 'HH:mm' }}</span>
                  <p class="turn__text">{{ t.text }}</p>
                  <!-- Each answer keeps the pieces it was grounded in; the last falls back to the stream's own. -->
                  @if (t.role === 'Assistant' && (t.citations?.length || (last && citations().length))) {
                    <p class="cites">Sources: @for (u of (t.citations?.length ? t.citations! : citations()); track u) { <a [href]="u" target="_blank" rel="noopener">{{ u }}</a> }</p>
                  }
                </li>
              } @empty {
                @if (!streaming()) { <li class="empty">Nothing said yet.</li> }
              }
              @if (streaming()) {
                @if (pendingQuestion(); as q) { <li class="turn turn--mine"><span class="turn__who">You</span><p class="turn__text">{{ q }}</p></li> }
                <li class="turn" aria-live="polite">
                  <span class="turn__who">Assistant</span>
                  <p class="turn__text">{{ streamText() || '…' }}</p>
                  @if (citations().length) {
                    <p class="cites">Sources: @for (u of citations(); track u) { <a [href]="u" target="_blank" rel="noopener">{{ u }}</a> }</p>
                  }
                </li>
              }
            </ol>

            @if (outcome(); as o) {
              <p class="note note--ok" role="status">{{ o.tool }}: {{ o.summary }} @if (o.url) { <a [href]="o.url" target="_blank" rel="noopener">{{ o.url }}</a> }</p>
            }

            @if (c.pending; as p) {
              <div class="proposal">
                <p class="field__label">The assistant proposes: <code>{{ p.tool }}</code></p>
                <pre class="proposal__args">{{ pretty(p.arguments) }}</pre>
                <p class="note">Asked {{ p.requestedAt | date: 'd MMM, HH:mm' }}</p>
                @if (live()) {
                  <div class="actions">
                    <button class="button" type="button" (click)="confirm()" [disabled]="busy()">Confirm</button>
                    <button class="button button--quiet" type="button" (click)="reject()" [disabled]="busy()">Reject</button>
                  </div>
                } @else {
                  <p class="note">Only the person holding this conversation can confirm or reject it.</p>
                }
                @if (actionError(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }
              </div>
            }

            @if (live() && !expired()) {
              <form class="composer" (submit)="$event.preventDefault(); send()">
                <label class="field"><span class="field__label">Ask <em>up to {{ limits.message }} characters</em></span>
                  <textarea class="input input--area" rows="3" [value]="text()" (input)="text.set(asArea($event).value)"
                    [attr.maxlength]="limits.message" (keydown.control.enter)="send()" placeholder="Which pieces drew the most visits this week?"></textarea></label>
                <div class="actions">
                  <button class="button" type="submit" [disabled]="busy() || !text().trim() || !!c.pending">Send</button>
                  <label class="check"><input type="checkbox" [checked]="useStream()" (change)="useStream.set(asInput($event).checked)" /> Stream the answer</label>
                  @if (c.pending) { <span class="note">Answer the proposal first.</span> }
                  @if (sendError(); as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
                </div>
              </form>
            }

            @if (live() && c.face === 'Visitor' && !expired()) {
              <form class="panel" (submit)="$event.preventDefault(); handoff()">
                <h2 class="panel__title">Pass this on to a person</h2>
                <div class="row row--2">
                  <label class="field"><span class="field__label">Name</span><input class="input" [value]="hoName()" (input)="hoName.set(asInput($event).value)" /></label>
                  <label class="field"><span class="field__label">Email</span><input class="input" type="email" [value]="hoEmail()" (input)="hoEmail.set(asInput($event).value)" /></label>
                </div>
                <label class="field"><span class="field__label">Message</span><textarea class="input input--area" rows="3" [value]="hoMessage()" (input)="hoMessage.set(asArea($event).value)"></textarea></label>
                <div class="actions"><button class="button" type="submit" [disabled]="busy() || !hoMessage().trim()">Pass it on</button>
                  @if (handoffNote(); as n) { <span class="note">{{ n }}</span> }</div>
              </form>
            }
          } @else if (!paneError()) {
            <p class="empty">{{ selectedId() ? 'Loading…' : 'Choose a conversation, or start a new one.' }}</p>
          }
        </section>
      </div>
    </div>
  `,
  styles: `
    .chat { display: grid; gap: var(--folio-space-4); }
    @media (min-width: 900px) { .chat { grid-template-columns: 280px minmax(0, 1fr); align-items: start; } }
    .chat__list { display: grid; gap: var(--folio-space-1); max-block-size: 70vh; overflow: auto; }
    .chat__item { display: grid; gap: 2px; text-align: start; font: inherit; color: var(--folio-text); background: none; border: 1px solid transparent; border-radius: var(--folio-radius-2); padding: var(--folio-space-2) var(--folio-space-3); cursor: pointer; }
    .chat__item:hover { border-color: var(--folio-border); }
    .chat__item.on { background: color-mix(in oklab, var(--folio-text) 8%, transparent); }
    .chat__first { font-size: var(--folio-step--1); font-weight: 500; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .turns { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-3); }
    .turn { display: grid; gap: 2px; max-inline-size: 46rem; }
    .turn--mine { justify-self: end; text-align: end; }
    .turn--system .turn__text { color: var(--folio-text-muted); font-style: italic; }
    .turn__who { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .turn__text { margin: 0; white-space: pre-wrap; line-height: 1.5; }
    .cites { margin: 0; font-size: var(--folio-step--1); color: var(--folio-text-muted); display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }
    .proposal { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3); border: 1px solid var(--folio-text); border-radius: var(--folio-radius-2); }
    .proposal__args { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); white-space: pre-wrap; overflow-wrap: anywhere; }
    .composer { display: grid; gap: var(--folio-space-2); }
  `
})
export class Assistant {
  private readonly api = inject(StudioApi);
  private readonly session = inject(AdminSession);
  private readonly abort = new AbortController();

  readonly limits = STUDIO_LIMITS;
  readonly list = signal<ConversationSummary[]>([]);
  readonly listLoaded = signal(false);
  readonly listError = signal<string | null>(null);

  readonly selectedId = signal<string | null>(null);
  readonly conversation = signal<Conversation | null>(null);
  readonly paneError = signal<string | null>(null);
  private readonly keys = signal<Record<string, string>>(readKeys());
  readonly live = computed(() => { const id = this.selectedId(); return !!id && !!this.keys()[id]; });
  readonly expired = computed(() => { const c = this.conversation(); return !!c && new Date(c.expiresAt).getTime() <= Date.now(); });

  readonly busy = signal(false);
  readonly text = signal('');
  readonly useStream = signal(true);
  readonly streaming = signal(false);
  readonly streamText = signal('');
  readonly pendingQuestion = signal<string | null>(null);
  readonly citations = signal<string[]>([]);
  readonly outcome = signal<ToolOutcome | null>(null);
  readonly sendError = signal<string | null>(null);
  readonly actionError = signal<string | null>(null);
  readonly confirmEnd = signal(false);

  readonly hoName = signal('');
  readonly hoEmail = signal('');
  readonly hoMessage = signal('');
  readonly handoffNote = signal<string | null>(null);

  constructor() {
    inject(DestroyRef).onDestroy(() => this.abort.abort());
    effect(() => {
      const p = this.session.portfolio();
      if (p) void this.loadList(p.id);
    });
  }

  holds(id: string): boolean { return !!this.keys()[id]; }

  private async loadList(portfolioId: string): Promise<void> {
    this.listError.set(null);
    try {
      this.list.set(await firstValueFrom(this.api.conversations(portfolioId)));
    } catch (e) {
      this.listError.set(problemText(e));
    } finally {
      this.listLoaded.set(true);
    }
  }

  async open(id: string): Promise<void> {
    this.selectedId.set(id);
    this.conversation.set(null);
    this.paneError.set(null);
    this.citations.set([]);
    this.outcome.set(null);
    this.sendError.set(null);
    this.actionError.set(null);
    this.confirmEnd.set(false);
    this.handoffNote.set(null);
    await this.reload();
  }

  /** The live route when this tab holds the key, the owner's read route otherwise. */
  private async reload(): Promise<void> {
    const id = this.selectedId();
    const portfolioId = this.session.portfolio()?.id;
    if (!id || !portfolioId) return;
    const key = this.keys()[id];
    try {
      const c = await firstValueFrom(key ? this.api.conversation(id, key) : this.api.readConversation(portfolioId, id));
      if (this.selectedId() !== id) return;
      this.conversation.set(c);
      if (c.citations?.length) this.citations.set(c.citations);
      if (c.outcome) this.outcome.set(c.outcome);
    } catch (e) {
      // A key that no longer opens anything (ended, expired) is forgotten, and the owner's
      // read route is tried instead, so the transcript stays readable while it exists.
      if (key && (e as { status?: number }).status === 404) {
        this.forget(id);
        return this.reload();
      }
      this.paneError.set(problemText(e));
    }
  }

  async start(): Promise<void> {
    const p = this.session.portfolio();
    if (!p) return;
    const key = newKey();
    await this.run(this.listError, async () => {
      const c = await firstValueFrom(this.api.startConversation(p.slug, key));
      this.remember(c.id, key);
      await this.loadList(p.id);
      await this.open(c.id);
    });
  }

  async send(): Promise<void> {
    const id = this.selectedId();
    const key = id ? this.keys()[id] : undefined;
    const text = this.text().trim();
    if (!id || !key || !text || this.busy() || this.conversation()?.pending) return;
    this.citations.set([]);
    this.outcome.set(null);
    await this.run(this.sendError, async () => {
      if (this.useStream()) {
        this.streaming.set(true);
        this.streamText.set('');
        this.pendingQuestion.set(text);
        this.text.set('');
        try {
          for await (const ev of this.api.stream(id, key, text, this.abort.signal)) {
            switch (ev.event) {
              case 'answer': this.streamText.update(t => (t ? `${t} ${ev.data.text}` : ev.data.text)); break;
              case 'citations': this.citations.set(ev.data); break;
              case 'proposal': this.conversation.update(c => (c ? { ...c, pending: ev.data } : c)); break;
              case 'outcome': this.outcome.set(ev.data); break;
              case 'done': break;
            }
          }
        } catch (e) {
          this.text.set(text);
          throw e;
        } finally {
          this.streaming.set(false);
          this.pendingQuestion.set(null);
        }
        await this.reload();
      } else {
        const c = await firstValueFrom(this.api.sendMessage(id, key, text));
        this.text.set('');
        this.conversation.set(c);
        this.citations.set(c.citations ?? []);
        this.outcome.set(c.outcome ?? null);
      }
      const portfolioId = this.session.portfolio()?.id;
      if (portfolioId) void this.loadList(portfolioId);
    });
  }

  async confirm(): Promise<void> {
    const id = this.selectedId();
    const key = id ? this.keys()[id] : undefined;
    if (!id || !key) return;
    await this.run(this.actionError, async () => {
      const done: PendingAction = await firstValueFrom(this.api.confirm(id, key));
      this.outcome.set(done.outcome ?? null);
      await this.reload();
    });
  }

  async reject(): Promise<void> {
    const id = this.selectedId();
    const key = id ? this.keys()[id] : undefined;
    if (!id || !key) return;
    await this.run(this.actionError, async () => {
      await firstValueFrom(this.api.reject(id, key));
      await this.reload();
    });
  }

  async end(): Promise<void> {
    const id = this.selectedId();
    const key = id ? this.keys()[id] : undefined;
    const portfolioId = this.session.portfolio()?.id;
    if (!id || !key || !portfolioId) return;
    await this.run(this.paneError, async () => {
      await firstValueFrom(this.api.endConversation(id, key));
      this.forget(id);
      this.selectedId.set(null);
      this.conversation.set(null);
      await this.loadList(portfolioId);
    });
    this.confirmEnd.set(false);
  }

  async handoff(): Promise<void> {
    const id = this.selectedId();
    const key = id ? this.keys()[id] : undefined;
    if (!id || !key) return;
    await this.run(this.actionError, async () => {
      await firstValueFrom(this.api.handoff(id, {
        sessionKey: key, message: this.hoMessage().trim(), name: this.hoName().trim() || null, email: this.hoEmail().trim() || null
      }));
      this.handoffNote.set('Passed on: it is in the feedback queue.');
      this.hoMessage.set('');
      await this.reload();
    });
  }

  pretty(json: string): string {
    try { return JSON.stringify(JSON.parse(json), null, 2); } catch { return json; }
  }

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asArea(e: Event): HTMLTextAreaElement { return e.target as HTMLTextAreaElement; }

  private remember(id: string, key: string): void {
    this.keys.update(k => ({ ...k, [id]: key }));
    writeKeys(this.keys());
  }

  private forget(id: string): void {
    this.keys.update(k => { const { [id]: _, ...rest } = k; return rest; });
    writeKeys(this.keys());
  }

  private async run(error: { set(v: string | null): void }, work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    error.set(null);
    try { await work(); } catch (e) { error.set(problemText(e)); } finally { this.busy.set(false); }
  }
}

function newKey(): string {
  return typeof crypto !== 'undefined' && 'randomUUID' in crypto
    ? crypto.randomUUID()
    : `${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}`;
}

function readKeys(): Record<string, string> {
  try {
    const raw = sessionStorage.getItem(KEYS);
    return raw ? (JSON.parse(raw) as Record<string, string>) : {};
  } catch {
    return {};
  }
}

function writeKeys(keys: Record<string, string>): void {
  try { sessionStorage.setItem(KEYS, JSON.stringify(keys)); } catch { /* storage refused: the key lives for this view only */ }
}
