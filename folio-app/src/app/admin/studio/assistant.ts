import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { WorkItemSummary } from '../../core/api/models';
import { AdminApi } from '../admin-api';
import { AdminSession } from '../admin-session';
import { allWork } from '../audience/audience-format';
import { whileWatched } from '../audience/live';
import { count } from '../shared/plural';
import { unsavedGuard } from '../shared/unsaved';
import {
  Conversation, ConversationSummary, PendingAction, STUDIO_LIMITS, StudioApi, ToolOutcome, problemText
} from './studio-api';

const KEYS = 'folio.studio.assistant.keys';
const PAGE = 50;
const MAX_TAKE = 200;

type Tab = 'visitors' | 'copilot' | 'waiting';

/**
 * The assistant, from the owner's chair: whether visitors are offered it at all, every
 * conversation held on the portfolio, and one of them open.
 *
 * Two kinds of conversation share the list, split by tab. A visitor's is read through the
 * owner's route - what was asked and answered, never who asked - and cannot be written to: its
 * session key is the visitor's and was never sent here. The owner's own are with the copilot,
 * started here; the API decides their face from the cookie. A conversation is only as live as
 * the key it was started with, which this browser keeps (so it survives closing the tab); one
 * whose key is not held opens read-only. "Waiting" gathers every conversation in which the
 * assistant has stopped to ask for a yes or no.
 *
 * When the assistant wants to do something outward-facing it proposes it, said here as a
 * sentence with its details beneath; confirming runs it through the ordinary handler, and what
 * came of it links to what it made. The list and the open conversation read themselves again
 * while the screen is in view.
 */
@Component({
  selector: 'folio-admin-assistant',
  imports: [DatePipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Assistant</h1>
          <p class="screen__lead">Your copilot to ask, and what visitors asked the assistant on your site. Nothing outward-facing happens until you confirm it.</p>
        </div>
        <button class="button" type="button" (click)="start()" [disabled]="busy()">Ask your copilot</button>
      </header>

      <section class="panel switch">
        @if (enabled() === null && !enabledError()) {
          <p class="empty">Loading…</p>
        } @else if (enabledError() && enabled() === null) {
          <p class="note note--bad" role="alert">{{ enabledError() }} <button class="button button--quiet" type="button" (click)="loadEnabled()">Try again</button></p>
        } @else {
          <label class="check"><input type="checkbox" [checked]="enabled()" (change)="setEnabled(asInput($event))" [disabled]="enabledBusy()" />
            <strong>Offer the assistant to visitors</strong></label>
          <p class="field__help">{{ enabled() ? 'Visitors see “Ask about my work” on the site and can talk to it.' : 'Visitors do not see the assistant. Your copilot still works here.' }}</p>
          @if (enabledNote(); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
        }
      </section>

      <div class="actions" role="tablist" aria-label="Conversations">
        @for (t of tabs; track t.key) {
          <button class="button" type="button" role="tab" [class.button--quiet]="tab() !== t.key" [attr.aria-selected]="tab() === t.key" (click)="tab.set(t.key)">
            {{ t.label }} <span class="count">{{ tally()[t.key] }}</span></button>
        }
      </div>

      @if (listError(); as e) { <p class="note note--bad" role="alert">{{ e }} <button class="button button--quiet" type="button" (click)="refreshList()">Try again</button></p> }

      <div class="chat">
        <nav class="chat__list" aria-label="Conversations">
          @for (c of shown(); track c.id) {
            <button type="button" class="chat__item" [class.on]="c.id === selectedId()" (click)="open(c.id)">
              <span class="chat__first">{{ c.firstQuestion || 'No question yet' }}</span>
              <span class="note">
                {{ faceLabel(c.face) }} · {{ messages(c.turns) }} · {{ c.lastActivityAt | date: 'd MMM, HH:mm' }}
                @if (c.hasPending) { · <strong>{{ c.face === 'Owner' ? 'waiting for you' : 'waiting for the visitor' }}</strong> }
              </span>
            </button>
          } @empty {
            <p class="empty">{{ listLoaded() ? emptyText() : 'Loading…' }}</p>
          }
          @if (hasMore()) {
            <button class="button button--quiet" type="button" (click)="more()" [disabled]="listBusy()">{{ listBusy() ? 'Loading…' : 'Show older conversations' }}</button>
          }
        </nav>

        <section class="chat__pane panel">
          @if (paneError(); as e) { <p class="note note--bad" role="alert">{{ e }} <button class="button button--quiet" type="button" (click)="retryPane()">Try again</button></p> }
          @if (conversation(); as c) {
            <div class="screen__head">
              <p class="note">
                {{ c.face === 'Owner' ? 'With your copilot' : 'A visitor’s conversation, read-only' }}
                @if (c.face === 'Owner' && !live()) { · read-only in this browser }
                · {{ expired() ? 'ended' : 'deleted automatically' }} {{ c.expiresAt | date: 'd MMM, HH:mm' }}
              </p>
              @if (live()) {
                @if (confirmEnd()) {
                  <span class="actions">
                    <button class="button button--danger" type="button" (click)="end()" [disabled]="busy()">Yes, delete it</button>
                    <button class="button button--quiet" type="button" (click)="confirmEnd.set(false)">Keep it</button>
                  </span>
                } @else {
                  <button class="button button--danger" type="button" (click)="confirmEnd.set(true)">Delete conversation</button>
                }
              }
            </div>

            <ol class="turns">
              @for (t of c.turns; track t.order; let last = $last) {
                <li class="turn" [class.turn--mine]="t.role === 'Owner' || t.role === 'Visitor'" [class.turn--system]="t.role === 'System'">
                  <span class="turn__who">{{ who(t.role, c.face) }} · {{ t.at | date: 'HH:mm' }}</span>
                  <p class="turn__text">{{ t.text }}</p>
                  <!-- Each answer keeps the pieces it was grounded in; the last falls back to the stream's own. -->
                  @if (t.role === 'Assistant' && (t.citations?.length || (last && citations().length))) {
                    <p class="cites">From: @for (u of (t.citations?.length ? t.citations! : citations()); track u) { <a [href]="u" target="_blank" rel="noopener">{{ pathOf(u) }}</a> }</p>
                  }
                </li>
              } @empty {
                @if (!streaming()) { <li class="empty">Nothing said yet. Ask below.</li> }
              }
              @if (streaming()) {
                @if (pendingQuestion(); as q) { <li class="turn turn--mine"><span class="turn__who">You</span><p class="turn__text">{{ q }}</p></li> }
                <li class="turn" aria-live="polite">
                  <span class="turn__who">{{ c.face === 'Owner' ? 'Copilot' : 'Assistant' }}</span>
                  <p class="turn__text">{{ streamText() || '…' }}</p>
                  @if (citations().length) {
                    <p class="cites">From: @for (u of citations(); track u) { <a [href]="u" target="_blank" rel="noopener">{{ pathOf(u) }}</a> }</p>
                  }
                </li>
              }
            </ol>

            @if (outcome(); as o) {
              <div class="outcome" role="status">
                <p class="note note--ok">{{ o.summary }}</p>
                <div class="actions">
                  @if (outcomeLink(o); as l) { <a class="button button--quiet" [routerLink]="l.path">{{ l.label }}</a> }
                  @if (o.url && !hideUrl(o)) { <a class="button button--quiet" [href]="o.url" target="_blank" rel="noopener">Open it</a> }
                </div>
              </div>
            }

            @if (c.pending; as p) {
              <div class="proposal">
                <p class="field__label">{{ c.face === 'Owner' ? 'Your copilot asks:' : 'The assistant asked the visitor:' }}</p>
                <p class="proposal__text">{{ describe(p) }}</p>
                @if (details(p).length) {
                  <details><summary class="note">Details</summary>
                    <dl class="facts">@for (d of details(p); track d.key) { <dt>{{ d.key }}</dt><dd>{{ d.value }}</dd> }</dl>
                  </details>
                }
                <p class="note">Asked {{ p.requestedAt | date: 'd MMM, HH:mm' }}</p>
                @if (live()) {
                  <div class="actions">
                    <button class="button" type="button" (click)="confirm()" [disabled]="busy()">Yes, do it</button>
                    <button class="button button--quiet" type="button" (click)="reject()" [disabled]="busy()">No</button>
                  </div>
                } @else if (c.face === 'Visitor') {
                  <p class="note">Only the visitor can say yes or no to this.</p>
                } @else {
                  <p class="note">This conversation was started in another browser; answer it there.</p>
                }
              </div>
            }
            @if (actionError(); as e) { <p class="note note--bad" role="alert">{{ e }}</p> }

            @if (live() && !expired()) {
              <form class="composer" (submit)="$event.preventDefault(); send()">
                <label class="field"><span class="field__label">Ask <em>Ctrl+Enter sends</em></span>
                  <textarea class="input input--area" rows="3" [value]="text()" (input)="text.set(asArea($event).value)"
                    [attr.maxlength]="limits.message" (keydown.control.enter)="send()" placeholder="Which pieces drew the most visits this week?"></textarea></label>
                <div class="actions">
                  <button class="button" type="submit" [disabled]="busy() || !text().trim() || !!c.pending">Send</button>
                  @if (c.pending) { <span class="note">Answer the question above first.</span> }
                  @if (sendError(); as e) { <span class="note note--bad" role="alert">{{ e }}</span> }
                </div>
              </form>
            }
          } @else if (!paneError()) {
            <p class="empty">{{ selectedId() ? 'Loading…' : 'Choose a conversation, or ask your copilot something new.' }}</p>
          }
        </section>
      </div>
    </div>
  `,
  styles: `
    .switch { gap: var(--folio-space-2); }
    .count { font-variant-numeric: tabular-nums; opacity: 0.7; }
    .chat { display: grid; gap: var(--folio-space-4); }
    @media (min-width: 900px) { .chat { grid-template-columns: 280px minmax(0, 1fr); align-items: start; } }
    .chat__list { display: grid; gap: var(--folio-space-1); max-block-size: 70vh; overflow: auto; align-content: start; }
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
    .outcome { display: grid; gap: var(--folio-space-2); }
    .proposal { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3); border: 1px solid var(--folio-text); border-radius: var(--folio-radius-2); }
    .proposal__text { margin: 0; font-weight: 500; }
    .facts { display: grid; grid-template-columns: max-content 1fr; gap: var(--folio-space-1) var(--folio-space-3); margin: var(--folio-space-2) 0 0; font-size: var(--folio-step--1); }
    .facts dt { color: var(--folio-text-muted); }
    .facts dd { margin: 0; overflow-wrap: anywhere; white-space: pre-wrap; }
    .composer { display: grid; gap: var(--folio-space-2); }
  `
})
export class Assistant {
  private readonly api = inject(StudioApi);
  private readonly admin = inject(AdminApi);
  private readonly session = inject(AdminSession);
  private readonly route = inject(ActivatedRoute);
  private readonly abort = new AbortController();

  readonly limits = STUDIO_LIMITS;
  readonly tabs: readonly { key: Tab; label: string }[] = [
    { key: 'visitors', label: 'Visitors' }, { key: 'copilot', label: 'Your copilot' }, { key: 'waiting', label: 'Waiting' }
  ];
  readonly tab = signal<Tab>(this.initialTab());

  readonly enabled = signal<boolean | null>(null);
  readonly enabledBusy = signal(false);
  readonly enabledError = signal<string | null>(null);
  readonly enabledNote = signal<{ text: string; bad: boolean } | null>(null);

  readonly list = signal<ConversationSummary[]>([]);
  readonly listLoaded = signal(false);
  readonly listBusy = signal(false);
  readonly listError = signal<string | null>(null);
  readonly take = signal(PAGE);
  readonly hasMore = computed(() => this.list().length >= this.take() && this.take() < MAX_TAKE);
  readonly tally = computed<Record<Tab, number>>(() => {
    const all = this.list();
    return {
      visitors: all.filter(c => c.face !== 'Owner').length,
      copilot: all.filter(c => c.face === 'Owner').length,
      waiting: all.filter(c => c.hasPending).length
    };
  });
  readonly shown = computed(() => {
    const all = this.list();
    switch (this.tab()) {
      case 'visitors': return all.filter(c => c.face !== 'Owner');
      case 'copilot': return all.filter(c => c.face === 'Owner');
      default: return all.filter(c => c.hasPending);
    }
  });

  readonly selectedId = signal<string | null>(null);
  readonly conversation = signal<Conversation | null>(null);
  readonly paneError = signal<string | null>(null);
  private readonly keys = signal<Record<string, string>>(readKeys());
  readonly live = computed(() => { const id = this.selectedId(); return !!id && !!this.keys()[id]; });
  readonly expired = computed(() => { const c = this.conversation(); return !!c && new Date(c.expiresAt).getTime() <= Date.now(); });

  readonly busy = signal(false);
  readonly text = signal('');
  readonly streaming = signal(false);
  readonly streamText = signal('');
  readonly pendingQuestion = signal<string | null>(null);
  readonly citations = signal<string[]>([]);
  readonly outcome = signal<ToolOutcome | null>(null);
  readonly sendError = signal<string | null>(null);
  readonly actionError = signal<string | null>(null);
  readonly confirmEnd = signal(false);

  /** Titles by slug, so a proposal names a piece the way the owner does. */
  private readonly titles = signal<ReadonlyMap<string, string>>(new Map());

  private readonly guard = unsavedGuard(() => !!this.text().trim(), 'the question you were writing');
  askLeave() { return this.guard.ask(); }

  constructor() {
    inject(DestroyRef).onDestroy(() => this.abort.abort());
    effect(() => {
      const p = this.session.portfolio();
      if (!p) return;
      void this.loadList(p.id).then(() => this.openAsked());
      void this.loadEnabled();
      allWork(this.admin, p.id).then(
        (w: WorkItemSummary[]) => this.titles.set(new Map(w.map(x => [x.slug, x.title]))),
        () => { /* proposals name pieces by their address instead */ });
    });
    whileWatched(() => {
      this.refreshList();
      // The open conversation moves on its own when it is a visitor's; never under a stream.
      if (this.selectedId() && !this.streaming() && !this.busy()) void this.reload();
    }, 30_000);
  }

  /** `?conversation=<id>`, from a feedback item the assistant passed on: opened once. */
  private askedOpened = false;
  private openAsked(): void {
    const asked = this.route.snapshot.queryParamMap.get('conversation');
    if (!asked || this.askedOpened) return;
    this.askedOpened = true;
    void this.open(asked);
  }

  private initialTab(): Tab {
    const asked = this.route.snapshot.queryParamMap.get('show');
    return asked === 'waiting' || asked === 'copilot' ? asked : 'visitors';
  }

  // --- the switch -----------------------------------------------------------------------------

  async loadEnabled(): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    this.enabledError.set(null);
    try {
      this.enabled.set(await firstValueFrom(this.api.assistantEnabled(id)));
    } catch (e) {
      this.enabledError.set(problemText(e));
    }
  }

  async setEnabled(box: HTMLInputElement): Promise<void> {
    const id = this.session.portfolio()?.id;
    if (!id) return;
    const on = box.checked;
    this.enabledBusy.set(true);
    this.enabledNote.set(null);
    try {
      await firstValueFrom(this.api.setAssistantEnabled(id, on));
      this.enabled.set(on);
      this.enabledNote.set({ text: on ? 'Visitors are offered the assistant now.' : 'The assistant is hidden from visitors now.', bad: false });
    } catch (e) {
      box.checked = !on;
      this.enabledNote.set({ text: problemText(e), bad: true });
    } finally {
      this.enabledBusy.set(false);
    }
  }

  // --- the list -------------------------------------------------------------------------------

  refreshList(): void {
    const id = this.session.portfolio()?.id;
    if (id) void this.loadList(id);
  }

  more(): void {
    this.take.update(t => Math.min(MAX_TAKE, t + PAGE));
    this.refreshList();
  }

  private async loadList(portfolioId: string): Promise<void> {
    this.listBusy.set(true);
    try {
      this.list.set(await firstValueFrom(this.api.conversations(portfolioId, this.take())));
      this.listError.set(null);
    } catch (e) {
      this.listError.set(problemText(e));
    } finally {
      this.listLoaded.set(true);
      this.listBusy.set(false);
    }
  }

  emptyText(): string {
    switch (this.tab()) {
      case 'visitors': return this.enabled() === false
        ? 'No visitor conversations. The assistant is hidden from visitors; turn it on above.'
        : 'No visitor has asked the assistant anything yet.';
      case 'copilot': return 'No conversations with your copilot yet. Ask it something with the button above.';
      default: return 'Nothing is waiting for a yes or no. When the assistant proposes something, it waits here until it is answered.';
    }
  }

  // --- one conversation -----------------------------------------------------------------------

  async open(id: string): Promise<void> {
    if (id !== this.selectedId() && !(await this.guard.confirmDiscard())) return;
    this.selectedId.set(id);
    this.conversation.set(null);
    this.paneError.set(null);
    this.citations.set([]);
    this.outcome.set(null);
    this.sendError.set(null);
    this.actionError.set(null);
    this.confirmEnd.set(false);
    this.text.set('');
    await this.reload();
  }

  retryPane(): void { void this.reload(); }

  /** The live route when this browser holds the key, the owner's read route otherwise. */
  private async reload(): Promise<void> {
    const id = this.selectedId();
    const portfolioId = this.session.portfolio()?.id;
    if (!id || !portfolioId) return;
    const key = this.keys()[id];
    try {
      const c = await firstValueFrom(key ? this.api.conversation(id, key) : this.api.readConversation(portfolioId, id));
      if (this.selectedId() !== id) return;
      this.conversation.set(c);
      this.paneError.set(null);
      if (c.citations?.length) this.citations.set(c.citations);
      if (c.outcome) this.outcome.set(c.outcome);
    } catch (e) {
      // A key that no longer opens anything (deleted, expired) is forgotten, and the owner's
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
    if (!p || !(await this.guard.confirmDiscard())) return;
    const key = newKey();
    await this.run(this.listError, async () => {
      const c = await firstValueFrom(this.api.startConversation(p.slug, key));
      this.remember(c.id, key);
      this.tab.set('copilot');
      await this.loadList(p.id);
      this.text.set('');
      await this.open(c.id);
    });
  }

  /** The answer streams in sentence by sentence; a refusal puts the question back in the box. */
  async send(): Promise<void> {
    const id = this.selectedId();
    const key = id ? this.keys()[id] : undefined;
    const text = this.text().trim();
    if (!id || !key || !text || this.busy() || this.conversation()?.pending) return;
    this.citations.set([]);
    this.outcome.set(null);
    this.actionError.set(null);
    await this.run(this.sendError, async () => {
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
      this.refreshList();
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
      this.refreshList();
    });
  }

  async reject(): Promise<void> {
    const id = this.selectedId();
    const key = id ? this.keys()[id] : undefined;
    if (!id || !key) return;
    await this.run(this.actionError, async () => {
      await firstValueFrom(this.api.reject(id, key));
      await this.reload();
      this.refreshList();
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
      this.text.set('');
      await this.loadList(portfolioId);
    });
    this.confirmEnd.set(false);
  }

  // --- words ----------------------------------------------------------------------------------

  faceLabel(face: string): string { return face === 'Owner' ? 'Your copilot' : 'Visitor'; }
  messages(n: number): string { return count(n, 'message'); }

  who(role: string, face: string): string {
    switch (role) {
      case 'Owner': return 'You';
      case 'Visitor': return 'Visitor';
      case 'Assistant': return face === 'Owner' ? 'Copilot' : 'Assistant';
      case 'System': return 'Note';
      default: return role;
    }
  }

  /** A cited page as its path, which is how the owner knows their own site. */
  pathOf(url: string): string {
    try { return new URL(url, 'http://folio.invalid').pathname; } catch { return url; }
  }

  /** What a proposal would do, as one sentence. */
  describe(p: PendingAction): string {
    const a = parseArgs(p.arguments);
    const piece = (slug: unknown) => `“${this.titles().get(String(slug ?? '')) ?? String(slug ?? 'a piece')}”`;
    const pieces = Array.isArray(a['pieces']) ? (a['pieces'] as unknown[]).map(piece) : [];
    const days = typeof a['days'] === 'number' ? ` for ${count(a['days'] as number, 'day')}` : '';
    switch (p.tool) {
      case 'create_share_link':
        return `Make a share link${a['label'] ? ` for “${a['label']}”` : ''}${days}${pieces.length ? `, with ${pieces.join(', ')} first` : ''}.`;
      case 'get_share_link':
        return `Make the visitor a page of their own${days}${pieces.length ? `, with ${pieces.join(', ')} first` : ''}.`;
      case 'publish_work': return `Publish ${piece(a['slug'])}.`;
      case 'unpublish_work': return `Take ${piece(a['slug'])} off the site.`;
      case 'send_cv': return `Send the CV to ${a['email'] ?? 'the visitor'}.`;
      case 'download_cv': return 'Offer the CV to download.';
      case 'show_project': return `Show the visitor ${piece(a['slug'])}.`;
      case 'leave_message': return `Pass you a message${a['name'] ? ` from ${a['name']}` : ''}.`;
      case 'book_call': return `Book a call${a['slot'] ? ` at ${a['slot']}` : ''}${a['name'] ? ` with ${a['name']}` : ''}.`;
      default: return `Use “${p.tool.replace(/_/g, ' ')}”.`;
    }
  }

  /** The proposal's arguments as labelled lines, for whoever wants to check them. */
  details(p: PendingAction): { key: string; value: string }[] {
    const a = parseArgs(p.arguments);
    const names: Record<string, string> = {
      label: 'For', days: 'Open for (days)', pieces: 'Put first', lens: 'Lens', message: 'Message',
      slug: 'Piece', email: 'Email', name: 'Name', context: 'About', body: 'Message', slot: 'Time'
    };
    return Object.entries(a)
      .filter(([, v]) => v !== null && v !== '' && !(Array.isArray(v) && !v.length))
      .map(([k, v]) => ({
        key: names[k] ?? k.charAt(0).toUpperCase() + k.slice(1),
        value: k === 'slug' ? this.titles().get(String(v)) ?? String(v)
          : k === 'pieces' && Array.isArray(v) ? v.map(s => this.titles().get(String(s)) ?? String(s)).join(', ')
          : typeof v === 'object' ? JSON.stringify(v) : String(v)
      }));
  }

  /** Where in the admin the thing an action made can be seen, by the kind of thing its id names. */
  outcomeLink(o: ToolOutcome): { path: string[]; label: string } | null {
    if (!o.id) return null;
    switch (o.tool) {
      case 'create_share_link': case 'get_share_link': return { path: ['/admin/share-links', o.id], label: 'Open the link’s page' };
      case 'publish_work': case 'unpublish_work': case 'show_project': return { path: ['/admin/work', o.id], label: 'Open the piece' };
      case 'leave_message': return { path: ['/admin/feedback', o.id], label: 'Open the message' };
      default: return null;
    }
  }

  /** A share link's address carries its token; its own page is the place to see it, not this card. */
  hideUrl(o: ToolOutcome): boolean { return o.tool === 'create_share_link' || o.tool === 'get_share_link'; }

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

function parseArgs(json: string): Record<string, unknown> {
  try {
    const v = JSON.parse(json) as unknown;
    return v && typeof v === 'object' && !Array.isArray(v) ? (v as Record<string, unknown>) : {};
  } catch {
    return {};
  }
}

function newKey(): string {
  return typeof crypto !== 'undefined' && 'randomUUID' in crypto
    ? crypto.randomUUID()
    : `${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}`;
}

/**
 * The keys this browser holds, from local storage so a conversation stays live after the tab is
 * closed. Keys an earlier build kept in the tab's session storage are carried over once.
 */
function readKeys(): Record<string, string> {
  try {
    const held = JSON.parse(localStorage.getItem(KEYS) ?? '{}') as Record<string, string>;
    const old = sessionStorage.getItem(KEYS);
    if (old) {
      const merged = { ...(JSON.parse(old) as Record<string, string>), ...held };
      localStorage.setItem(KEYS, JSON.stringify(merged));
      sessionStorage.removeItem(KEYS);
      return merged;
    }
    return held;
  } catch {
    return {};
  }
}

function writeKeys(keys: Record<string, string>): void {
  try { localStorage.setItem(KEYS, JSON.stringify(keys)); } catch { /* storage refused: the key lives for this view only */ }
}
