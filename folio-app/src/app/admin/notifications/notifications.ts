import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { ApiProblem } from '../../core/api/models';
import { encodeQr, qrPath } from '../account/qr';
import { AdminSession } from '../admin-session';
import {
  Integrations, NotificationPreference, NotificationSettings, NotificationsApi, PushSubscriptionRow, Suppression, TelegramLink, TelegramWebhook
} from './notifications-api';
import { AdminEnums } from '../shared/enums';

type Note = { text: string; bad: boolean };
type Urgency = 'Low' | 'Normal' | 'High';

/** The four channels, in the order the domain declares them. The names are the API's. */
const CHANNELS = [
  { key: 'Telegram', label: 'Telegram' },
  { key: 'Email', label: 'Email' },
  { key: 'Sms', label: 'SMS' },
  { key: 'WebPush', label: 'Web push' }
] as const;

const URGENCIES: readonly Urgency[] = ['Low', 'Normal', 'High'];

/**
 * Every kind the domain can raise, what raises it, and the one urgency its handler raises it at.
 * The kinds themselves are the domain's (`/public/enums`); this catalogue says what each means. A
 * kind the domain has and this does not describe is still shown, under its own name.
 */
const KINDS: readonly { kind: string; label: string; when: string; urgency: Urgency }[] = [
  { kind: 'NewFeedback', label: 'New feedback', urgency: 'Normal',
    when: 'A visitor leaves feedback. On Telegram it carries Approve, Reject and Reply buttons.' },
  { kind: 'HighIntentVisitor', label: 'Visitor reading closely', urgency: 'Normal',
    when: 'A visit crosses the high-interest mark - time, case studies, a CV download - once per visit, while they are still there.' },
  { kind: 'ShareLinkOpened', label: 'Share link opened', urgency: 'Low',
    when: 'Someone opens a share link you sent them.' },
  { kind: 'CvRequested', label: 'CV requested', urgency: 'Normal',
    when: 'Someone asks for the CV and is sent the signed link; the message says who.' },
  { kind: 'ChatHandoff', label: 'Assistant handoff', urgency: 'Normal',
    when: 'A visitor asks the assistant for a person; the message says who and what.' },
  { kind: 'BuildFailed', label: 'Build failed', urgency: 'High',
    when: 'A build of the site fails; the message links the run. Ignores quiet hours.' },
  { kind: 'LinkRotted', label: 'Link stopped answering', urgency: 'Normal',
    when: 'A link the portfolio points at stops answering; the message says where it is.' },
  { kind: 'WeeklyDigest', label: 'Weekly digest', urgency: 'Low',
    when: 'Every Monday: the week\'s visits, the top source and the top page.' }
];

/** Why an address stops being written to - the domain's five reasons, with what each means. */
const REASONS = [
  { key: 'Manual', label: 'Blocked by hand', help: 'You chose not to write to this address. Can be lifted.' },
  { key: 'Unsubscribed', label: 'Unsubscribed', help: 'They asked not to be written to. Can be lifted.' },
  { key: 'HardBounce', label: 'Hard bounce', help: 'The address does not exist. Permanent until lifted.' },
  { key: 'SoftBounce', label: 'Soft bounce', help: 'A full mailbox or a server briefly down. Clears itself after 7 days; a second one makes it hard.' },
  { key: 'Complaint', label: 'Spam complaint', help: 'They reported the mail as spam. Permanent: it can never be lifted.' }
] as const;

const E164 = /^\+[1-9][0-9]{1,14}$/;
const MAX_PHONE = 16;
const MAX_PUSH = 10;
const MAX_DETAIL = 500;

interface RowDraft { channels: string[]; floor: string; quietFrom: string; quietTo: string }

/** The service worker that shows a push and opens the admin on a click; it serves nothing else. */
const WORKER = { url: '/sw.js', scope: '/admin/' } as const;

/** How often the screen asks whether the chat has arrived, while a link is open. */
const POLL_MS = 3000;

/**
 * Where the site reaches the owner. Three things on one page because they are one question -
 * "will I hear about it": the channels and the address each needs, the rule per kind that says
 * which channels it goes to, and the mail addresses the system has stopped writing to.
 *
 * Nobody copies an id or a key here. Telegram is connected by a one-time link - shown as a QR
 * code for the phone - and the screen polls until the chat that pressed Start arrives; the
 * webhook that makes the buttons answer is registered with one button. A browser subscribes to
 * push with the server's own public key, through the admin's service worker, which this screen
 * registers when it is missing.
 *
 * A channel without its address is dropped from routing rather than attempted, so each column
 * of the grid says when its channel is not connected yet. A tick saves at once; unticking the
 * last channel removes the kind's rule with its floor and quiet hours, so that one asks first.
 * Quiet hours are judged in the site's time zone and only save once both ends are given, because
 * the API refuses half a window.
 */
@Component({
  selector: 'folio-admin-notifications',
  imports: [DatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: '../admin.css',
  template: `
    <div class="screen">
      <header class="screen__head">
        <div>
          <h1 class="screen__title">Notifications</h1>
          <p class="screen__lead">Where the site reaches you when something happens, and the addresses it has stopped writing to.</p>
        </div>
      </header>

      @if (note('load'); as n) {
        <p class="note note--bad" role="alert">{{ n.text }} <button class="button button--quiet" type="button" (click)="reload()">Try again</button></p>
      }

      <!-- Channels ------------------------------------------------------------------------- -->
      <section class="panel" aria-labelledby="n-channels">
        <h2 class="panel__title" id="n-channels">Channels</h2>

        @if (!settings() && !note('load')) {
          <p class="empty">Loading…</p>
        } @else if (settings(); as s) {
          <div class="channel">
            <h3 class="channel__name">Email</h3>
            <p class="field__help">
              @if (email(); as e) { Goes to <strong>{{ e }}</strong>, the address you sign in with. } @else { Goes to the address you sign in with. }
              The server sends it over SMTP (Email:Host, Port, User, Password, From); folio/scripts/test-integrations.ps1
              sends a test mail to that address to prove those settings. When Telegram fails, the same notice goes by email in the same pass.
            </p>
          </div>

          <div class="channel">
            <h3 class="channel__name">Telegram
              <span class="state" [class.state--published]="!!s.telegramChatId">{{ s.telegramChatId ? 'Connected' : 'Not connected' }}</span>
            </h3>
            @if (integrations(); as i) {
              @if (!channelReady('Telegram')) {
                <p class="field__help">The server has no bot yet. In Telegram, open <strong>&#64;BotFather</strong>, send <code>/newbot</code>, and give the token to the server as <code>Telegram:BotToken</code>; then come back here.</p>
              } @else if (!i.telegramWebhookSecretSet) {
                <p class="field__help">The bot cannot hear anything until the server has <code>Telegram:WebhookSecret</code> set - any long random value. Then register the webhook below and connect.</p>
              }
            }
            @if (s.telegramChatId) {
              <p class="field__help">Notices arrive in the chat that started the bot, with Approve, Reject and Reply under each piece of feedback. To move them to another chat, connect again from there.</p>
            } @else {
              <p class="field__help">Until a chat is connected, Telegram is left out of every notice rather than attempted. Connecting is one tap on the phone: open the link, press <strong>Start</strong>.</p>
            }

            @if (link(); as l) {
              <div class="link">
                @if (linkQr(); as q) {
                  <svg class="link__qr" [attr.viewBox]="'0 0 ' + q.size + ' ' + q.size" role="img" aria-label="QR code that opens the bot in Telegram" shape-rendering="crispEdges">
                    <rect [attr.width]="q.size" [attr.height]="q.size" fill="#fff" />
                    <path [attr.d]="q.path" fill="#000" />
                  </svg>
                }
                <div class="link__text">
                  <p class="field__help">Scan it with the phone, or open it here, and press <strong>Start</strong> in &#64;{{ l.bot }}. This page notices the moment the chat is connected.</p>
                  <div class="actions">
                    <a class="button" [href]="l.url" target="_blank" rel="noopener">Open &#64;{{ l.bot }} in Telegram</a>
                    <button class="button button--quiet" type="button" (click)="stopLinking()">Cancel</button>
                  </div>
                  <p class="note">Waiting for Start… the link works once and runs out {{ l.expiresAt | date: 'HH:mm' }}.</p>
                </div>
              </div>
            }

            <div class="actions">
              @if (!link()) {
                <button class="button" type="button" (click)="startLink()" [disabled]="busy() === 'telegram' || !telegramUsable()">{{ s.telegramChatId ? 'Connect another chat' : 'Connect Telegram' }}</button>
              }
              @if (s.telegramChatId) {
                @if (confirming() === 'telegram') {
                  <button class="button button--danger" type="button" (click)="disconnectTelegram()" [disabled]="busy() === 'telegram'">Yes, disconnect</button>
                  <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep it</button>
                } @else {
                  <button class="button button--danger" type="button" (click)="confirming.set('telegram')">Disconnect</button>
                }
              }
              @if (note('telegram'); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
            </div>

            <!-- The way in without the webhook: the chat's own id, from @userinfobot or the bot's getUpdates. -->
            <details class="manual">
              <summary class="field__label">Connect by chat id <em>when the link cannot reach this site</em></summary>
              <div class="actions">
                <input class="input input--mono" style="inline-size: min(16rem, 100%)" aria-label="Telegram chat id" placeholder="123456789"
                       [value]="chatId()" (input)="chatId.set(asInput($event).value)" maxlength="64" />
                <button class="button button--quiet" type="button" (click)="connectByChatId()" [disabled]="busy() === 'telegram' || !chatId().trim()">Connect this chat</button>
              </div>
              <p class="field__help">Send any message to the bot, then read the chat id from @userinfobot or the bot's getUpdates. Notices go to that chat from the next one on.</p>
            </details>

            @if (webhook(); as w) {
              <div class="webhook">
                <p class="field__label">Telegram's webhook <em>where Telegram delivers what you press</em></p>
                <dl class="facts">
                  <dt>Should be</dt><dd>{{ w.expectedUrl || 'unknown: set the canonical host under Site & SEO' }}</dd>
                  <dt>Telegram delivers to</dt><dd>{{ w.registeredUrl || 'nowhere yet' }}
                    @if (w.registeredUrl && w.registeredUrl === w.expectedUrl) { <span class="state state--published">right</span> }</dd>
                  @if (w.pendingUpdates) { <dt>Waiting at Telegram</dt><dd>{{ w.pendingUpdates }}</dd> }
                  @if (w.lastError) { <dt>Last error</dt><dd class="note--bad">{{ w.lastError }}@if (w.lastErrorAt) { , {{ w.lastErrorAt | date: 'd MMM, HH:mm' }} }</dd> }
                </dl>
                <div class="actions">
                  <button class="button button--quiet" type="button" (click)="registerWebhook()" [disabled]="busy() === 'webhook' || !w.expectedUrl || !w.secretSet">{{ w.registeredUrl === w.expectedUrl && w.registeredUrl ? 'Register it again' : 'Register the webhook' }}</button>
                  @if (note('webhook'); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
                </div>
              </div>
            } @else if (webhookNote(); as n) {
              <p class="field__help">{{ n }}</p>
            }
          </div>

          <div class="channel">
            <h3 class="channel__name">SMS
              <span class="state" [class.state--published]="!!s.phoneNumber">{{ s.phoneNumber ? 'Number set' : 'No number' }}</span>
            </h3>
            <p class="field__help">Until a number is set, SMS is left out of every notice rather than attempted. The server also needs its SMS gateway configured.</p>
            <div class="row row--2">
              <label class="field"><span class="field__label">Phone <em>E.164: +, country code, digits - +995555123456</em></span>
                <input class="input input--mono" type="tel" [value]="phone()" (input)="phone.set(asInput($event).value)" autocomplete="tel" /></label>
            </div>
            <div class="actions">
              <button class="button" type="button" (click)="savePhone()" [disabled]="busy() === 'phone' || !phone().trim() || compactPhone() === (s.phoneNumber ?? '')">Save the number</button>
              @if (s.phoneNumber) {
                @if (confirming() === 'phone') {
                  <button class="button button--danger" type="button" (click)="clearPhone()" [disabled]="busy() === 'phone'">Yes, remove</button>
                  <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep it</button>
                } @else {
                  <button class="button button--danger" type="button" (click)="confirming.set('phone')">Remove the number</button>
                }
              }
              @if (note('phone'); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
            </div>
          </div>

          <div class="channel">
            <h3 class="channel__name">Web push
              <span class="state" [class.state--published]="s.pushSubscriptions.length > 0">{{ s.pushSubscriptions.length }} of {{ maxPush }} browsers</span>
            </h3>
            <p class="field__help">Every subscribed browser shows each notice - its subject and its text - and opens the admin when it is clicked. The notice is encrypted to the browser and signed by the server, so the push service carries it without reading it.</p>
            @if (s.pushSubscriptions.length) {
              <table class="table">
                <thead><tr><th>Browser</th><th>Added</th><th></th></tr></thead>
                <tbody>
                  @for (p of s.pushSubscriptions; track p.id) {
                    <tr>
                      <td>{{ browserOf(p) }} @if (p.endpoint === currentEndpoint()) { <span class="state state--published">This browser</span> }
                        <br /><small class="endpoint" [title]="p.endpoint">{{ p.endpoint }}</small></td>
                      <td>{{ p.addedAt | date: 'd MMM yyyy, HH:mm' }}</td>
                      <td class="actions">
                        @if (confirming() === 'push:' + p.id) {
                          <button class="button button--danger" type="button" (click)="removePush(p)" [disabled]="busy() === 'push:' + p.id">Yes, remove</button>
                          <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep</button>
                        } @else {
                          <button class="button button--danger" type="button" (click)="confirming.set('push:' + p.id)">Remove</button>
                        }
                        @if (note('push:' + p.id); as n) { <span class="note note--bad">{{ n.text }}</span> }
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            } @else {
              <p class="empty">No browser is subscribed, so web push is left out of every notice.</p>
            }

            @switch (pushSupport()) {
              @case ('checking') { <p class="note">Checking this browser…</p> }
              @case ('unsupported') { <p class="note">This browser has no Push API, so it cannot be subscribed from here.</p> }
              @case ('no-key') { <p class="note">The server has no VAPID key pair, so no browser can subscribe yet. Generate one with <code>node folio/scripts/vapid-keys.mjs</code> and give it to the server as <code>WebPush:PublicKey</code> and <code>WebPush:PrivateKey</code>.</p> }
              @default {
                <div class="actions">
                  @if (currentEndpoint() && subscribedHere()) {
                    <span class="note note--ok">This browser is subscribed.</span>
                  } @else {
                    <button class="button button--quiet" type="button" (click)="enablePush()" [disabled]="busy() === 'push' || s.pushSubscriptions.length >= maxPush">Enable on this browser</button>
                  }
                </div>
              }
            }
            @if (note('push'); as n) { <p class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</p> }
          </div>
        }
      </section>

      <!-- Kinds ---------------------------------------------------------------------------- -->
      <section class="panel" aria-labelledby="n-kinds">
        <h2 class="panel__title" id="n-kinds">Kinds</h2>
        <p class="field__help">
          A kind with no channel ticked is not sent anywhere. <strong>Floor</strong> is the least urgent notice of the kind that is sent;
          each kind is raised at one urgency, so a floor above it silences the kind. During <strong>quiet hours</strong>, in the site's
          time zone, notices of the kind are not sent; High urgency ignores them.
        </p>

        @if (settings(); as s) {
          <div class="grid-wrap">
            <table class="table grid">
              <thead>
                <tr>
                  <th scope="col">Kind</th>
                  @for (c of channels; track c.key) {
                    <th scope="col" class="grid__ch">{{ c.label }}
                      @if (!connected(c.key)) { <br /><small class="note note--bad">not connected</small> }
                    </th>
                  }
                  <th scope="col">Floor</th>
                  <th scope="col">Quiet hours</th>
                </tr>
              </thead>
              <tbody>
                @for (r of rows(); track r.kind) {
                  <tr>
                    <th scope="row" class="grid__kind">
                      <span class="grid__label">{{ r.label }}</span>
                      @if (r.when) { <span class="field__help">{{ r.when }}</span> }
                      @if (r.urgency) { <span class="field__help">Raised at {{ r.urgency }} urgency.</span> }
                    </th>
                    @for (c of channels; track c.key) {
                      <td class="grid__ch">
                        <input type="checkbox" class="grid__tick" [checked]="r.draft.channels.includes(c.key)" (change)="toggle(r.kind, c.key, $event)"
                          [disabled]="busy() === 'kind:' + r.kind" [attr.aria-label]="r.label + ' by ' + c.label" />
                      </td>
                    }
                    <td>
                      <select class="input" (change)="setFloor(r.kind, asSelect($event).value)"
                        [disabled]="busy() === 'kind:' + r.kind" [attr.aria-label]="r.label + ' floor'">
                        @for (u of urgencies; track u) { <option [value]="u" [selected]="u === r.draft.floor">{{ u }}</option> }
                      </select>
                    </td>
                    <td>
                      <div class="quiet">
                        <input class="input" type="time" [value]="r.draft.quietFrom" (change)="setQuiet(r.kind, 'quietFrom', asInput($event).value)"
                          [disabled]="busy() === 'kind:' + r.kind" [attr.aria-label]="r.label + ' quiet from'" />
                        <span aria-hidden="true">–</span>
                        <input class="input" type="time" [value]="r.draft.quietTo" (change)="setQuiet(r.kind, 'quietTo', asInput($event).value)"
                          [disabled]="busy() === 'kind:' + r.kind" [attr.aria-label]="r.label + ' quiet to'" />
                      </div>
                    </td>
                  </tr>
                  @if (confirming() === 'off:' + r.kind || note('kind:' + r.kind) || r.silenced) {
                    <tr class="grid__more">
                      <td [attr.colspan]="channels.length + 3">
                        <div class="actions">
                          @if (confirming() === 'off:' + r.kind) {
                            <span class="note">Turning off the last channel removes this kind's rule, with its floor and quiet hours.</span>
                            <button class="button button--danger" type="button" (click)="turnOff(r.kind)" [disabled]="busy() === 'kind:' + r.kind">Yes, turn it off</button>
                            <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep it</button>
                          }
                          @if (r.silenced) { <span class="note note--bad">A {{ r.draft.floor }} floor is above the urgency this kind is raised at, so it is never sent.</span> }
                          @if (note('kind:' + r.kind); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
                        </div>
                      </td>
                    </tr>
                  }
                }
              </tbody>
            </table>
          </div>
        } @else if (!note('load')) {
          <p class="empty">Loading…</p>
        }
      </section>

      <!-- Suppressions --------------------------------------------------------------------- -->
      <section class="panel" aria-labelledby="n-supp">
        <h2 class="panel__title" id="n-supp">Suppressions</h2>
        <p class="field__help">Addresses this system will not write to - the CV link included - because they bounced, complained or asked. Writing again to a dead address makes every later mail likelier to land in spam.</p>

        <form class="supp-form" (submit)="suppress($event)" novalidate>
          <div class="row row--3">
            <label class="field"><span class="field__label">Address</span>
              <input class="input" type="email" [value]="suppAddress()" (input)="suppAddress.set(asInput($event).value)" autocomplete="off" required /></label>
            <label class="field"><span class="field__label">Reason</span>
              <select class="input" (change)="suppReason.set(asSelect($event).value)">
                @for (r of reasons; track r.key) { <option [value]="r.key" [selected]="r.key === suppReason()">{{ r.label }}</option> }
              </select></label>
            <label class="field"><span class="field__label">Detail <em>optional</em></span>
              <input class="input" [value]="suppDetail()" (input)="suppDetail.set(asInput($event).value)" [attr.maxlength]="maxDetail" /></label>
          </div>
          <p class="field__help">{{ reasonHelp(suppReason()) }}</p>
          <div class="actions">
            <button class="button" type="submit" [disabled]="busy() === 'suppress' || !suppAddress().trim()">Suppress the address</button>
            @if (note('suppress'); as n) { <span class="note" [class.note--bad]="n.bad" [class.note--ok]="!n.bad" role="status">{{ n.text }}</span> }
          </div>
        </form>

        @if (note('suppressions'); as n) {
          <p class="note note--bad" role="alert">{{ n.text }} <button class="button button--quiet" type="button" (click)="loadSuppressions()">Try again</button></p>
        } @else if (suppressions() === null) {
          <p class="empty">Loading…</p>
        } @else if (suppressions()!.length === 0) {
          <p class="empty">No address is suppressed. Every mail the site sends is attempted.</p>
        } @else {
          <div class="grid-wrap">
            <table class="table">
              <thead><tr><th>Address</th><th>Reason</th><th>Since</th><th>Until</th><th>State</th><th></th></tr></thead>
              <tbody>
                @for (x of suppressions(); track x.address) {
                  <tr>
                    <td>{{ x.address }} @if (x.detail) { <br /><small class="note">{{ x.detail }}</small> }</td>
                    <td>{{ reasonLabel(x.reason) }}</td>
                    <td>{{ x.suppressedAt | date: 'd MMM yyyy' }}</td>
                    <td>{{ x.expiresAt ? (x.expiresAt | date: 'd MMM yyyy') : 'Permanent' }}</td>
                    <td><span class="state" [class.state--published]="x.isActive">{{ x.isActive ? 'Active' : 'Expired' }}</span></td>
                    <td class="actions">
                      @if (x.isActive && x.reason !== 'Complaint') {
                        @if (confirming() === 'lift:' + x.address) {
                          <button class="button button--danger" type="button" (click)="lift(x)" [disabled]="busy() === 'lift:' + x.address">Yes, lift</button>
                          <button class="button button--quiet" type="button" (click)="confirming.set(null)">Keep</button>
                        } @else {
                          <button class="button button--danger" type="button" (click)="confirming.set('lift:' + x.address)">Lift</button>
                        }
                      } @else if (x.reason === 'Complaint') {
                        <small class="note">Cannot be lifted</small>
                      }
                      @if (note('lift:' + x.address); as n) { <span class="note note--bad">{{ n.text }}</span> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </section>
    </div>
  `,
  styles: `
    .channel { display: grid; gap: var(--folio-space-2); padding-block-start: var(--folio-space-3); border-block-start: 1px solid var(--folio-border); }
    .channel:first-of-type { border-block-start: 0; padding-block-start: 0; }
    .channel__name { font-size: var(--folio-step-0); font-weight: 500; display: flex; flex-wrap: wrap; gap: var(--folio-space-2); align-items: center; margin: 0; }
    .steps { margin: 0; padding-inline-start: 1.25em; display: grid; gap: var(--folio-space-1); font-size: var(--folio-step--1); }
    code { font-family: var(--folio-font-mono); font-size: 0.95em; }
    .endpoint { display: inline-block; max-inline-size: 28rem; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; vertical-align: bottom; font-family: var(--folio-font-mono); color: var(--folio-text-muted); }
    .grid-wrap { overflow-x: auto; }
    .grid { min-inline-size: 52rem; }
    .grid__kind { text-align: start; font-weight: 400; display: grid; gap: 2px; min-inline-size: 16rem; }
    .grid__label { font-weight: 500; }
    .grid__ch { text-align: center; }
    .grid__tick { inline-size: 18px; block-size: 18px; accent-color: var(--folio-text); }
    .grid__more td { border-block-start: 0; padding-block-start: 0; }
    .grid select.input { min-inline-size: 6.5rem; }
    .quiet { display: flex; align-items: center; gap: var(--folio-space-1); }
    .quiet .input { inline-size: 7.5rem; }
    .supp-form { display: grid; gap: var(--folio-space-2); }
    .link { display: flex; flex-wrap: wrap; gap: var(--folio-space-4); align-items: center; padding: var(--folio-space-3); border: 1px solid var(--folio-border); border-radius: var(--folio-radius-2); background: var(--folio-bg); }
    .link__qr { inline-size: 10rem; block-size: 10rem; border-radius: var(--folio-radius-2); border: 1px solid var(--folio-border); }
    .link__text { display: grid; gap: var(--folio-space-2); flex: 1 1 18rem; }
    .webhook { display: grid; gap: var(--folio-space-2); padding-block-start: var(--folio-space-2); }
    .facts { display: grid; grid-template-columns: max-content minmax(0, 1fr); gap: var(--folio-space-1) var(--folio-space-4); margin: 0; font-size: var(--folio-step--1); }
    .facts dt { color: var(--folio-text-muted); }
    .facts dd { margin: 0; overflow-wrap: anywhere; }
  `
})
export class NotificationsScreen {
  private readonly enums = inject(AdminEnums);
  private readonly api = inject(NotificationsApi);
  private readonly session = inject(AdminSession);

  readonly channels = CHANNELS;
  readonly urgencies = URGENCIES;
  readonly reasons = REASONS;
  readonly maxPush = MAX_PUSH;
  readonly maxDetail = MAX_DETAIL;

  readonly settings = signal<NotificationSettings | null>(null);
  readonly suppressions = signal<Suppression[] | null>(null);
  private readonly drafts = signal<Record<string, RowDraft>>({});

  readonly notes = signal<Record<string, Note | null>>({});
  readonly busy = signal<string | null>(null);
  readonly confirming = signal<string | null>(null);

  readonly phone = signal('');
  readonly pushSupport = signal<'checking' | 'unsupported' | 'no-key' | 'ready'>('checking');
  readonly currentEndpoint = signal<string | null>(null);
  /** The server's VAPID public key (`PushKeyDto.publicKey`), which the browser subscribes with. */
  private readonly publicKey = signal<string | null>(null);

  readonly integrations = signal<Integrations | null>(null);
  readonly webhook = signal<TelegramWebhook | null>(null);
  readonly webhookNote = signal<string | null>(null);
  readonly link = signal<TelegramLink | null>(null);
  readonly linkQr = computed(() => {
    const l = this.link();
    const matrix = l ? encodeQr(l.url) : null;
    return matrix ? { size: matrix.length + 8, path: qrPath(matrix) } : null;
  });
  private poll: ReturnType<typeof setInterval> | null = null;

  readonly suppAddress = signal('');
  readonly suppReason = signal<string>('Manual');
  readonly suppDetail = signal('');

  readonly email = computed(() => this.session.user()?.email ?? null);
  readonly subscribedHere = computed(() => (this.settings()?.pushSubscriptions ?? []).some(p => p.endpoint === this.currentEndpoint()));
  /** A link is worth making only when the server has a bot and the webhook can hear it. */
  readonly telegramUsable = computed(() => { const i = this.integrations(); return !i || (this.channelReady('Telegram') && i.telegramWebhookSecretSet); });
  readonly compactPhone = computed(() => this.phone().replace(/[\s\-.()]/g, ''));

  /** The catalogue, then any kind the API knows that the catalogue does not, each with its draft. */
  readonly rows = computed(() => {
    const prefs = this.settings()?.preferences ?? [];
    const drafts = this.drafts();
    const known = KINDS.map(k => ({ kind: k.kind, label: k.label, when: k.when, urgency: k.urgency as Urgency | null }));
    // The domain's own list of kinds, from /public/enums, so a kind added there is offered here
    // before this catalogue learns to describe it; and any the API holds a rule for, likewise.
    const domain = this.enums.values('NotificationKind', KINDS.map(k => k.kind));
    const extra = [...new Set([...domain, ...prefs.map(p => p.kind)])]
      .filter(kind => !KINDS.some(k => k.kind === kind))
      .map(kind => ({ kind, label: kind, when: '', urgency: null as Urgency | null }));
    return [...known, ...extra].map(k => {
      const draft = drafts[k.kind] ?? draftOf(prefs.find(p => p.kind === k.kind));
      const silenced = k.urgency !== null && draft.channels.length > 0
        && URGENCIES.indexOf(draft.floor as Urgency) > URGENCIES.indexOf(k.urgency);
      return { ...k, draft, silenced };
    });
  });

  constructor() {
    effect(() => {
      const p = this.session.portfolio();
      if (p) void this.load(p.id);
    });
    void this.loadSuppressions();
    void this.loadServer();
    inject(DestroyRef).onDestroy(() => this.stopLinking());
  }

  /** What the server can send on, Telegram's webhook, and the push key - then whether this browser can subscribe. */
  private async loadServer(): Promise<void> {
    firstValueFrom(this.api.integrations()).then(i => this.integrations.set(i), () => { /* the channel notes stay generic */ });
    firstValueFrom(this.api.telegramWebhook()).then(w => this.webhook.set(w), (e: Partial<ApiProblem>) =>
      this.webhookNote.set(e.code === 'telegram.not_configured' ? null
        : e.code === 'user.forbidden' ? 'The webhook is the instance’s; an administrator registers it.'
        : `Telegram’s account of the webhook could not be read: ${e.detail || e.title}`));
    try { this.publicKey.set((await firstValueFrom(this.api.pushKey())).publicKey); } catch { this.publicKey.set(null); }
    await this.checkPush();
  }

  channelReady(channel: string): boolean {
    return this.integrations()?.channels.find(c => c.channel === channel)?.configured ?? false;
  }

  note(key: string): Note | null { return this.notes()[key] ?? null; }

  reload(): void {
    const id = this.session.portfolio()?.id;
    if (id) void this.load(id);
  }

  private async load(id: string): Promise<void> {
    this.setNote('load', null);
    try {
      const s = await firstValueFrom(this.api.settings(id));
      this.adopt(s);
    } catch (e) {
      this.setNote('load', bad(e));
    }
  }

  /** Takes the server's settings as the truth and rebuilds every draft from it. */
  private adopt(s: NotificationSettings): void {
    this.settings.set(s);
    this.drafts.set(Object.fromEntries(s.preferences.map(p => [p.kind, draftOf(p)])));
    this.phone.set(s.phoneNumber ?? '');
  }

  connected(channel: string): boolean {
    const s = this.settings();
    if (!s) return false;
    switch (channel) {
      case 'Telegram': return !!s.telegramChatId;
      case 'Sms': return !!s.phoneNumber;
      case 'WebPush': return s.pushSubscriptions.length > 0;
      default: return true;
    }
  }

  // --- Telegram -------------------------------------------------------------------------------

  /**
   * A one-time link, then a poll of the settings until the chat that pressed Start arrives. The
   * poll stops when it does, when the link runs out, or when the owner leaves the screen.
   */
  async startLink(): Promise<void> {
    const before = this.settings()?.telegramChatId ?? null;
    await this.act('telegram', async id => {
      const link = await firstValueFrom(this.api.telegramLink(id));
      this.link.set(link);
      this.stopPolling();
      this.poll = setInterval(() => void this.checkLinked(id, before), POLL_MS);
      return null;
    });
  }

  stopLinking(): void {
    this.stopPolling();
    this.link.set(null);
  }

  private stopPolling(): void {
    if (this.poll !== null) clearInterval(this.poll);
    this.poll = null;
  }

  private async checkLinked(portfolioId: string, before: string | null): Promise<void> {
    const link = this.link();
    if (!link) { this.stopPolling(); return; }
    if (new Date(link.expiresAt).getTime() <= Date.now()) {
      this.stopLinking();
      this.setNote('telegram', { text: 'The link ran out before Start was pressed. Make a new one.', bad: true });
      return;
    }
    try {
      const s = await firstValueFrom(this.api.settings(portfolioId));
      if (s.telegramChatId && s.telegramChatId !== before) {
        this.stopLinking();
        this.adopt(s);
        this.setNote('telegram', { text: 'Connected. The bot has said so in the chat too.', bad: false });
      }
    } catch { /* the next tick asks again */ }
  }

  async registerWebhook(): Promise<void> {
    await this.act('webhook', async () => {
      const w = await firstValueFrom(this.api.registerTelegramWebhook());
      this.webhook.set(w);
      return w.registeredUrl === w.expectedUrl ? 'Registered. Telegram delivers here now.' : 'Telegram answered, but reports another address; see above.';
    }, undefined, false);
  }

  /** A chat id typed in by hand. */
  readonly chatId = signal('');

  async connectByChatId(): Promise<void> {
    const chatId = this.chatId().trim();
    if (!chatId) return;
    await this.act('telegram', async id => {
      await firstValueFrom(this.api.connectTelegram(id, chatId));
      this.patch({ telegramChatId: chatId });
      this.chatId.set('');
      return 'Connected. Notices go to that chat now.';
    });
  }

  async disconnectTelegram(): Promise<void> {
    await this.act('telegram', async id => {
      await firstValueFrom(this.api.disconnectTelegram(id));
      this.patch({ telegramChatId: null });
      return 'Disconnected. Telegram is left out until a chat is connected again.';
    });
  }

  // --- SMS ------------------------------------------------------------------------------------

  async savePhone(): Promise<void> {
    const number = this.compactPhone();
    if (number.length > MAX_PHONE || !E164.test(number)) {
      this.setNote('phone', { text: 'A phone number is E.164: a plus sign, a country code and the digits, such as +995555123456.', bad: true });
      return;
    }
    await this.act('phone', async id => {
      await firstValueFrom(this.api.setPhone(id, number));
      this.patch({ phoneNumber: number });
      this.phone.set(number);
      return 'The number is saved.';
    });
  }

  async clearPhone(): Promise<void> {
    await this.act('phone', async id => {
      await firstValueFrom(this.api.clearPhone(id));
      this.patch({ phoneNumber: null });
      this.phone.set('');
      return 'The number is removed. SMS is left out until one is set.';
    });
  }

  // --- Web push -------------------------------------------------------------------------------

  /** Whether this browser can subscribe at all, and whether it already has. */
  private async checkPush(): Promise<void> {
    if (typeof navigator === 'undefined' || !('serviceWorker' in navigator) || typeof window === 'undefined' || !('PushManager' in window)) {
      this.pushSupport.set('unsupported');
      return;
    }
    if (!this.publicKey()) { this.pushSupport.set('no-key'); return; }
    try {
      const reg = await navigator.serviceWorker.getRegistration(WORKER.scope);
      const sub = await reg?.pushManager.getSubscription();
      this.currentEndpoint.set(sub?.endpoint ?? null);
    } catch { this.currentEndpoint.set(null); }
    this.pushSupport.set('ready');
  }

  async enablePush(): Promise<void> {
    const key = this.publicKey();
    if (!key) return;
    await this.act('push', async id => {
      const permission = await Notification.requestPermission();
      if (permission !== 'granted') throw problem('The browser was not allowed to show notifications. Allow them in the site settings and try again.');

      // The admin's own worker: registered here the first time, found again afterwards.
      const reg = await navigator.serviceWorker.register(WORKER.url, { scope: WORKER.scope });
      await navigator.serviceWorker.ready;

      let sub: PushSubscription;
      try {
        const existing = await reg.pushManager.getSubscription();
        // A subscription made with another key cannot be signed for; it is replaced.
        if (existing && !sameKey(existing.options.applicationServerKey, key)) await existing.unsubscribe();
        sub = (existing && sameKey(existing.options.applicationServerKey, key) ? existing : null)
          ?? await reg.pushManager.subscribe({ userVisibleOnly: true, applicationServerKey: base64UrlToBytes(key) });
      } catch (e) {
        throw problem(`The browser refused to subscribe${e instanceof Error && e.message ? `: ${e.message}` : ''}.`);
      }
      const json = sub.toJSON();
      const p256dh = json.keys?.['p256dh'];
      const auth = json.keys?.['auth'];
      if (!json.endpoint || !p256dh || !auth) throw problem('The browser gave a subscription without its keys.');

      await firstValueFrom(this.api.addPushSubscription(id, { endpoint: json.endpoint, p256dh, auth }));
      this.currentEndpoint.set(json.endpoint);
      this.adopt(await firstValueFrom(this.api.settings(id)));
      return 'This browser is subscribed. The next notice routed to web push appears here.';
    });
  }

  async removePush(p: PushSubscriptionRow): Promise<void> {
    await this.act(`push:${p.id}`, async id => {
      await firstValueFrom(this.api.removePushSubscription(id, p.id));
      const s = this.settings();
      if (s) this.settings.set({ ...s, pushSubscriptions: s.pushSubscriptions.filter(x => x.id !== p.id) });
      // The server no longer posts to it; this browser should stop holding it too.
      if (p.endpoint === this.currentEndpoint()) {
        try {
          const reg = await navigator.serviceWorker.getRegistration(WORKER.scope);
          await (await reg?.pushManager.getSubscription())?.unsubscribe();
        } catch { /* the server side is what matters, and it is done */ }
        this.currentEndpoint.set(null);
      }
      return null;
    });
  }

  browserOf(p: PushSubscriptionRow): string {
    let host = '';
    try { host = new URL(p.endpoint).host; } catch { return 'Unknown browser'; }
    if (host.endsWith('fcm.googleapis.com') || host.endsWith('android.googleapis.com')) return 'Chrome';
    if (host.endsWith('mozilla.com')) return 'Firefox';
    if (host.endsWith('push.apple.com')) return 'Safari';
    if (host.endsWith('notify.windows.com')) return 'Edge';
    return host;
  }

  // --- Kinds ----------------------------------------------------------------------------------

  toggle(kind: string, channel: string, event: Event): void {
    const d = this.draft(kind);
    const channels = d.channels.includes(channel) ? d.channels.filter(c => c !== channel) : [...d.channels, channel];
    if (channels.length === 0) {
      if (this.hasRule(kind)) {
        // The box stays ticked until the owner says yes; the draft is not changed, so the
        // binding would not put the tick back on its own.
        (event.target as HTMLInputElement).checked = true;
        this.confirming.set(`off:${kind}`);
      } else {
        this.setDraft(kind, { ...d, channels });
      }
      return;
    }
    this.setDraft(kind, { ...d, channels: order(channels) });
    void this.saveKind(kind);
  }

  setFloor(kind: string, floor: string): void {
    this.setDraft(kind, { ...this.draft(kind), floor });
    void this.saveKind(kind);
  }

  setQuiet(kind: string, end: 'quietFrom' | 'quietTo', value: string): void {
    this.setDraft(kind, { ...this.draft(kind), [end]: value });
    void this.saveKind(kind);
  }

  /** Sends the row as one rule, once it is a rule the API accepts: a channel, and both ends or neither. */
  private async saveKind(kind: string): Promise<void> {
    const d = this.draft(kind);
    if (d.channels.length === 0) {
      this.setNote(`kind:${kind}`, { text: 'Tick a channel to turn this kind on.', bad: false });
      return;
    }
    if (!!d.quietFrom !== !!d.quietTo) {
      this.setNote(`kind:${kind}`, { text: 'Quiet hours need both a start and an end; nothing is saved until both are given.', bad: false });
      return;
    }
    if (d.quietFrom && d.quietFrom === d.quietTo) {
      this.setNote(`kind:${kind}`, { text: 'Quiet hours that start and end at the same moment cover either nothing or everything.', bad: true });
      return;
    }
    await this.act(`kind:${kind}`, async id => {
      const body = { channels: d.channels, quietFrom: d.quietFrom || null, quietTo: d.quietTo || null, minimumUrgency: d.floor };
      await firstValueFrom(this.api.setPreference(id, kind, body));
      const s = this.settings();
      if (s) {
        const saved: NotificationPreference = { kind, ...body };
        this.settings.set({ ...s, preferences: [...s.preferences.filter(p => p.kind !== kind), saved] });
      }
      return 'Saved.';
    }, () => this.revert(kind));
  }

  async turnOff(kind: string): Promise<void> {
    await this.act(`kind:${kind}`, async id => {
      await firstValueFrom(this.api.removePreference(id, kind));
      const s = this.settings();
      if (s) this.settings.set({ ...s, preferences: s.preferences.filter(p => p.kind !== kind) });
      this.setDraft(kind, draftOf(undefined));
      return 'Turned off.';
    });
  }

  private hasRule(kind: string): boolean {
    return (this.settings()?.preferences ?? []).some(p => p.kind === kind);
  }

  private draft(kind: string): RowDraft {
    return this.drafts()[kind] ?? draftOf(this.settings()?.preferences.find(p => p.kind === kind));
  }

  private setDraft(kind: string, d: RowDraft): void {
    this.drafts.update(all => ({ ...all, [kind]: d }));
  }

  /** A refused save puts the row back to what the server holds, so the grid never shows a rule that is not there. */
  private revert(kind: string): void {
    this.setDraft(kind, draftOf(this.settings()?.preferences.find(p => p.kind === kind)));
  }

  // --- Suppressions ---------------------------------------------------------------------------

  async loadSuppressions(): Promise<void> {
    this.setNote('suppressions', null);
    try {
      this.suppressions.set(await firstValueFrom(this.api.suppressions()));
    } catch (e) {
      this.setNote('suppressions', bad(e));
    }
  }

  async suppress(event: Event): Promise<void> {
    event.preventDefault();
    const address = this.suppAddress().trim();
    if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(address)) {
      this.setNote('suppress', { text: 'That is not an email address.', bad: true });
      return;
    }
    const detail = this.suppDetail().trim();
    await this.act('suppress', async () => {
      await firstValueFrom(this.api.suppress({ address, reason: this.suppReason(), detail: detail ? detail.slice(0, MAX_DETAIL) : null }));
      this.suppAddress.set('');
      this.suppDetail.set('');
      await this.loadSuppressions();
      return `${address.toLowerCase()} is suppressed.`;
    }, undefined, false);
  }

  async lift(x: Suppression): Promise<void> {
    await this.act(`lift:${x.address}`, async () => {
      await firstValueFrom(this.api.lift(x.address));
      await this.loadSuppressions();
      return null;
    }, undefined, false);
  }

  reasonLabel(key: string): string { return REASONS.find(r => r.key === key)?.label ?? key; }
  reasonHelp(key: string): string { return REASONS.find(r => r.key === key)?.help ?? ''; }

  // --- plumbing -------------------------------------------------------------------------------

  asInput(e: Event): HTMLInputElement { return e.target as HTMLInputElement; }
  asSelect(e: Event): HTMLSelectElement { return e.target as HTMLSelectElement; }

  private patch(change: Partial<NotificationSettings>): void {
    const s = this.settings();
    if (s) this.settings.set({ ...s, ...change });
  }

  private setNote(key: string, note: Note | null): void {
    this.notes.update(n => ({ ...n, [key]: note }));
  }

  /**
   * One action under one key: the key is busy while it runs, its note says how it went, and a
   * confirm step that led here is closed. `needsPortfolio` is false for the suppression list,
   * which belongs to the installation rather than to a portfolio.
   */
  private async act(
    key: string, work: (portfolioId: string) => Promise<string | null>,
    onFail?: () => void, needsPortfolio = true
  ): Promise<void> {
    const id = this.session.portfolio()?.id ?? '';
    if (needsPortfolio && !id) return;
    this.busy.set(key);
    this.setNote(key, null);
    try {
      const done = await work(id);
      this.setNote(key, done ? { text: done, bad: false } : null);
      this.confirming.set(null);
    } catch (e) {
      onFail?.();
      this.setNote(key, bad(e));
    } finally {
      this.busy.set(null);
    }
  }
}

function draftOf(p: NotificationPreference | undefined): RowDraft {
  return p
    ? { channels: order([...p.channels]), floor: p.minimumUrgency, quietFrom: p.quietFrom ?? '', quietTo: p.quietTo ?? '' }
    // A new rule starts with the lowest floor, so ticking a channel delivers every notice of the kind.
    : { channels: [], floor: 'Low', quietFrom: '', quietTo: '' };
}

function order(channels: string[]): string[] {
  const rank = (c: string) => { const i = CHANNELS.findIndex(x => x.key === c); return i < 0 ? CHANNELS.length : i; };
  return [...channels].sort((a, b) => rank(a) - rank(b));
}

function bad(e: unknown): Note {
  const p = e as Partial<ApiProblem>;
  return { text: p.detail || p.title || 'That did not go through.', bad: true };
}

function problem(text: string): Partial<ApiProblem> {
  return { title: text, detail: text };
}

/** Whether a subscription was made with this key - the bytes the browser kept, against the base64url the server gives. */
function sameKey(held: ArrayBuffer | null, key: string): boolean {
  if (!held) return false;
  const a = new Uint8Array(held);
  const b = base64UrlToBytes(key);
  return a.length === b.length && a.every((x, i) => x === b[i]);
}

/** A VAPID public key arrives base64url-encoded; the Push API wants its bytes. */
function base64UrlToBytes(value: string): Uint8Array<ArrayBuffer> {
  const padded = (value + '='.repeat((4 - (value.length % 4)) % 4)).replace(/-/g, '+').replace(/_/g, '/');
  const raw = atob(padded);
  const bytes = new Uint8Array(new ArrayBuffer(raw.length));
  for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i);
  return bytes;
}
