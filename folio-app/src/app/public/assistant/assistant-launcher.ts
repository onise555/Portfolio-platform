import { DOCUMENT } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, ElementRef, Injector, afterNextRender, computed, inject, signal, viewChild
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from 'design';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { SiteStore } from '../../core/site/site';
import { VisitBeacon } from '../../core/site/visits';
import { AssistantClient, Conversation, PendingAction, ToolOutcome } from './assistant-client';
import { TPipe } from '../copy-pipe';
import { Media } from '../media/media';

interface Turn {
  role: 'visitor' | 'assistant';
  text: string;
  citations: string[];
  proposal: PendingAction | null;
  outcome: ToolOutcome | null;
  /** What the reader said to the proposal, once they said it. */
  decided: 'confirmed' | 'declined' | null;
}

interface Held { id: string; sessionKey: string }

const KEY = 'folio.assistant';
/** Enough of an address to be worth sending: something, an at, something, a dot, something. */
const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const MAX_TEXT = 2000;

/**
 * "Ask about my work": a quiet glass launcher in the corner of the site's pages, and the
 * conversation it opens.
 *
 * The answers come from the published work only - the API's responder retrieves before it
 * answers and says so when it finds nothing - and arrive a sentence at a time, each with the
 * pieces it was grounded in as links. When the reader asks for something that is a tool rather
 * than a question ("send me the CV at …", "leave a message"), the assistant proposes it and
 * nothing happens until the reader says yes. And when the reader would rather write to the owner
 * than to the assistant, "Pass a message on" hands the message and the tail of the conversation
 * to the owner's moderation queue and tells the owner now.
 *
 * The conversation lives in this tab: the session key is minted here, kept in sessionStorage so
 * a reload finds the same conversation, and never sent anywhere but the assistant's own routes.
 * Nothing is started until the first question - opening the panel costs the API nothing.
 *
 * The owner's switch decides whether it appears at all: `assistantEnabled` on the site's public
 * settings. While those have not arrived it appears wherever the portfolio was read, and if the
 * API refuses to start a conversation the panel says why and the launcher goes for the rest of
 * the visit.
 */
@Component({
  selector: 'folio-assistant-launcher',
  imports: [RouterLink, Icon, Media, TPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'escape()' },
  template: `
    @if (visible()) {
      @if (open()) {
        <section class="panel" role="dialog" aria-modal="false" aria-labelledby="assistant-title">
          <!-- The sheet's .chat__h: the owner's face, the name of the thing and what it answers from. -->
          <header class="panel__head">
            <span class="panel__face" aria-hidden="true">
              @if (portrait(); as a) { <folio-media [ref]="a" sizes="32px" crop="1 / 1" /> } @else { {{ initial() }} }
            </span>
            <span class="panel__words">
              <h2 class="panel__title" id="assistant-title">{{ 'Ask about my work' | t }}</h2>
              <span class="panel__sub">{{ 'Answers from the published portfolio only' | t }}</span>
            </span>
            <button class="panel__close" type="button" (click)="close()" [attr.aria-label]="'Close the assistant' | t"><folio-icon name="close" /></button>
          </header>

          <div class="log" role="log" aria-live="polite" #log>
            @if (!turns().length) {
              <p class="hint">{{ 'Ask about a project, a technology or a way of working. Answers come from the published work, with the pieces they came from.' | t }}</p>
              @if (openers().length) {
                <ul class="openers" [attr.aria-label]="'Questions to start with' | t">
                  @for (q of openers(); track q) {
                    <li><button class="opener" type="button" (click)="askOpener(q)" [disabled]="busy() || gone()">{{ q }}</button></li>
                  }
                </ul>
              }
            }
            @for (t of turns(); track $index) {
              <div class="turn" [class.turn--visitor]="t.role === 'visitor'" [class.turn--assistant]="t.role === 'assistant'">
                @if (t.text) {
                  <p class="bubble">{{ t.text }}</p>
                } @else if (busy() && $last) {
                  <p class="bubble bubble--wait"><span class="folio-visually-hidden">{{ 'Looking through the work' | t }}</span><i></i><i></i><i></i></p>
                }

                @if (t.citations.length) {
                  <ul class="sources" [attr.aria-label]="'From' | t">
                    @for (c of t.citations; track c) {
                      <li><a class="source" [routerLink]="c" (click)="close()"><folio-icon name="page" /><span>{{ titleOf(c) }}</span></a></li>
                    }
                  </ul>
                }

                @if (t.proposal; as p) {
                  <div class="proposal">
                    <p class="proposal__what">{{ describe(p) }}</p>
                    @if (t.decided === null) {
                      <div class="actions">
                        <button class="folio-button folio-button--primary folio-button--small" type="button" [disabled]="deciding()" (click)="decide($index, true)"><folio-icon name="check" />{{ 'Yes, do it' | t }}</button>
                        <button class="folio-button folio-button--small" type="button" [disabled]="deciding()" (click)="decide($index, false)">{{ 'No' | t }}</button>
                      </div>
                    } @else if (t.decided === 'declined') {
                      <p class="proposal__done">{{ 'Left as it is.' | t }}</p>
                    }
                  </div>
                }

                @if (t.outcome; as o) {
                  <p class="proposal__done"><folio-icon name="check-circle" />{{ o.summary }}@if (o.url) { <a class="folio-link" [href]="o.url">{{ 'Open it' | t }} <folio-icon name="arrow" /></a> }</p>
                }
              </div>
            }
          </div>

          @if (problem(); as p) { <p class="folio-field__error note" role="alert"><folio-icon name="alert" />{{ p }}</p> }

          @if (handoff() === 'closed') {
            <form class="ask" (submit)="$event.preventDefault(); send()">
              <label class="folio-visually-hidden" for="assistant-question">{{ 'Your question' | t }}</label>
              <textarea id="assistant-question" class="folio-textarea ask__box" rows="1" [attr.maxlength]="maxText" #question
                [value]="draft()" (input)="draft.set(question.value)" (keydown.enter)="enter($event)"
                [disabled]="gone()" [placeholder]="'What did you build in Unity?' | t"></textarea>
              <button class="folio-button folio-button--primary folio-button--icon" type="submit" [disabled]="busy() || gone() || !draft().trim()" [attr.aria-busy]="busy() || null" [attr.aria-label]="'Ask' | t">
                @if (!busy()) { <folio-icon name="send" /> }
              </button>
            </form>
            <div class="foot">
              <button class="folio-button folio-button--ghost folio-button--small foot__handoff" type="button" (click)="handoff.set('open')" [disabled]="gone()"><folio-icon name="mail" />{{ 'Pass a message on to {name}' | t: { name: firstName() } }}</button>
              <p class="foot__note">{{ 'The owner can read what is asked here, never who asked.' | t }}</p>
            </div>
          } @else if (handoff() === 'sent') {
            <div class="done" role="status">
              <folio-icon class="done__mark" name="check-circle" />
              <p class="done__text">{{ 'Passed on, with the last few turns of this conversation. {name} reads every message; with an email, the answer comes there.' | t: { name: firstName() } }}</p>
              <button class="folio-button folio-button--small" type="button" (click)="handoff.set('closed')">{{ 'Back to the questions' | t }}</button>
            </div>
          } @else {
            <form class="handoff" (submit)="$event.preventDefault(); passOn()">
              <p class="hint">{{ "A message for {name}, with this conversation's last few turns attached so it reads in context." | t: { name: firstName() } }}</p>
              <div class="folio-field">
                <label class="folio-field__label" for="handoff-name">{{ 'Your name' | t }} <span class="opt">{{ 'optional' | t }}</span></label>
                <input id="handoff-name" class="folio-input" type="text" autocomplete="name" [attr.maxlength]="80" #name [value]="who()" (input)="who.set(name.value)" />
              </div>
              <div class="folio-field">
                <label class="folio-field__label" for="handoff-email">{{ 'Email' | t }} <span class="opt">{{ 'optional' | t }}</span></label>
                <input id="handoff-email" class="folio-input" type="email" autocomplete="email" [attr.maxlength]="254" #email [value]="mail()" (input)="mail.set(email.value)"
                       [attr.aria-invalid]="mailBad() || null" [attr.aria-describedby]="mailBad() ? 'handoff-email-error' : 'handoff-email-help'" (blur)="mailLeft.set(true)" />
                @if (mailBad()) {
                  <p class="folio-field__error" id="handoff-email-error">{{ 'That does not look like an email address. Leave it empty, or check it.' | t }}</p>
                } @else {
                  <p class="folio-field__help" id="handoff-email-help">{{ 'So the answer can reach you.' | t }}</p>
                }
              </div>
              <div class="folio-field">
                <label class="folio-field__label" for="handoff-message">{{ 'Message' | t }}</label>
                <textarea id="handoff-message" class="folio-textarea" rows="3" [attr.maxlength]="maxText" #message [value]="note()" (input)="note.set(message.value)" required></textarea>
              </div>
              <div class="actions">
                <button class="folio-button folio-button--primary" type="submit" [disabled]="handoff() === 'sending' || !note().trim()" [attr.aria-busy]="handoff() === 'sending' || null">
                  {{ handoff() === 'sending' ? ('Passing it on' | t) : ('Pass it on' | t) }}
                </button>
                <button class="folio-button folio-button--ghost" type="button" (click)="handoff.set('closed')" [disabled]="handoff() === 'sending'">{{ 'Cancel' | t }}</button>
              </div>
            </form>
          }
        </section>
      } @else if (!gone()) {
        <button class="launcher" type="button" (click)="show()" #launcher aria-haspopup="dialog" [attr.aria-label]="'Ask about my work' | t">
          <span class="launcher__dot" aria-hidden="true"></span><folio-icon class="launcher__icon" name="chat" /><span class="launcher__word">{{ 'Ask about my work' | t }}</span>
        </button>
      }
    }
  `,
  styles: `
    /* The sheet's .assist: 24 from the corner on a desktop, 16 on a phone. */
    :host { position: fixed; z-index: 11; inset-inline-end: 24px; inset-block-end: calc(24px + env(safe-area-inset-bottom, 0px)); }
    @media (max-width: 600px) { :host { inset-inline-end: 16px; inset-block-end: calc(16px + env(safe-area-inset-bottom, 0px)); } }

    /* The launcher: a pill in the ink, 40px to the eye, 44 to the finger, the green dot that says it is live. */
    .launcher {
      position: relative;
      display: inline-flex; align-items: center; gap: 9px;
      min-block-size: 42px; padding: 0 16px 0 13px;
      border: 1px solid transparent;
      border-radius: var(--folio-radius-pill);
      background: var(--folio-text-title);
      box-shadow: var(--folio-shadow-float);
      font: inherit; font-size: 0.875rem; font-weight: 500; color: var(--folio-bg);
      cursor: pointer;
      transition: background-color var(--folio-duration-small) var(--folio-ease), translate 100ms var(--folio-ease);
    }
    .launcher::after { content: ''; position: absolute; inset: -4px 0; }
    .launcher:hover { background: color-mix(in oklab, var(--folio-text-title) 84%, var(--folio-bg)); }
    .launcher:active { translate: 0 1px; }
    .launcher:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .launcher__dot, .panel__dot { inline-size: 7px; block-size: 7px; border-radius: 50%; background: var(--folio-signal); flex-shrink: 0; }
    /* On a phone the pill is a round 48px button with the speech mark, so it covers nothing. */
    .launcher__icon { display: none; inline-size: 18px; block-size: 18px; }
    @media (max-width: 600px) {
      .launcher { inline-size: 48px; min-block-size: 48px; padding: 0; justify-content: center; }
      .launcher__dot, .launcher__word { display: none; }
      .launcher__icon { display: block; }
    }

    /* The panel: the sheet's .chat - 380 by 560 at an 18 corner, the large shadow; the head, the
       log and the question in three rows, each part with its own inset. */
    .panel {
      display: grid; grid-template-rows: auto minmax(0, 1fr) auto auto;
      inline-size: min(380px, calc(100vw - 2 * var(--folio-gutter)));
      block-size: min(560px, calc(100dvh - 48px));
      padding: 0;
      border: 1px solid var(--folio-border);
      border-radius: 18px;
      background: var(--folio-surface);
      color: var(--folio-text);
      box-shadow: var(--folio-shadow-float);
      overflow: hidden;
    }
    .panel__head { display: flex; align-items: center; gap: 12px; padding: 12px 10px 12px 16px; border-block-end: 1px solid var(--folio-border); }
    .panel__face { flex: none; display: grid; place-items: center; inline-size: 32px; block-size: 32px; overflow: hidden; border-radius: 50%; background: var(--folio-raised); font-size: 0.8125rem; font-weight: 600; color: var(--folio-text-title); }
    .panel__face folio-media { inline-size: 100%; block-size: 100%; }
    .panel__face ::ng-deep img { inline-size: 100%; block-size: 100%; object-fit: cover; }
    .panel__words { display: grid; min-inline-size: 0; }
    .panel__title { margin: 0; font-size: 0.90625rem; font-weight: 600; line-height: 1.35; color: var(--folio-text-title); }
    .panel__sub { font-size: 0.78125rem; color: var(--folio-text-faint); }
    .panel__close { margin-inline-start: auto; flex: none; display: inline-grid; place-items: center; inline-size: 36px; block-size: 36px; padding: 0; border: 0; border-radius: 10px; background: transparent; color: var(--folio-text-title); cursor: pointer; transition: background-color var(--folio-duration-small) var(--folio-ease); }
    .panel__close:hover { background: var(--folio-raised); }
    .panel__close:active { scale: 0.94; }
    .panel__close:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .panel__close folio-icon { inline-size: 18px; block-size: 18px; }

    /* The log: the conversation from the foot up, 10 apart, inset 16. */
    .log { overflow-y: auto; display: grid; gap: 10px; align-content: end; overscroll-behavior: contain; padding: 16px; }
    .hint { margin: 0; color: var(--folio-text-muted); font-size: 0.875rem; line-height: 1.5; }
    .openers { list-style: none; margin: 4px 0 0; padding: 0; display: flex; flex-wrap: wrap; gap: 6px; }
    .opener { display: inline-flex; align-items: center; min-block-size: 32px; padding: 6px 12px; border: 1px solid var(--folio-edge); border-radius: 999px; background: var(--folio-surface); color: var(--folio-text-title); font: inherit; font-size: 0.8125rem; line-height: 1.3; text-align: start; cursor: pointer; overflow-wrap: anywhere; transition: background-color 160ms ease, border-color 160ms ease, transform 160ms ease; }
    .opener:hover:not(:disabled) { background: var(--folio-raised); border-color: var(--folio-text-muted); }
    .opener:active:not(:disabled) { transform: scale(0.98); }
    .opener:focus-visible { outline: 2px solid var(--folio-focus); outline-offset: 2px; }
    .opener:disabled { opacity: 0.5; cursor: default; }

    /* Bubbles: the visitor's in ink on the right, the answer on the raised ground at the left. */
    .turn { display: grid; gap: 8px; max-inline-size: 84%; justify-items: start; }
    .turn--visitor { justify-self: end; justify-items: end; }
    .bubble {
      margin: 0; padding: 10px 14px;
      border-radius: 14px;
      font-size: 0.90625rem; line-height: 1.5; white-space: pre-wrap; overflow-wrap: anywhere;
      background: var(--folio-raised); color: var(--folio-text);
    }
    .turn--assistant .bubble { border-end-start-radius: 5px; }
    .turn--visitor .bubble { background: var(--folio-text-title); color: var(--folio-bg); border-end-end-radius: 5px; }
    .bubble--wait { display: inline-flex; gap: 4px; align-items: center; min-block-size: 2.4em; }
    .bubble--wait i { inline-size: 6px; block-size: 6px; border-radius: 50%; background: var(--folio-text-faint); animation: assistant-wait 1.2s var(--folio-ease) infinite; }
    .bubble--wait i:nth-child(3) { animation-delay: 150ms; }
    .bubble--wait i:nth-child(4) { animation-delay: 300ms; }
    @keyframes assistant-wait { 50% { opacity: 0.3; } }
    @media (prefers-reduced-motion: reduce) { .bubble--wait i { animation: none; } }

    /* Sources: each piece the answer came from as a small linked card. */
    .sources { display: flex; flex-wrap: wrap; gap: 6px; margin: 0; padding: 0; list-style: none; }
    .source {
      display: inline-flex; align-items: center; gap: 6px; min-block-size: 32px; padding: 4px 10px 4px 8px;
      border: 1px solid var(--folio-border); border-radius: 8px; background: var(--folio-surface);
      font-size: 0.8125rem; font-weight: 500; color: var(--folio-text-title); text-decoration: none;
      transition: border-color var(--folio-duration-small) var(--folio-ease), color var(--folio-duration-small) var(--folio-ease);
    }
    .source folio-icon { inline-size: 14px; block-size: 14px; color: var(--folio-text-faint); }
    .source:hover { border-color: var(--folio-control); }
    .source:focus-visible { outline: 2px solid var(--folio-accent); outline-offset: 2px; }

    .proposal { display: grid; gap: var(--folio-space-2); padding: var(--folio-space-2) var(--folio-space-3); border-inline-start: 2px solid var(--folio-accent); }
    .proposal__what { margin: 0; font-weight: 600; color: var(--folio-text-title); }
    .proposal__done { margin: 0; display: inline-flex; flex-wrap: wrap; align-items: center; gap: 6px; font-size: var(--folio-step--1); color: var(--folio-text-muted); }
    .proposal__done folio-icon { inline-size: 16px; block-size: 16px; }
    .actions { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); }

    .note { display: flex; gap: 6px; align-items: flex-start; }
    .note folio-icon { inline-size: 16px; block-size: 16px; flex-shrink: 0; }

    /* The question: the sheet's .chat__in - a hairline over it, a 42 field and a 42 button. */
    .ask { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 8px; align-items: end; padding: 10px 12px 0; border-block-start: 1px solid var(--folio-border); }
    .ask__box { min-block-size: 42px; max-block-size: 8rem; padding-block: 10px; resize: none; }
    .ask .folio-button--icon { inline-size: 42px; min-block-size: 42px; block-size: 42px; }
    .foot { display: grid; gap: 0; justify-items: start; padding: 4px 12px 12px; }
    .foot__handoff { margin-inline-start: -10px; }
    .foot__note { margin: 0; font-family: var(--folio-font-mono); font-size: var(--folio-text-meta); letter-spacing: var(--folio-tracking-meta); text-transform: var(--folio-caps); color: var(--folio-text-faint); }
    .panel > .note { margin: 0 16px; }
    .handoff, .done { padding: 12px 16px 16px; border-block-start: 1px solid var(--folio-border); }

    .handoff { display: grid; gap: var(--folio-space-3); overflow-y: auto; }
    .handoff .folio-textarea { min-block-size: 5rem; }
    .opt { margin-inline-start: 0.4em; font-weight: 400; color: var(--folio-text-faint); }

    .done { display: grid; gap: var(--folio-space-2); justify-items: start; }
    .done__mark { inline-size: 20px; block-size: 20px; color: var(--folio-accent); }
    .done__text { margin: 0; font-size: var(--folio-step--1); color: var(--folio-text-muted); line-height: 1.5; }
  `
})
export class AssistantLauncher {
  /** For afterNextRender outside the constructor: a focus moved once the view is drawn. */
  private readonly injector = inject(Injector);
  private readonly site = inject(SiteStore);
  private readonly client = inject(AssistantClient);
  private readonly beacon = inject(VisitBeacon);
  private readonly document = inject(DOCUMENT);
  /** False through the server render and hydration, so the page the server sent is the page hydrated. */
  private readonly ready = signal(false);

  private readonly log = viewChild<ElementRef<HTMLElement>>('log');
  private readonly question = viewChild<ElementRef<HTMLTextAreaElement>>('question');
  private readonly launcher = viewChild<ElementRef<HTMLButtonElement>>('launcher');

  readonly maxText = MAX_TEXT;
  /** The openers for this portfolio, read once when the panel first opens. */
  readonly openers = signal<string[]>([]);
  /** The language the openers were read in; asked again when the reader switches. */
  private openersLanguage: string | null = null;

  readonly open = signal(false);
  readonly turns = signal<Turn[]>([]);
  readonly draft = signal('');
  readonly busy = signal(false);
  readonly deciding = signal(false);
  readonly problem = signal<string | null>(null);
  /** The API refused to start: the panel says why, and the launcher does not come back this visit. */
  readonly gone = signal(false);

  readonly handoff = signal<'closed' | 'open' | 'sending' | 'sent'>('closed');
  readonly who = signal('');
  readonly mail = signal('');
  readonly note = signal('');
  /** The email field has been left, or a send was tried: from then on a bad address says so. */
  readonly mailLeft = signal(false);
  readonly mailBad = computed(() => {
    const m = this.mail().trim();
    return this.mailLeft() && m.length > 0 && !EMAIL.test(m);
  });

  private held: Held | null = null;
  private restored = false;

  /**
   * Wherever the portfolio was read, unless the owner has switched the assistant off - and only
   * once the settings have said so either way, or the launcher flashed up and vanished on a site
   * whose owner had turned it off.
   */
  readonly visible = computed(() =>
    this.ready() && this.site.settingsKnown() && this.site.portfolio() !== null && this.site.settings()?.assistantEnabled !== false);
  readonly firstName = computed(() => this.site.portfolio()?.fullName?.split(' ')[0] || 'the owner');
  /** The owner's portrait for the head; their initial while there is none. */
  readonly portrait = computed(() => {
    const p = this.site.portfolio();
    return p?.avatarId ? this.site.media().get(p.avatarId) ?? p.media.find(m => m.id === p.avatarId) ?? null : null;
  });
  readonly initial = computed(() => (this.site.portfolio()?.fullName ?? '·').charAt(0).toUpperCase());

  constructor() {
    afterNextRender(() => this.ready.set(true));
  }

  show(): void {
    this.site.wantAllWork();
    this.open.set(true);
    this.problem.set(null);
    if (!this.restored) void this.restore();
    const language = this.site.language() ?? 'en';
    if (this.openersLanguage !== language && this.site.slug) {
      this.openersLanguage = language;
      firstValueFrom(this.client.suggestions(this.site.slug, language)).then(
        s => this.openers.set((s.questions ?? []).filter(q => q.trim()).slice(0, 4)),
        () => { /* the hint stands alone */ });
    }
    afterNextRender(() => this.question()?.nativeElement.focus(), { injector: this.injector });
  }

  /** A chip asks its question as if it were typed. */
  askOpener(q: string): void {
    this.draft.set(q);
    void this.send();
  }

  close(): void {
    this.open.set(false);
    afterNextRender(() => this.launcher()?.nativeElement.focus(), { injector: this.injector });
  }

  escape(): void {
    if (this.open()) this.close();
  }

  /** Enter asks; Shift+Enter is a new line. */
  enter(event: Event): void {
    if ((event as KeyboardEvent).shiftKey) return;
    event.preventDefault();
    void this.send();
  }

  async send(): Promise<void> {
    const text = this.draft().trim().slice(0, MAX_TEXT);
    if (!text || this.busy()) return;
    this.problem.set(null);
    this.busy.set(true);

    const held = await this.conversation();
    if (!held) { this.busy.set(false); return; }

    this.draft.set('');
    this.turns.update(t => [...t, turn('visitor', text), turn('assistant', '')]);
    this.scroll();

    try {
      await this.client.ask(held.id, held.sessionKey, text, {
        answer: s => this.patchLast(t => ({ ...t, text: t.text ? `${t.text} ${s}` : s })),
        citations: c => this.patchLast(t => ({ ...t, citations: c })),
        proposal: p => this.patchLast(t => ({ ...t, proposal: p })),
        outcome: o => this.patchLast(t => ({ ...t, outcome: o }))
      });
    } catch (e) {
      const p = e as ApiProblem;
      // The last turn is the empty answer that never came; the question goes back in the box.
      this.turns.update(t => t.slice(0, -2));
      this.draft.set(text);
      if (p.code === 'conversation.not_found' || p.code === 'conversation.expired') {
        this.forget();
        this.problem.set('That conversation has ended. Ask again and a new one starts.');
      } else {
        this.problem.set(p.detail || p.title);
      }
    } finally {
      this.busy.set(false);
      this.scroll();
      afterNextRender(() => this.question()?.nativeElement.focus(), { injector: this.injector });
    }
  }

  async decide(index: number, yes: boolean): Promise<void> {
    const held = this.held;
    if (!held || this.deciding()) return;
    this.deciding.set(true);
    this.problem.set(null);
    try {
      if (yes) {
        const done = await firstValueFrom(this.client.confirm(held.id, held.sessionKey));
        this.patch(index, t => ({ ...t, decided: 'confirmed', outcome: done.outcome ?? { tool: done.tool, summary: 'Done.' } }));
      } else {
        await firstValueFrom(this.client.reject(held.id, held.sessionKey));
        this.patch(index, t => ({ ...t, decided: 'declined' }));
      }
    } catch (e) {
      const p = e as ApiProblem;
      this.problem.set(p.code === 'conversation.no_action' ? 'That has already been answered.' : p.detail || p.title);
    } finally {
      this.deciding.set(false);
    }
  }

  async passOn(): Promise<void> {
    const message = this.note().trim();
    if (!message || this.handoff() === 'sending') return;
    this.mailLeft.set(true);
    if (this.mailBad()) return;
    this.handoff.set('sending');
    this.problem.set(null);

    const held = await this.conversation();
    if (!held) { this.handoff.set('open'); return; }
    try {
      await firstValueFrom(this.client.handoff(held.id, {
        sessionKey: held.sessionKey, message, name: this.who().trim() || null, email: this.mail().trim() || null
      }));
      this.note.set('');
      this.mailLeft.set(false);
      this.handoff.set('sent');
    } catch (e) {
      const p = e as ApiProblem;
      this.problem.set(p.detail || p.title);
      this.handoff.set('open');
    }
  }

  /**
   * A cited path as a reader would name it: the piece's title from every published piece (read
   * once the panel opens), not only the face's first page; its slug in words until that arrives.
   */
  titleOf(path: string): string {
    const slug = path.split(/[?#]/)[0].split('/').filter(Boolean).pop() ?? path;
    return this.site.pieceBySlug(slug)?.title ?? slug.replace(/-/g, ' ');
  }

  /** A proposal in a sentence the reader can say yes to. */
  describe(p: PendingAction): string {
    const args = parse(p.arguments);
    switch (p.tool) {
      case 'send_cv': return `Send the CV to ${args['email'] ?? 'you'}?`;
      case 'download_cv': return 'Open the CV?';
      case 'book_call': return `Ask ${this.firstName()} for a call${args['email'] ? `, answering at ${args['email']}` : ''}?`;
      case 'leave_message': return `Pass this on to ${this.firstName()}: “${args['body'] ?? ''}”?`;
      case 'show_project': return `Open ${this.titleOf(`/work/${args['slug'] ?? ''}`)}?`;
      case 'get_share_link': return 'Make a link to this portfolio for you?';
      default: return 'Go ahead?';
    }
  }

  /** The conversation this tab holds, started on the first question rather than on opening. */
  private async conversation(): Promise<Held | null> {
    if (this.held) return this.held;
    const sessionKey = `${crypto.randomUUID()}${crypto.randomUUID()}`.replace(/-/g, '');
    try {
      const made = await firstValueFrom(this.client.start(this.site.slug, sessionKey));
      this.held = { id: made.id, sessionKey };
      this.keep(this.held);
      this.beacon.event('ChatStarted');
      return this.held;
    } catch (e) {
      const p = e as ApiProblem;
      this.problem.set(p.detail || p.title);
      if (p.code === 'portfolio.not_found' || p.code === 'assistant.unavailable' || p.code === 'assistant.disabled') this.gone.set(true);
      return null;
    }
  }

  /** A reload in the same tab finds the same conversation, if it has not expired. */
  private async restore(): Promise<void> {
    this.restored = true;
    const held = this.stored();
    if (!held) return;
    try {
      const c = await firstValueFrom(this.client.read(held.id, held.sessionKey));
      this.held = held;
      this.turns.set(fromConversation(c));
      this.scroll();
    } catch {
      this.forget();
    }
  }

  private patchLast(change: (t: Turn) => Turn): void {
    this.turns.update(t => t.length ? [...t.slice(0, -1), change(t[t.length - 1])] : t);
    this.scroll();
  }

  private patch(index: number, change: (t: Turn) => Turn): void {
    this.turns.update(t => t.map((x, i) => (i === index ? change(x) : x)));
  }

  private scroll(): void {
    setTimeout(() => {
      const el = this.log()?.nativeElement;
      if (el) el.scrollTop = el.scrollHeight;
    });
  }

  private stored(): Held | null {
    try {
      const raw = this.document.defaultView?.sessionStorage.getItem(KEY);
      const held = raw ? JSON.parse(raw) as Partial<Held> : null;
      return held?.id && held.sessionKey ? { id: held.id, sessionKey: held.sessionKey } : null;
    } catch {
      return null;
    }
  }

  private keep(held: Held): void {
    try { this.document.defaultView?.sessionStorage.setItem(KEY, JSON.stringify(held)); } catch { /* a private window: this tab only */ }
  }

  private forget(): void {
    this.held = null;
    try { this.document.defaultView?.sessionStorage.removeItem(KEY); } catch { /* nothing kept */ }
  }
}

function turn(role: Turn['role'], text: string): Turn {
  return { role, text, citations: [], proposal: null, outcome: null, decided: null };
}

/**
 * The transcript as the API keeps it. Each answer carries the pieces it was grounded in; any
 * waiting proposal and the last outcome belong to the last answer.
 */
function fromConversation(c: Conversation): Turn[] {
  const turns = [...c.turns]
    .sort((a, b) => a.order - b.order)
    .filter(t => t.role === 'Visitor' || t.role === 'Assistant')
    .map(t => ({ ...turn(t.role === 'Visitor' ? 'visitor' : 'assistant', t.text), citations: t.citations ?? [] }));
  const last = turns.length - 1;
  if (last >= 0 && turns[last].role === 'assistant') {
    turns[last] = {
      ...turns[last],
      citations: turns[last].citations.length ? turns[last].citations : c.citations ?? [],
      proposal: c.pending ?? null,
      outcome: c.outcome ?? null
    };
  }
  return turns;
}

function parse(json: string): Record<string, string> {
  try {
    const v = JSON.parse(json) as unknown;
    return v && typeof v === 'object' ? v as Record<string, string> : {};
  } catch {
    return {};
  }
}
