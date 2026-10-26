import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { Integrations, SystemApi, TelegramWebhook, WEBHOOKS, copy } from './system-api';

import { SectionTabs } from '../shared/section-tabs';
/** Each channel in words: what it is for, and - for whoever runs the server - what turns it on. */
const CHANNELS: Record<string, { name: string; about: string; setup: string }> = {
  Email: {
    name: 'Email',
    about: 'Password-reset links, the weekly digest and notices by email.',
    setup: 'Email:Host and Email:From (with Email:User and Email:Password for an authenticated relay).'
  },
  Telegram: {
    name: 'Telegram',
    about: 'Notices in a Telegram chat, with buttons to approve or answer them.',
    setup: 'Telegram:BotToken, from BotFather. Connecting your chat is done on Notifications.'
  },
  Sms: {
    name: 'Text messages',
    about: 'Short notices by SMS, for the ones that cannot wait.',
    setup: 'Sms:AccountSid, Sms:AuthToken and Sms:FromNumber (Twilio).'
  },
  WebPush: {
    name: 'Browser notifications',
    about: 'Notices that pop up in a browser you have allowed.',
    setup: 'WebPush:PublicKey and WebPush:PrivateKey - node folio/scripts/vapid-keys.mjs prints a pair.'
  }
};

/**
 * What this server can send on, in plain words, and the two doors it opens for other services.
 *
 * Each channel says what it is for and whether it is ready; how to turn one on - the server
 * settings, which only whoever runs the server can change - is folded away under "How to set it
 * up", because the owner reading this page usually needs only the first half. No secret is ever
 * shown, only whether it is set.
 *
 * The two webhooks are routes the browser never calls - Telegram delivers button presses to one,
 * GitHub reports a failed build to the other. Their state is a sentence; the values to paste
 * elsewhere are in a disclosure, ready to copy. Telegram's own registration is one button on
 * Notifications, so it is linked rather than repeated here.
 */
@Component({
  selector: 'folio-admin-integrations',
  imports: [SectionTabs, DatePipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Integrations</h1>
          <p class="screen__lead">How the site can reach you, and the services that can reach it. Which notices go where is chosen on <a routerLink="/admin/notifications">Notifications</a>.</p>
        </div>
      </header>
      <folio-admin-tabs />

      @if (copied(); as c) { <p class="note note--ok" role="status">{{ c }}</p> }

      @if (problem(); as p) {
        <p class="note note--bad" role="alert">{{ p }}</p>
        <div class="actions"><button class="button button--quiet" type="button" (click)="load()">Try again</button></div>
      } @else if (status(); as s) {
        <section class="panel">
          <h2 class="panel__title">Ways to reach you</h2>
          <ul class="channels">
            @for (c of s.channels; track c.channel) {
              <li>
                <div class="channel__head">
                  <strong>{{ about(c.channel).name }}</strong>
                  <span class="state" [class.state--published]="c.configured">{{ c.configured ? 'Ready' : 'Not set up' }}</span>
                </div>
                <p class="note">{{ about(c.channel).about }}@if (!c.configured) { Until it is set up, notices skip it. }</p>
                @if (!c.configured) {
                  <details class="setup"><summary>How to set it up</summary>
                    <p class="note">Whoever runs the server adds these settings and restarts it: {{ about(c.channel).setup }}</p>
                  </details>
                }
              </li>
            }
          </ul>
          @if (s.webPushPublicKey; as key) {
            <details class="setup"><summary>Browser notification key</summary>
              <div class="value">
                <span class="field__label">Public key <em>public by design; browsers subscribe with it</em></span>
                <code>{{ key }}</code>
                <button class="button button--quiet" type="button" (click)="put(key, 'The public key')">Copy</button>
              </div>
            </details>
          }
        </section>

        <section class="panel">
          <h2 class="panel__title">Telegram buttons</h2>
          <p class="note">
            @if (!s.telegramWebhookSecretSet) { Not set up: pressing Approve, Reject or Reply under a Telegram notice does nothing yet. }
            @else if (telegram()?.lastError) { Set up, but Telegram reported a problem delivering the last press. }
            @else { Set up: what you press under a Telegram notice comes back here. }
            Connecting it is done on <a routerLink="/admin/notifications">Notifications</a>.
          </p>
          @if (telegram(); as t) {
            @if (t.lastError) { <p class="note note--bad">Telegram says: {{ t.lastError }}@if (t.lastErrorAt) { ({{ t.lastErrorAt | date: 'd MMM, HH:mm' }}) }</p> }
          } @else if (telegramNote(); as n) {
            <p class="note">{{ n }}</p>
          }
          <details class="setup"><summary>Technical details</summary>
            <div class="value"><span class="field__label">Address</span><code>{{ telegramUrl() }}</code>
              <button class="button button--quiet" type="button" (click)="put(telegramUrl(), 'The address')">Copy</button></div>
            <div class="value"><span class="field__label">Secret travels in</span><code>{{ hooks.telegram.header }}</code>
              <button class="button button--quiet" type="button" (click)="put(hooks.telegram.header, 'The header name')">Copy</button></div>
            @if (telegram(); as t) {
              <dl class="facts">
                <dt>Telegram delivers to</dt><dd>{{ t.registeredUrl || 'nowhere yet' }}</dd>
                <dt>Waiting at Telegram</dt><dd>{{ t.pendingUpdates }}</dd>
              </dl>
            }
            @if (!s.telegramWebhookSecretSet) { <p class="note">The server setting {{ hooks.telegram.setting }} opens this route.</p> }
          </details>
        </section>

        <section class="panel">
          <h2 class="panel__title">Build failure alerts</h2>
          <p class="note">
            @if (s.opsWebhookSecretSet) { Set up: a failed GitHub Actions run becomes a notice. }
            @else { Not set up: failed builds are not reported here. }
          </p>
          <details class="setup"><summary>How to connect GitHub</summary>
            <p class="note">In the repository: Settings › Webhooks › Add webhook, with these values, and the same secret the server has in {{ hooks.ops.setting }}.</p>
            <div class="value"><span class="field__label">Payload URL</span><code>{{ opsUrl() }}</code>
              <button class="button button--quiet" type="button" (click)="put(opsUrl(), 'The payload URL')">Copy</button></div>
            <div class="value"><span class="field__label">Content type</span><code>application/json</code>
              <button class="button button--quiet" type="button" (click)="put('application/json', 'The content type')">Copy</button></div>
            <div class="value"><span class="field__label">Events</span><code>Workflow runs</code></div>
            <div class="value"><span class="field__label">Signature</span><code>{{ hooks.ops.header }}: sha256=&lt;HMAC-SHA256 of the body under the secret&gt;</code></div>
            <p class="note">Another pipeline can post <code>{{ '{' }} "workflow": "…", "runUrl": "…" {{ '}' }}</code> signed the same way, in {{ hooks.ops.header }} or {{ hooks.ops.altHeader }}. Only failed runs raise a notice.</p>
          </details>
        </section>
      } @else {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
    .channels { list-style: none; margin: 0; padding: 0; display: grid; gap: var(--folio-space-3); }
    .channel__head { display: flex; flex-wrap: wrap; gap: var(--folio-space-2); align-items: center; }
    .setup > summary { position: relative; cursor: pointer; font-size: var(--folio-step--1); color: var(--folio-text-muted); min-block-size: 32px; display: flex; align-items: center; }
    .setup > summary::after { content: ""; position: absolute; inset: var(--folio-hit-block) var(--folio-hit-inline); }
    .setup[open] { display: grid; gap: var(--folio-space-2); }
    .value { display: grid; gap: var(--folio-space-1) var(--folio-space-3); align-items: center; grid-template-columns: minmax(0, 1fr) auto; }
    .value .field__label { grid-column: 1 / -1; }
    .value code { font-family: var(--folio-font-mono); font-size: var(--folio-step--1); padding: var(--folio-space-2); background: var(--folio-bg); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-1); overflow-wrap: anywhere; }
    .facts { display: grid; grid-template-columns: max-content minmax(0, 1fr); gap: var(--folio-space-1) var(--folio-space-4); margin: 0; font-size: var(--folio-step--1); }
    .facts dt { color: var(--folio-text-muted); }
    .facts dd { margin: 0; overflow-wrap: anywhere; }
  `
})
export class IntegrationsScreen {
  private readonly api = inject(SystemApi);

  readonly hooks = WEBHOOKS;

  readonly status = signal<Integrations | null>(null);
  readonly telegram = signal<TelegramWebhook | null>(null);
  readonly telegramNote = signal<string | null>(null);
  readonly problem = signal<string | null>(null);
  readonly copied = signal<string | null>(null);

  /** The canonical origin when the server knows one (it names the Telegram address by it), else this page's. */
  private readonly origin = computed(() => {
    const expected = this.telegram()?.expectedUrl;
    return expected ? expected.slice(0, expected.length - WEBHOOKS.telegram.path.length) : location.origin;
  });
  readonly telegramUrl = computed(() => this.origin() + WEBHOOKS.telegram.path);
  readonly opsUrl = computed(() => this.origin() + WEBHOOKS.ops.path);

  constructor() { this.load(); }

  load(): void {
    this.problem.set(null);
    this.status.set(null);
    firstValueFrom(this.api.integrations()).then(s => this.status.set(s), (e: Partial<ApiProblem>) =>
      this.problem.set(e.code === 'network.unavailable' ? 'The server could not be reached.' : e.detail || e.title || 'The integrations could not be read.'));
    firstValueFrom(this.api.telegramWebhook()).then(t => this.telegram.set(t), (e: Partial<ApiProblem>) =>
      this.telegramNote.set(e.code === 'telegram.not_configured' ? null
        : e.code === 'user.forbidden' ? 'Telegram’s own report is for administrators.'
        : 'Telegram’s own report could not be read just now.'));
  }

  about(channel: string): { name: string; about: string; setup: string } {
    return CHANNELS[channel] ?? { name: channel, about: '', setup: '' };
  }

  async put(text: string, what: string): Promise<void> {
    this.copied.set((await copy(text)) ? `${what} is copied.` : 'This browser would not copy; select the value instead.');
  }
}
