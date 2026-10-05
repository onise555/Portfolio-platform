import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { SystemNav } from './system-nav';
import { Integrations, SystemApi, TelegramWebhook, WEBHOOKS, copy } from './system-api';

/** The settings each channel reads, so "not configured" comes with where to configure it. */
const CHANNEL_SETTINGS: Record<string, string> = {
  Email: 'Email:Host and Email:From (with Email:User and Email:Password for an authenticated relay)',
  Telegram: 'Telegram:BotToken, from BotFather',
  Sms: 'Sms:AccountSid, Sms:AuthToken and Sms:FromNumber (Twilio)',
  WebPush: 'WebPush:PublicKey and WebPush:PrivateKey - node folio/scripts/vapid-keys.mjs prints a pair'
};

/**
 * What this server is configured to talk to, and the two doors it opens for others.
 *
 * The channels are read from the server's own settings and reported as configured or not, with
 * the setting that would change the answer; no secret is ever shown, only whether it is set.
 * The two webhooks are routes the browser never calls - Telegram delivers what the owner presses
 * to one, GitHub reports a failed build to the other - so they are set up elsewhere, by pasting
 * values. Those values are here, ready to copy: the address, the header the secret travels in,
 * what to send. The secrets themselves live in the server's configuration and stay there.
 */
@Component({
  selector: 'folio-admin-integrations',
  imports: [DatePipe, RouterLink, SystemNav],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Integrations</h1>
          <p class="screen__lead">What the server can send on, and the two webhooks other services call. No secret is shown here, only whether it is set.</p>
        </div>
      </header>
      <folio-system-nav />

      @if (problem(); as p) { <p class="note note--bad" role="alert">{{ p }}</p> }
      @if (copied(); as c) { <p class="note note--ok" role="status">{{ c }}</p> }

      @if (status(); as s) {
        <section class="panel">
          <h2 class="panel__title">Channels</h2>
          <table class="table">
            <thead><tr><th>Channel</th><th>State</th><th>Set by</th></tr></thead>
            <tbody>
              @for (c of s.channels; track c.channel) {
                <tr>
                  <td><strong>{{ c.channel === 'WebPush' ? 'Web push' : c.channel === 'Sms' ? 'SMS' : c.channel }}</strong></td>
                  <td><span class="state" [class.state--published]="c.configured">{{ c.configured ? 'ready' : 'not configured' }}</span></td>
                  <td class="note">{{ settings[c.channel] }}</td>
                </tr>
              }
            </tbody>
          </table>
          <p class="note">Which notices go where is chosen on <a routerLink="/admin/notifications">Notifications</a>; a channel that is not configured is skipped rather than tried.</p>
          @if (s.webPushPublicKey; as key) {
            <div class="value">
              <span class="field__label">Web push public key <em>public by design; browsers subscribe with it</em></span>
              <code>{{ key }}</code>
              <button class="button button--quiet" type="button" (click)="put(key, 'The public key')">Copy</button>
            </div>
          }
        </section>

        <section class="panel">
          <h2 class="panel__title">Telegram's webhook</h2>
          <p class="note">Where Telegram delivers what you press under a notice - Approve, Reject, Reply - and your messages to the copilot. The secret is {{ s.telegramWebhookSecretSet ? 'set' : 'not set: the route answers 404 until ' + hooks.telegram.setting + ' is configured' }}.</p>
          <div class="value"><span class="field__label">Address</span><code>{{ telegramUrl() }}</code>
            <button class="button button--quiet" type="button" (click)="put(telegramUrl(), 'The address')">Copy</button></div>
          <div class="value"><span class="field__label">Secret travels in</span><code>{{ hooks.telegram.header }}</code>
            <button class="button button--quiet" type="button" (click)="put(hooks.telegram.header, 'The header name')">Copy</button></div>
          @if (telegram(); as t) {
            <dl class="facts">
              <dt>Telegram delivers to</dt><dd>{{ t.registeredUrl || 'nowhere yet' }}</dd>
              <dt>Waiting at Telegram</dt><dd>{{ t.pendingUpdates }}</dd>
              @if (t.lastError) { <dt>Last error</dt><dd class="note--bad">{{ t.lastError }}@if (t.lastErrorAt) { , {{ t.lastErrorAt | date: 'd MMM, HH:mm' }} }</dd> }
            </dl>
          } @else if (telegramNote(); as n) {
            <p class="note">{{ n }}</p>
          }
          <p class="note">Registering it with Telegram is one button on <a routerLink="/admin/notifications">Notifications</a>; nothing has to be pasted into Telegram by hand.</p>
        </section>

        <section class="panel">
          <h2 class="panel__title">The build-failed webhook</h2>
          <p class="note">A failed GitHub Actions run becomes a BuildFailed notice. In the repository: Settings › Webhooks › Add webhook, with these values. The secret is {{ s.opsWebhookSecretSet ? 'set' : 'not set: the route answers 404 until ' + hooks.ops.setting + ' is configured' }}; give GitHub the same value.</p>
          <div class="value"><span class="field__label">Payload URL</span><code>{{ opsUrl() }}</code>
            <button class="button button--quiet" type="button" (click)="put(opsUrl(), 'The payload URL')">Copy</button></div>
          <div class="value"><span class="field__label">Content type</span><code>application/json</code>
            <button class="button button--quiet" type="button" (click)="put('application/json', 'The content type')">Copy</button></div>
          <div class="value"><span class="field__label">Events</span><code>Workflow runs</code></div>
          <div class="value"><span class="field__label">Signature</span><code>{{ hooks.ops.header }}: sha256=&lt;HMAC-SHA256 of the body under the secret&gt;</code></div>
          <p class="note">Another pipeline can post <code>{{ '{' }} "workflow": "…", "runUrl": "…" {{ '}' }}</code> signed the same way, in {{ hooks.ops.header }} or {{ hooks.ops.altHeader }}. Only failed runs raise a notice.</p>
        </section>
      } @else if (!problem()) {
        <p class="empty">Loading…</p>
      }
    </div>
  `,
  styles: `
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

  readonly settings = CHANNEL_SETTINGS;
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

  constructor() {
    firstValueFrom(this.api.integrations()).then(s => this.status.set(s), (e: Partial<ApiProblem>) =>
      this.problem.set(e.detail || e.title || 'The integrations could not be read.'));
    firstValueFrom(this.api.telegramWebhook()).then(t => this.telegram.set(t), (e: Partial<ApiProblem>) =>
      this.telegramNote.set(e.code === 'telegram.not_configured' ? 'No bot token is set, so there is no webhook to report on.'
        : e.code === 'user.forbidden' ? 'Telegram’s own account of the webhook is an administrator’s to read.'
        : `Telegram’s own account could not be read: ${e.detail || e.title}`));
  }

  async put(text: string, what: string): Promise<void> {
    this.copied.set((await copy(text)) ? `${what} is copied.` : 'This browser would not copy; select the value instead.');
  }
}
