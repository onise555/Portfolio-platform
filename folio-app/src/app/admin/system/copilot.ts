import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { AdminSession } from '../admin-session';
import { Remote, RemoteNote, asProblem, load, loading, ready, say } from './remote';
import { Conversation, ConversationSummary, CopilotInsights, InterviewPrep, SystemApi, ToolOutcome } from './system-api';

type Tab = 'insights' | 'prep' | 'chat' | 'transcripts';

const SESSION_KEY = 'folio.admin.assistant.sessionKey';
const CONVERSATION_KEY = 'folio.admin.assistant.conversationId';

/**
 * The owner's copilot. Three things on one screen: the week in numbers and what is worth
 * attention; a vacancy's text against the work, previewed first and minted as a share link
 * second; and a conversation with the assistant in the owner's face, where an action it
 * proposes is shown before it runs and runs only on Confirm. The conversation survives a reload
 * through sessionStorage: the key is the authorization, so it stays in this tab.
 */
@Component({
  selector: 'folio-admin-copilot',
  imports: [DatePipe, RouterLink, RemoteNote],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Copilot</h1>
          <p class="screen__lead">The week in one sentence, the work against a vacancy, and an assistant that acts only when you say so.</p>
        </div>
      </header>

      <div class="tabs" role="tablist" aria-label="Copilot">
        <button type="button" role="tab" class="tab" [attr.aria-selected]="tab() === 'insights'" (click)="tab.set('insights')">Insights</button>
        <button type="button" role="tab" class="tab" [attr.aria-selected]="tab() === 'prep'" (click)="tab.set('prep')">Interview prep</button>
        <button type="button" role="tab" class="tab" [attr.aria-selected]="tab() === 'chat'" (click)="tab.set('chat')">Chat</button>
        <button type="button" role="tab" class="tab" [attr.aria-selected]="tab() === 'transcripts'" (click)="openTranscripts()">Transcripts</button>
      </div>

      @switch (tab()) {
        @case ('insights') {
          <section class="panel" role="tabpanel">
            <div class="screen__head">
              <h2 class="panel__title">This week against last</h2>
              <label class="field field--inline">
                <span class="field__label">Window</span>
                <select class="input input--narrow" [value]="days()" (change)="setDays(val($event))">
                  <option value="7">7 days</option>
                  <option value="14">14 days</option>
                  <option value="30">30 days</option>
                </select>
              </label>
            </div>
            <folio-remote-note [remote]="insights()" what="the digest" (retry)="loadInsights()" />
            @if (ready(insights()); as i) {
              <p class="digest">{{ i.digest.sentence }}</p>
              <p class="note">{{ i.digest.weekStart | date: 'd MMM' }} – {{ i.digest.weekEnd | date: 'd MMM yyyy' }}</p>
              <dl class="numbers">
                <div><dt>Visits</dt><dd>{{ i.digest.visits }}</dd></div>
                <div><dt>Before</dt><dd>{{ i.digest.visitsBefore }}</dd></div>
                <div><dt>Change</dt><dd>{{ i.digest.changePercent != null ? i.digest.changePercent + '%' : '—' }}</dd></div>
                <div><dt>CV downloads</dt><dd>{{ i.digest.cvDownloads }}</dd></div>
                <div><dt>Feedback waiting</dt><dd>{{ i.digest.pendingFeedback }}</dd></div>
                <div><dt>Top source</dt><dd class="numbers__text">{{ i.digest.topReferrer || '—' }}</dd></div>
                <div><dt>Top page</dt><dd class="numbers__text">{{ i.digest.topPage || '—' }}</dd></div>
              </dl>
              <h3 class="sub">Worth attention</h3>
              @if (i.insights.length) {
                <ul class="cards">
                  @for (x of i.insights; track $index) {
                    <li class="card">
                      <span class="state">{{ x.kind }}</span>
                      <p class="card__text">{{ x.text }}</p>
                      @if (x.path) { <a [routerLink]="x.path" class="card__link">Open {{ x.path }}</a> }
                    </li>
                  }
                </ul>
              } @else {
                <p class="empty">Nothing needs attention.</p>
              }
            }
          </section>
        }

        @case ('prep') {
          <section class="panel" role="tabpanel">
            <h2 class="panel__title">A vacancy against the work</h2>
            <p class="note">Paste the vacancy. The pieces that answer it come back with their scores; create the share link once the matches look right.</p>
            <label class="field">
              <span class="field__label">Vacancy text</span>
              <textarea class="input input--area" rows="8" [value]="jobText()" (input)="jobText.set(val($event))"></textarea>
            </label>
            <div class="row row--2">
              <label class="field">
                <span class="field__label">Label <em>optional, names the share link</em></span>
                <input class="input" [value]="prepLabel()" (input)="prepLabel.set(val($event))" />
              </label>
              <label class="field">
                <span class="field__label">Days the link lives <em>optional</em></span>
                <input class="input" type="number" min="1" max="365" [value]="prepDays()" (input)="prepDays.set(val($event))" />
              </label>
            </div>
            <div class="actions">
              <button class="button button--quiet" type="button" (click)="prep(false)" [disabled]="busy() || !jobText().trim()">Preview matches</button>
              <button class="button" type="button" (click)="prep(true)" [disabled]="busy() || !jobText().trim()">Create the share link</button>
              @if (prepNote(); as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
            </div>
            @if (prepResult(); as r) {
              <p class="note">Terms: {{ r.terms.join(', ') || 'none' }}</p>
              @if (r.matches.length) {
                <table class="table">
                  <thead><tr><th>Piece</th><th>Score</th><th>Matched on</th></tr></thead>
                  <tbody>
                    @for (m of r.matches; track m.id) {
                      <tr>
                        <td><a [routerLink]="['/admin/work', m.id]">{{ m.title }}</a><br /><small class="note">/work/{{ m.slug }}</small></td>
                        <td>{{ m.score }}</td>
                        <td>{{ m.terms.join(', ') }}</td>
                      </tr>
                    }
                  </tbody>
                </table>
              } @else {
                <p class="empty">No piece answers this text.</p>
              }
              @if (r.url) {
                <div class="made">
                  <p class="note note--ok">The share link is made@if (r.label) { as “{{ r.label }}”}.</p>
                  <div class="actions">
                    <input class="input input--mono" readonly [value]="absolute(r.url)" (focus)="selectAll($event)" aria-label="Share link" />
                    <button class="button" type="button" (click)="copy(absolute(r.url))">{{ copied() ? 'Copied' : 'Copy' }}</button>
                  </div>
                </div>
              }
            }
          </section>
        }

        @case ('chat') {
          <section class="panel chat" role="tabpanel">
            <div class="screen__head">
              <h2 class="panel__title">Ask the assistant</h2>
              <button class="button button--quiet" type="button" (click)="newConversation()" [disabled]="busy()">New conversation</button>
            </div>
            <folio-remote-note [remote]="conversation()" what="the conversation" (retry)="openConversation()" />
            @if (ready(conversation()); as c) {
              <p class="note">Face: {{ c.face }}. Expires {{ c.expiresAt | date: 'd MMM, HH:mm' }}.</p>
              <ol class="turns" #turns aria-live="polite">
                @for (t of c.turns; track t.order) {
                  <li class="turn" [class.turn--you]="t.role !== 'Assistant'">
                    <span class="turn__who">{{ t.role === 'Assistant' ? 'Assistant' : 'You' }}</span>
                    <p class="turn__text">{{ t.text }}</p>
                  </li>
                } @empty {
                  <li class="empty">Ask about the work, the visitors, the queue. The assistant answers from what is published and proposes actions for you to confirm.</li>
                }
              </ol>
              @if (c.citations?.length) {
                <p class="note">Cited: @for (s of c.citations; track $index) {<span class="cite">{{ s }}</span>}</p>
              }
              @if (c.pending; as p) {
                <div class="proposal" role="region" aria-label="Proposed action">
                  <p class="proposal__title">The assistant wants to run <code>{{ p.tool }}</code></p>
                  <pre class="proposal__args">{{ pretty(p.arguments) }}</pre>
                  <p class="note">Asked {{ p.requestedAt | date: 'HH:mm' }}. Nothing has happened yet.</p>
                  <div class="actions">
                    <button class="button" type="button" (click)="confirm()" [disabled]="busy()">Confirm</button>
                    <button class="button button--quiet" type="button" (click)="reject()" [disabled]="busy()">Drop</button>
                  </div>
                </div>
              }
              @if (outcome(); as o) {
                <div class="outcome" role="status">
                  <p class="note note--ok"><strong>{{ o.tool }}</strong>: {{ o.summary }}</p>
                  @if (o.url) { <a [href]="o.url" target="_blank" rel="noopener">{{ o.url }}</a> }
                </div>
              }
              @if (c.turns.length) {
                <details class="handoff">
                  <summary>Leave this for later</summary>
                  <p class="note">A visitor's "pass this on": the message and the tail of the conversation become a private note in the feedback queue. The API accepts it for a visitor's conversation only; in the owner's face it answers with its refusal, shown here.</p>
                  <label class="field">
                    <span class="field__label">The note</span>
                    <input class="input" [value]="handoffText()" (input)="handoffText.set(val($event))" />
                  </label>
                  <div class="actions">
                    <button class="button button--quiet" type="button" (click)="handoff()" [disabled]="busy() || !handoffText().trim()">Pass it on</button>
                    @if (handoffNote(); as n) { <span class="note" [class.note--bad]="!n.startsWith('Noted')" [class.note--ok]="n.startsWith('Noted')" role="status">{{ n }}</span> }
                  </div>
                </details>
              }
              <form class="ask" (submit)="send($event)">
                <label class="field">
                  <span class="field__label">Your message</span>
                  <textarea class="input input--area" rows="3" [value]="draft()" (input)="draft.set(val($event))" (keydown.control.enter)="send($event)" [disabled]="busy()"></textarea>
                </label>
                <div class="actions">
                  <button class="button" type="submit" [disabled]="busy() || !draft().trim()">{{ busy() ? 'Sending…' : 'Send' }}</button>
                  <span class="note">Ctrl+Enter sends.</span>
                  @if (chatNote(); as n) { <span class="note note--bad" role="alert">{{ n }}</span> }
                </div>
              </form>
            }
          </section>
        }

        @case ('transcripts') {
          <section class="panel" role="tabpanel">
            <h2 class="panel__title">Every conversation with the assistant</h2>
            <p class="note">Visitors' and yours, for the time they are kept. Open one to read it whole.</p>
            <folio-remote-note [remote]="transcripts()" what="the conversations" (retry)="loadTranscripts()" />
            @if (ready(transcripts()); as list) {
              @if (list.length) {
                <table class="table">
                  <thead><tr><th>Started</th><th>Face</th><th>First question</th><th>Turns</th><th></th></tr></thead>
                  <tbody>
                    @for (t of list; track t.id) {
                      <tr>
                        <td class="nowrap">{{ t.startedAt | date: 'd MMM, HH:mm' }}</td>
                        <td>{{ t.face }}</td>
                        <td>{{ t.firstQuestion || '—' }}@if (t.hasPending) { <span class="state">action waiting</span> }</td>
                        <td>{{ t.turns }}</td>
                        <td><button class="button button--quiet" type="button" (click)="openTranscript(t)" [disabled]="busy()">Read</button></td>
                      </tr>
                    }
                  </tbody>
                </table>
              } @else {
                <p class="empty">Nobody has talked to the assistant yet.</p>
              }
            }
            @if (transcript(); as r) {
              <folio-remote-note [remote]="r" what="the transcript" (retry)="transcript.set(null)" />
            }
            @if (transcript(); as r) {
              @if (ready(r); as c) {
                <h3 class="sub">{{ c.face }} · expires {{ c.expiresAt | date: 'd MMM, HH:mm' }}</h3>
                <ol class="turns">
                  @for (t of c.turns; track t.order) {
                    <li class="turn" [class.turn--you]="t.role !== 'Assistant'">
                      <span class="turn__who">{{ t.role }} · {{ t.at | date: 'HH:mm' }}</span>
                      <p class="turn__text">{{ t.text }}</p>
                    </li>
                  }
                </ol>
                @if (c.pending; as p) { <p class="note">A pending action: <code>{{ p.tool }}</code> {{ p.arguments }}</p> }
                @if (c.outcome; as o) { <p class="note">Outcome: {{ o.summary }}</p> }
              }
            }
          </section>
        }
      }
    </div>
  `,
  styles: `
    .nowrap { white-space: nowrap; }
    .handoff summary { cursor: pointer; min-block-size: 44px; display: flex; align-items: center; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .handoff summary:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; border-radius: var(--folio-radius-1); }
    .handoff { display: grid; gap: var(--folio-space-2); }
    .tabs { display: flex; gap: var(--folio-space-1); border-block-end: 1px solid var(--folio-border); }
    .tab { font: inherit; font-size: var(--folio-step--1); background: none; border: 0; border-block-end: 2px solid transparent; padding: 0 var(--folio-space-3); min-block-size: 44px; color: var(--folio-text-muted); cursor: pointer; }
    .tab[aria-selected="true"] { color: var(--folio-text); border-block-end-color: var(--folio-text); font-weight: 500; }
    .tab:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: -2px; }
    .field--inline { grid-auto-flow: column; align-items: center; gap: var(--folio-space-2); }
    .input--narrow { inline-size: auto; }
    .digest { font-size: var(--folio-step-1); margin: 0; max-inline-size: 62ch; }
    .numbers { display: grid; grid-template-columns: repeat(auto-fit, minmax(9rem, 1fr)); gap: var(--folio-space-3); margin: 0; }
    .numbers div { display: grid; gap: 2px; }
    .numbers dt { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .numbers dd { margin: 0; font-size: var(--folio-step-2); font-weight: 500; overflow-wrap: anywhere; }
    .numbers dd.numbers__text { font-size: var(--folio-step-0); align-self: center; }
    .sub { font-size: var(--folio-step-0); margin: 0; }
    .cards { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-2); }
    .card { display: grid; gap: var(--folio-space-1); padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); justify-items: start; }
    .card__text { margin: 0; }
    .card__link { min-block-size: 44px; display: inline-flex; align-items: center; }
    .made { display: grid; gap: var(--folio-space-2); }
    .made .input { max-inline-size: 36rem; }
    .turns { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-3); max-block-size: 28rem; overflow: auto; }
    .turn { display: grid; gap: 2px; max-inline-size: 62ch; }
    .turn--you { justify-self: end; text-align: end; }
    .turn__who { font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .turn__text { margin: 0; padding: var(--folio-space-2) var(--folio-space-3); border-radius: var(--folio-radius-2); background: color-mix(in oklab, var(--folio-text) 5%, transparent); white-space: pre-wrap; }
    .turn--you .turn__text { background: color-mix(in oklab, var(--folio-text) 10%, transparent); }
    .cite { display: inline-block; margin-inline-end: var(--folio-space-2); font-family: var(--folio-font-mono); }
    .proposal { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-3); border: 1px solid var(--folio-accent); border-radius: var(--folio-radius-2); }
    .proposal__title { margin: 0; font-weight: 500; }
    .proposal__args { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-step--1); white-space: pre-wrap; overflow-wrap: anywhere; }
    .outcome { padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); }
    .ask { display: grid; gap: var(--folio-space-2); }
    code { font-family: var(--folio-font-mono); font-size: 0.95em; }
    .button { min-block-size: 44px; }
    .button:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }
    .input { min-block-size: 44px; }
  `
})
export class Copilot {
  private readonly api = inject(SystemApi);
  private readonly session = inject(AdminSession);
  private readonly portfolioId = this.session.portfolio()?.id ?? '';
  private readonly portfolioSlug = this.session.portfolio()?.slug ?? '';
  private readonly turnsBox = viewChild<ElementRef<HTMLElement>>('turns');

  readonly ready = ready;
  readonly tab = signal<Tab>('insights');
  readonly busy = signal(false);

  // --- insights
  readonly days = signal(7);
  readonly insights = signal<Remote<CopilotInsights>>(loading);

  // --- interview prep
  readonly jobText = signal('');
  readonly prepLabel = signal('');
  readonly prepDays = signal('');
  readonly prepResult = signal<InterviewPrep | null>(null);
  readonly prepNote = signal('');
  readonly copied = signal(false);

  // --- chat
  readonly conversation = signal<Remote<Conversation>>(loading);
  readonly draft = signal('');
  readonly chatNote = signal('');
  readonly handoffText = signal('');
  readonly handoffNote = signal('');

  // --- transcripts, the owner's view
  readonly transcripts = signal<Remote<ConversationSummary[]>>(loading);
  readonly transcript = signal<Remote<Conversation> | null>(null);
  readonly outcome = computed<ToolOutcome | null>(() => {
    const c = ready(this.conversation());
    return c?.outcome ?? c?.pending?.outcome ?? null;
  });
  private readonly sessionKey = keep(SESSION_KEY, () => crypto.randomUUID());

  constructor() {
    this.loadInsights();
    this.openConversation();
  }

  val(e: Event): string { return (e.target as HTMLInputElement).value; }

  // --- insights -------------------------------------------------------------------------------

  setDays(v: string): void {
    this.days.set(Number(v) || 7);
    this.loadInsights();
  }
  loadInsights(): void {
    void load(this.insights, this.api.insights(this.portfolioId, this.days()));
  }

  // --- interview prep -------------------------------------------------------------------------

  async prep(create: boolean): Promise<void> {
    this.busy.set(true);
    this.prepNote.set('');
    this.copied.set(false);
    try {
      const days = Number(this.prepDays());
      const r = await firstValueFrom(this.api.interviewPrep(this.portfolioId, {
        jobText: this.jobText().trim(),
        label: this.prepLabel().trim() || null,
        create,
        days: days > 0 ? days : null
      }));
      this.prepResult.set(r);
    } catch (e) {
      this.prepNote.set(say(e));
    } finally {
      this.busy.set(false);
    }
  }
  absolute(url: string): string {
    return url.startsWith('http') ? url : `${location.origin}${url.startsWith('/') ? '' : '/'}${url}`;
  }
  selectAll(e: Event): void { (e.target as HTMLInputElement).select(); }
  async copy(text: string): Promise<void> {
    try { await navigator.clipboard.writeText(text); this.copied.set(true); } catch { this.copied.set(false); }
  }

  // --- chat -----------------------------------------------------------------------------------

  /** The conversation in this tab, resumed when the key still opens it, started otherwise. */
  async openConversation(): Promise<void> {
    const id = read(CONVERSATION_KEY);
    if (id) {
      await load(this.conversation, this.api.conversation(id, this.sessionKey));
      const r = this.conversation();
      if (r.state === 'ready') return;
      if (r.state === 'error' && r.problem.status !== 404 && r.problem.status !== 410) return;
    }
    await this.start();
  }
  private async start(): Promise<void> {
    await load(this.conversation, this.api.startConversation(this.portfolioSlug, this.sessionKey));
    const c = ready(this.conversation());
    if (c) write(CONVERSATION_KEY, c.id);
  }
  async newConversation(): Promise<void> {
    const old = ready(this.conversation());
    this.busy.set(true);
    try {
      if (old) await firstValueFrom(this.api.dropConversation(old.id, this.sessionKey)).catch(() => undefined);
    } finally {
      this.busy.set(false);
    }
    this.chatNote.set('');
    await this.start();
  }
  async send(e: Event): Promise<void> {
    e.preventDefault();
    const c = ready(this.conversation());
    const text = this.draft().trim();
    if (!c || !text || this.busy()) return;
    await this.talk(async () => {
      const next = await firstValueFrom(this.api.send(c.id, this.sessionKey, text));
      this.conversation.set({ state: 'ready', value: next });
      this.draft.set('');
    });
  }
  async confirm(): Promise<void> {
    const c = ready(this.conversation());
    if (!c) return;
    await this.talk(async () => {
      const done = await firstValueFrom(this.api.confirmAction(c.id, this.sessionKey));
      this.conversation.set({ state: 'ready', value: { ...c, pending: null, outcome: done.outcome ?? c.outcome } });
    });
  }
  async reject(): Promise<void> {
    const c = ready(this.conversation());
    if (!c) return;
    await this.talk(async () => {
      await firstValueFrom(this.api.rejectAction(c.id, this.sessionKey));
      this.conversation.set({ state: 'ready', value: { ...c, pending: null } });
    });
  }
  private async talk(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.chatNote.set('');
    try {
      await work();
      queueMicrotask(() => {
        const box = this.turnsBox()?.nativeElement;
        if (box) box.scrollTop = box.scrollHeight;
      });
    } catch (e) {
      const p: ApiProblem = asProblem(e);
      this.chatNote.set(p.status === 404 || p.status === 410 ? 'This conversation has expired; start a new one.' : say(p));
    } finally {
      this.busy.set(false);
    }
  }
  async handoff(): Promise<void> {
    const c = ready(this.conversation());
    const text = this.handoffText().trim();
    if (!c || !text) return;
    this.busy.set(true);
    this.handoffNote.set('');
    try {
      await firstValueFrom(this.api.handoff(c.id, this.sessionKey, text));
      this.handoffText.set('');
      this.handoffNote.set('Noted in the feedback queue.');
    } catch (e) {
      this.handoffNote.set(say(e));
    } finally {
      this.busy.set(false);
    }
  }

  // --- transcripts -----------------------------------------------------------------------------

  openTranscripts(): void {
    this.tab.set('transcripts');
    if (this.transcripts().state !== 'ready') this.loadTranscripts();
  }
  loadTranscripts(): void {
    void load(this.transcripts, this.api.conversations(this.portfolioId));
  }
  async openTranscript(t: ConversationSummary): Promise<void> {
    const box = signal<Remote<Conversation>>(loading);
    this.transcript.set(box());
    await load(box, this.api.transcript(this.portfolioId, t.id));
    this.transcript.set(box());
  }

  pretty(args: string): string {
    try { return JSON.stringify(JSON.parse(args), null, 2); } catch { return args; }
  }
}

function read(key: string): string | null {
  try { return sessionStorage.getItem(key); } catch { return null; }
}
function write(key: string, value: string): void {
  try { sessionStorage.setItem(key, value); } catch { /* a private window without storage: the key lives for this load */ }
}
function keep(key: string, make: () => string): string {
  const had = read(key);
  if (had) return had;
  const made = make();
  write(key, made);
  return made;
}
